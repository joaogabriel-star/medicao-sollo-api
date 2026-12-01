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
