using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Infrastructure;

public static class InicializacaoBanco
{
    /// <summary>
    /// Aplica as migrations pendentes e roda o seed. Usado pelo comando
    /// "dotnet run --project src/MedicaoSollo.Api -- seed" e pelos testes de integração.
    /// </summary>
    public static async Task AplicarMigrationsESeedAsync(IServiceProvider services, string? senhaSeed, CancellationToken ct = default)
    {
        await using var escopo = services.CreateAsyncScope();

        var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
        await db.Database.MigrateAsync(ct);

        var seed = escopo.ServiceProvider.GetRequiredService<SeedInicial>();
        await seed.ExecutarAsync(senhaSeed, ct);
    }
}
