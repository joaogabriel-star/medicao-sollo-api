using System.Text.Json;
using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicaoSollo.Infrastructure.Seed;

/// <summary>
/// Redefinição de senha sem tela (D31), pelo comando local "-- redefinir-senha &lt;email&gt;" rodado da máquina do
/// responsável. Grava um <see cref="LogAcesso"/> (cláusula 11.10) com a origem "comando-local". Mensagens e log sem nome
/// nem e-mail: só id e perfil.
/// </summary>
public sealed class RedefinicaoSenha(
    MedicaoSolloDbContext db,
    IPasswordHasher<Usuario> hasher,
    TimeProvider tempo,
    ILogger<RedefinicaoSenha> logger)
{
    public const string Acao = "COMANDO redefinir-senha";
    public const string Finalidade = "Redefinição de senha";
    public const string OrigemComandoLocal = "comando-local";

    /// <summary>Acha o usuário ativo pelo e-mail (normalizado). Null se não existe ou está desativado.</summary>
    public Task<Usuario?> AcharAsync(string email, CancellationToken ct = default)
    {
        var normalizado = Usuario.NormalizarEmail(email);
        return db.Usuarios.SingleOrDefaultAsync(u => u.Email == normalizado && u.Ativo, ct);
    }

    /// <summary>
    /// Troca a senha e audita, na mesma gravação. Recusa senha curta e senha igual à atual.
    /// <paramref name="operador"/> = usuário do sistema operacional que rodou o comando (vai só para o LogAcesso).
    /// </summary>
    public async Task RedefinirAsync(Usuario usuario, string novaSenha, string operador, CancellationToken ct = default)
    {
        CadastroUsuarioProducao.ExigirSenhaValida(novaSenha);

        if (hasher.VerifyHashedPassword(usuario, usuario.SenhaHash, novaSenha) != PasswordVerificationResult.Failed)
        {
            throw new InvalidOperationException("A nova senha precisa ser diferente da atual.");
        }

        usuario.DefinirSenhaHash(hasher.HashPassword(usuario, novaSenha));
        db.LogsAcesso.Add(new LogAcesso
        {
            UsuarioId = usuario.Id,
            UsuarioNome = usuario.Nome,
            Perfil = usuario.Perfil,
            Acao = Acao,
            Entidade = "Usuario",
            EntidadeId = usuario.Id.ToString(),
            Finalidade = Finalidade,
            Ip = OrigemComandoLocal,
            Em = tempo.GetUtcNow(),
            StatusHttp = 200,
            Detalhes = JsonSerializer.Serialize(new { operador, maquina = Environment.MachineName }),
        });
        await db.SaveChangesAsync(ct);

        logger.LogInformation("Senha redefinida pelo comando local: usuário {UsuarioId}, perfil {Perfil}.", usuario.Id, usuario.Perfil);
    }
}
