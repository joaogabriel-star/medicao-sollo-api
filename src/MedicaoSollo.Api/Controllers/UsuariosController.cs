using System.ComponentModel.DataAnnotations;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// D35 (docs/04 seção 4, item 4): o admin cria, corrige, desativa e redefine a senha dos usuários dos contratos dele.
/// <list type="bullet">
/// <item>Só Admin. A tela mostra os papéis Admin, Fiscalizacao e Preposta; Leitura e Sollo ficam fora (404).</item>
/// <item>Usuário de outro contrato → 404 (não revela existência). O novo usuário recebe os contratos do admin.</item>
/// <item>A senha temporária é gerada aqui, volta uma vez (<c>Cache-Control: no-store</c>) e nunca vai para o log.</item>
/// <item>O contrato não fica sem admin ativo: 409 <c>ULTIMO_ADMIN</c>.</item>
/// </list>
/// </summary>
[Authorize(Policy = Politicas.PapelAdmin)]
public sealed class UsuariosController(
    MedicaoSolloDbContext db,
    IPasswordHasher<Usuario> hasher,
    TimeProvider tempo) : ApiControllerBase
{
    public const string CodigoEmailExistente = "EMAIL_EXISTENTE";
    public const string CodigoUltimoAdmin = "ULTIMO_ADMIN";

    private const int TamanhoNome = 200;
    private const int TamanhoEmail = 200;
    private static readonly IReadOnlyList<Perfil> PerfisGerenciaveis = Papeis.PerfisCom([.. Papeis.Gerenciaveis]);
    private static readonly IReadOnlyList<Perfil> PerfisAdmin = Papeis.PerfisCom(Papel.Admin);

    [HttpGet("api/v1/usuarios")]
    [Auditar("Usuario", RegistrarLeitura = true)]
    public async Task<ActionResult<IReadOnlyList<UsuarioAdminDto>>> Listar(CancellationToken ct)
    {
        var usuarios = await DosMeusContratosAsync(ct);
        return Ok(usuarios
            .OrderBy(u => TextoNormalizado.Normalizar(u.Nome), StringComparer.Ordinal)
            .ThenBy(u => u.Email, StringComparer.Ordinal)
            .Select(ParaDto)
            .ToList());
    }

    /// <summary>Ordem: 400 (nome, e-mail, papel) → 409 <c>EMAIL_EXISTENTE</c>. 201 com a senha temporária.</summary>
    [HttpPost("api/v1/usuarios")]
    [Auditar("Usuario")]
    [ProducesResponseType<UsuarioComSenhaTemporariaDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UsuarioComSenhaTemporariaDto>> Criar(CriarUsuarioRequest corpo, CancellationToken ct)
    {
        var erros = new List<(string, string)>();
        ValidarNome(corpo.Nome, obrigatorio: true, erros);
        var email = corpo.Email is null ? string.Empty : Usuario.NormalizarEmail(corpo.Email);
        if (email.Length == 0 || email.Length > TamanhoEmail || !new EmailAddressAttribute().IsValid(email) || email.Contains(' '))
        {
            erros.Add(("email", "Informe um e-mail válido."));
        }

        ValidarPapel(corpo.Papel, obrigatorio: true, erros);
        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        if (await db.Usuarios.AnyAsync(u => u.Email == email, ct))
        {
            return EmailExistente();
        }

        var usuario = new Usuario(corpo.Nome!, email, Papeis.PerfilPadrao(corpo.Papel!.Value), tempo.GetUtcNow());
        foreach (var contratoId in ContratoIdsUsuario)
        {
            usuario.ConcederAcesso(contratoId);
        }

        var senha = Senhas.GerarTemporaria();
        usuario.DefinirSenhaTemporaria(hasher.HashPassword(usuario, senha));
        db.Usuarios.Add(usuario);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.EmailUsuario))
        {
            return EmailExistente();
        }

        AuditarEntidadeCriada(usuario.Id);
        AuditarDetalhes(new { papel = corpo.Papel });
        SemCache();
        return StatusCode(StatusCodes.Status201Created, new UsuarioComSenhaTemporariaDto(ParaDto(usuario), senha));
    }

    /// <summary>
    /// Só o que vier muda. Ordem: 404 → 400 → 409 <c>ULTIMO_ADMIN</c>. Mudar para o mesmo papel não troca o perfil
    /// (um Operador continua Operador). O log leva só os nomes dos campos alterados.
    /// </summary>
    [HttpPut("api/v1/usuarios/{usuarioId:guid}")]
    [Auditar("Usuario", ParametroId = "usuarioId")]
    [ProducesResponseType<UsuarioAdminDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UsuarioAdminDto>> Atualizar(Guid usuarioId, AtualizarUsuarioRequest corpo, CancellationToken ct)
    {
        var usuarios = await DosMeusContratosAsync(ct);
        var usuario = usuarios.SingleOrDefault(u => u.Id == usuarioId);
        if (usuario is null)
        {
            return NaoEncontrado("Usuário");
        }

        var erros = new List<(string, string)>();
        ValidarNome(corpo.Nome, obrigatorio: false, erros);
        ValidarPapel(corpo.Papel, obrigatorio: false, erros);
        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var papelAtual = Papeis.De(usuario.Perfil);
        var novoPapel = corpo.Papel ?? papelAtual;
        var novoAtivo = corpo.Ativo ?? usuario.Ativo;
        var eraAdminAtivo = papelAtual == Papel.Admin && usuario.Ativo;
        var continuaAdminAtivo = novoPapel == Papel.Admin && novoAtivo;
        if (eraAdminAtivo && !continuaAdminAtivo)
        {
            var outros = usuarios.Count(u => u.Id != usuario.Id && u.Ativo && PerfisAdmin.Contains(u.Perfil));
            if (RegraUltimoAdmin.Bloqueia(eraAdminAtivo, continuaAdminAtivo, outros))
            {
                return Conflito("O contrato precisa de pelo menos um admin ativo. Crie ou ative outro admin antes.", CodigoUltimoAdmin);
            }
        }

        var alterados = new List<string>();
        if (corpo.Nome is not null && TextoNormalizado.LimparEspacos(corpo.Nome) != usuario.Nome)
        {
            usuario.AtualizarNome(corpo.Nome);
            alterados.Add("nome");
        }

        if (novoPapel != papelAtual)
        {
            usuario.DefinirPerfil(Papeis.PerfilPadrao(novoPapel));
            alterados.Add("papel");
        }

        if (novoAtivo != usuario.Ativo)
        {
            if (novoAtivo)
            {
                usuario.Ativar();
            }
            else
            {
                usuario.Desativar();
            }

            alterados.Add("ativo");
        }

        await db.SaveChangesAsync(ct);
        AuditarDetalhes(new { camposAlterados = alterados, papel = novoPapel, ativo = novoAtivo });
        return Ok(ParaDto(usuario));
    }

    /// <summary>Gera outra senha temporária (a antiga deixa de valer) e liga o <c>deveTrocarSenha</c>.</summary>
    [HttpPost("api/v1/usuarios/{usuarioId:guid}/redefinir-senha")]
    [Auditar("Usuario", ParametroId = "usuarioId")]
    [ProducesResponseType<UsuarioComSenhaTemporariaDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UsuarioComSenhaTemporariaDto>> RedefinirSenha(Guid usuarioId, CancellationToken ct)
    {
        var usuario = (await DosMeusContratosAsync(ct)).SingleOrDefault(u => u.Id == usuarioId);
        if (usuario is null)
        {
            return NaoEncontrado("Usuário");
        }

        var senha = Senhas.GerarTemporaria();
        usuario.DefinirSenhaTemporaria(hasher.HashPassword(usuario, senha));
        await db.SaveChangesAsync(ct);

        SemCache();
        return Ok(new UsuarioComSenhaTemporariaDto(ParaDto(usuario), senha));
    }

    /// <summary>
    /// Usuários com papel gerenciável que têm acesso a algum contrato do admin (rastreados). São poucos (dezenas): o
    /// filtro de perfil roda em memória.
    /// </summary>
    private async Task<List<Usuario>> DosMeusContratosAsync(CancellationToken ct)
    {
        var contratos = ContratoIdsUsuario.ToList();
        var usuarios = await db.Usuarios
            .Where(u => u.Contratos.Any(c => contratos.Contains(c.ContratoId)))
            .ToListAsync(ct);
        return usuarios.Where(u => PerfisGerenciaveis.Contains(u.Perfil)).ToList();
    }

    private static UsuarioAdminDto ParaDto(Usuario u) =>
        new(u.Id, u.Nome, u.Email, Papeis.De(u.Perfil), u.Ativo, u.DeveTrocarSenha);

    private static void ValidarNome(string? nome, bool obrigatorio, List<(string, string)> erros)
    {
        if (nome is null && !obrigatorio)
        {
            return;
        }

        var limpo = TextoNormalizado.LimparEspacos(nome);
        if (limpo.Length == 0)
        {
            erros.Add(("nome", "Informe o nome."));
        }
        else if (limpo.Length > TamanhoNome)
        {
            erros.Add(("nome", $"Use até {TamanhoNome} caracteres no nome."));
        }
    }

    private static void ValidarPapel(Papel? papel, bool obrigatorio, List<(string, string)> erros)
    {
        if (papel is null ? obrigatorio : !Papeis.Gerenciaveis.Contains(papel.Value))
        {
            erros.Add(("papel", "Use Admin, Fiscalizacao ou Preposta."));
        }
    }

    private ObjectResult EmailExistente() =>
        Conflito("Já existe um usuário com este e-mail.", CodigoEmailExistente);

    private void SemCache()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers.Pragma = "no-cache";
    }
}
