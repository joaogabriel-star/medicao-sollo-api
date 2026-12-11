using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Usuarios;

/// <summary>Usuário do protótipo (login por e-mail e senha). O gov.br e o AD ficam para depois.</summary>
public sealed class Usuario : EntidadeBase
{
    private readonly List<UsuarioContrato> _contratos = new();

    private Usuario()
    {
        // Usado pelo EF Core.
    }

    public Usuario(string nome, string email, Perfil perfil, DateTimeOffset criadoEm)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ExcecaoDominio("O e-mail é obrigatório.");
        }

        Nome = TextoNormalizado.LimparEspacos(nome);
        Email = NormalizarEmail(email);
        Perfil = perfil;
        CriadoEm = criadoEm;
    }

    public string Nome { get; private set; } = string.Empty;

    /// <summary>Sempre em minúsculas e sem espaços.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Hash do PasswordHasher do ASP.NET Core Identity (PBKDF2). Nunca a senha.</summary>
    public string SenhaHash { get; private set; } = string.Empty;

    public Perfil Perfil { get; private set; }
    public bool Ativo { get; private set; } = true;
    public DateTimeOffset CriadoEm { get; private set; }

    /// <summary>
    /// D35 (docs/04): a senha atual é temporária (criada ou redefinida pelo admin) e precisa ser trocada pelo próprio
    /// usuário. Some na troca (<c>POST /auth/trocar-senha</c>). Seed e comando local não ligam.
    /// </summary>
    public bool DeveTrocarSenha { get; private set; }

    /// <summary>Contratos a que o usuário tem acesso (vão no JWT como contratoIds).</summary>
    public IReadOnlyCollection<UsuarioContrato> Contratos => _contratos;

    public static string NormalizarEmail(string email) => email.Trim().ToLowerInvariant();

    public void DefinirSenhaHash(string hash)
    {
        if (string.IsNullOrWhiteSpace(hash))
        {
            throw new ExcecaoDominio("O hash da senha é obrigatório.");
        }

        SenhaHash = hash;
    }

    public void ConcederAcesso(Guid contratoId)
    {
        if (_contratos.Any(c => c.ContratoId == contratoId))
        {
            return;
        }

        _contratos.Add(new UsuarioContrato(Id, contratoId));
    }

    public void Desativar() => Ativo = false;

    public void Ativar() => Ativo = true;

    public void AtualizarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new ExcecaoDominio("O nome é obrigatório.");
        }

        Nome = TextoNormalizado.LimparEspacos(nome);
    }

    public void DefinirPerfil(Perfil perfil) => Perfil = perfil;

    /// <summary>Senha gerada pelo admin: vale para entrar, mas precisa ser trocada.</summary>
    public void DefinirSenhaTemporaria(string hash)
    {
        DefinirSenhaHash(hash);
        DeveTrocarSenha = true;
    }

    /// <summary>Senha escolhida pelo próprio usuário.</summary>
    public void TrocarSenha(string hash)
    {
        DefinirSenhaHash(hash);
        DeveTrocarSenha = false;
    }
}

/// <summary>Vínculo usuário × contrato. Chave composta (UsuarioId, ContratoId).</summary>
public sealed class UsuarioContrato
{
    private UsuarioContrato()
    {
        // Usado pelo EF Core.
    }

    public UsuarioContrato(Guid usuarioId, Guid contratoId)
    {
        UsuarioId = usuarioId;
        ContratoId = contratoId;
    }

    public Guid UsuarioId { get; private set; }
    public Guid ContratoId { get; private set; }
}
