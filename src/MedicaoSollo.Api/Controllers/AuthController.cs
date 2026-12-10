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
