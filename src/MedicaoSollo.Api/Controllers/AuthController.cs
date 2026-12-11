using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Api.Seguranca;
using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

[Route("api/v1/auth")]
[AcessoPreposta] // D35: /auth/me (e a troca de senha) valem para todos os papéis
public sealed class AuthController(
    MedicaoSolloDbContext db,
    IPasswordHasher<Usuario> hasher,
    ServicoToken servicoToken,
    LimitadorLoginPorEmail limitePorEmail,
    TimeProvider tempo) : ApiControllerBase
{
    /// <summary>
    /// Login por e-mail e senha. Devolve o JWT e o usuário. Limite de tentativas por IP (política da rota) e por
    /// e-mail (aqui): estourou → 429, com ou sem a senha certa.
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(LimiteLogin.PoliticaPorIp)]
    [Auditar("Usuario", Ignorar = true)] // o próprio método grava o log (ainda não há usuário no token)
    [ProducesResponseType<LoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<LoginResponse>> Login(LoginRequest requisicao, CancellationToken ct)
    {
        var email = Usuario.NormalizarEmail(requisicao.Email);
        if (!limitePorEmail.Permitir(email))
        {
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Muitas tentativas",
                detail: "Muitas tentativas de login para este e-mail. Tente de novo em alguns minutos.");
        }

        var usuario = await db.Usuarios
            .Include(u => u.Contratos)
            .SingleOrDefaultAsync(u => u.Email == email, ct);

        // Mesma resposta para e-mail inexistente e senha errada: não revela quais e-mails existem.
        if (usuario is null || !usuario.Ativo || !SenhaConfere(usuario, requisicao.Senha))
        {
            return Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                title: "Credenciais inválidas",
                detail: "E-mail ou senha incorretos.");
        }

        var contratoIds = usuario.Contratos.Select(c => c.ContratoId).ToList();
        var (token, expiraEm) = servicoToken.Gerar(usuario, contratoIds);

        db.LogsAcesso.Add(new LogAcesso
        {
            UsuarioId = usuario.Id,
            UsuarioNome = usuario.Nome,
            Perfil = usuario.Perfil,
            Acao = "POST /api/v1/auth/login",
            Entidade = "Usuario",
            EntidadeId = usuario.Id.ToString(),
            Finalidade = "Login",
            Ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
            Em = tempo.GetUtcNow(),
            StatusHttp = StatusCodes.Status200OK,
        });
        await db.SaveChangesAsync(ct);

        return Ok(new LoginResponse(token, expiraEm, usuario.ParaDto()));
    }

    /// <summary>Usuário do token atual.</summary>
    [HttpGet("me")]
    [LiberadaNaTrocaDeSenha]
    [ProducesResponseType<UsuarioDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<UsuarioDto>> Me(CancellationToken ct)
    {
        var id = UsuarioId;
        var usuario = await db.Usuarios
            .AsNoTracking()
            .Include(u => u.Contratos)
            .SingleOrDefaultAsync(u => u.Id == id, ct);

        if (usuario is null || !usuario.Ativo)
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Usuário inválido", detail: "O usuário do token não existe mais ou foi desativado.");
        }

        return Ok(usuario.ParaDto());
    }

    /// <summary>
    /// D35 (docs/04): o próprio usuário troca a senha (todos os papéis). Mínimo de 10, diferente da atual; desliga o
    /// <c>deveTrocarSenha</c>. Tentativas contam no limite por e-mail do login (adivinhar a senha atual daqui também
    /// esbarra nele). Ordem: 429 → 400 (campos; senha atual errada). Nenhuma senha vai para o log.
    /// </summary>
    [HttpPost("trocar-senha")]
    [LiberadaNaTrocaDeSenha]
    [Auditar("Usuario")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> TrocarSenha(TrocarSenhaRequest corpo, CancellationToken ct)
    {
        var id = UsuarioId;
        var usuario = await db.Usuarios.SingleOrDefaultAsync(u => u.Id == id, ct);
        if (usuario is null || !usuario.Ativo)
        {
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Usuário inválido", detail: "O usuário do token não existe mais ou foi desativado.");
        }

        if (!limitePorEmail.Permitir(usuario.Email))
        {
            return Problem(
                statusCode: StatusCodes.Status429TooManyRequests,
                title: "Muitas tentativas",
                detail: "Muitas tentativas com a senha atual. Tente de novo em alguns minutos.");
        }

        var erros = new List<(string, string)>();
        if (string.IsNullOrEmpty(corpo.SenhaAtual))
        {
            erros.Add(("senhaAtual", "Informe a senha atual."));
        }

        if (Senhas.ProblemaNovaSenha(corpo.NovaSenha, corpo.SenhaAtual) is { } problema)
        {
            erros.Add(("novaSenha", problema));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        if (hasher.VerifyHashedPassword(usuario, usuario.SenhaHash, corpo.SenhaAtual!) == PasswordVerificationResult.Failed)
        {
            return ErroDeValidacao([("senhaAtual", "A senha atual não confere.")]);
        }

        usuario.TrocarSenha(hasher.HashPassword(usuario, corpo.NovaSenha!));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private bool SenhaConfere(Usuario usuario, string senha)
    {
        var resultado = hasher.VerifyHashedPassword(usuario, usuario.SenhaHash, senha);
        if (resultado == PasswordVerificationResult.SuccessRehashNeeded)
        {
            // O algoritmo ou o número de iterações mudou: regrava o hash (salvo junto com o log).
            usuario.DefinirSenhaHash(hasher.HashPassword(usuario, senha));
        }

        return resultado != PasswordVerificationResult.Failed;
    }
}
