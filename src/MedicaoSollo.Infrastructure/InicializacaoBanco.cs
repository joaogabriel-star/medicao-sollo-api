using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Infrastructure;

public static class InicializacaoBanco
{
    /// <summary>
    /// Aplica as migrations pendentes e roda o seed de desenvolvimento. Usado pelo comando
    /// "dotnet run --project src/MedicaoSollo.Api -- seed" e pelos testes de integração.
    /// Recusa um banco marcado como "producao"; grava o marcador "dev" se o banco ainda não tem.
    /// </summary>
    public static async Task AplicarMigrationsESeedAsync(IServiceProvider services, string? senhaSeed, CancellationToken ct = default)
    {
        await using var escopo = services.CreateAsyncScope();
        await MigrarComMarcadorAsync(escopo.ServiceProvider, producao: false, ct);

        var seed = escopo.ServiceProvider.GetRequiredService<SeedInicial>();
        await seed.ExecutarAsync(senhaSeed, ct);
    }

    /// <summary>
    /// Seed de produção (perfil Producao, rodado da máquina do responsável): migrations, marcador "producao", contrato,
    /// cargos e parâmetros, e os usuários do arquivo local que ainda não existem (senha de cada um por <paramref name="senhaDe"/>).
    /// Recusa um banco marcado como "dev".
    /// </summary>
    public static async Task<(int Criados, int Existentes)> AplicarMigrationsESeedProducaoAsync(
        IServiceProvider services, IReadOnlyList<UsuarioProducao> usuarios, Func<UsuarioProducao, string> senhaDe,
        CancellationToken ct = default)
    {
        await using var escopo = services.CreateAsyncScope();
        await MigrarComMarcadorAsync(escopo.ServiceProvider, producao: true, ct);

        await escopo.ServiceProvider.GetRequiredService<SeedInicial>().ExecutarProducaoAsync(ct);
        return await escopo.ServiceProvider.GetRequiredService<CadastroUsuarioProducao>().CriarFaltantesAsync(usuarios, senhaDe, ct);
    }

    /// <summary>Confere o marcador ANTES de migrar (não mexe no schema de um banco de outro ambiente) e grava o marcador depois.</summary>
    private static async Task MigrarComMarcadorAsync(IServiceProvider escopo, bool producao, CancellationToken ct)
    {
        var db = escopo.GetRequiredService<MedicaoSolloDbContext>();
        TravasMarcador.VerificarAntesDoSeed(producao, await TravasMarcador.LerAsync(db, ct));

        await db.Database.MigrateAsync(ct);
        await TravasMarcador.GravarSeAusenteAsync(db, producao, escopo.GetRequiredService<TimeProvider>(), ct);
    }
}
