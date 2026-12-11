using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Infrastructure.Ambientes;

/// <summary>
/// Trava de subida em Producao (incidente de 11/12): a API servindo nunca migra (CLAUDE.md, trava 7), então um código com
/// migration nova publicado antes do seed de produção sobe com um banco que não tem as colunas novas e quebra em
/// tempo de execução. Com esta trava, a API se recusa a subir e o deploy falha (a Railway mantém o anterior no ar
/// quando o health check está configurado).
/// </summary>
/// <remarks>
/// Só para a API servindo. Os comandos locais (cópia, seed, redefinir-senha) não passam por aqui: a cópia de segurança
/// precisa rodar justamente quando há migration pendente. Banco À FRENTE do código (migration aplicada que o código não
/// conhece) é permitido: é o caso do Redeploy de uma versão anterior, que continua funcionando com o banco migrado.
/// </remarks>
public static class TravaMigrations
{
    /// <summary>Migrations que o código conhece e o banco ainda não aplicou, em ordem.</summary>
    public static IReadOnlyList<string> Pendentes(IEnumerable<string> doCodigo, IEnumerable<string> aplicadas)
    {
        var noBanco = aplicadas.ToHashSet(StringComparer.Ordinal);
        return doCodigo.Where(m => !noBanco.Contains(m)).Order(StringComparer.Ordinal).ToList();
    }

    public static void Verificar(IReadOnlyList<string> pendentes)
    {
        if (pendentes.Count == 0)
        {
            return;
        }

        throw new TravaAmbienteException(
            $"O banco não tem {pendentes.Count} migration(s) deste código: {string.Join(", ", pendentes)}. " +
            "A API não aplica migrations. Faça a cópia (-- exportar-dados), rode o seed de produção (-- seed) e só então publique.");
    }

    public static async Task ExigirSemPendentesAsync(IServiceProvider services, CancellationToken ct = default)
    {
        await using var escopo = services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
        Verificar(Pendentes(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync(ct)));
    }
}
