using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MedicaoSollo.Api.Seguranca;

/// <summary>
/// GET /health (anônimo, D31): o banco responde e a pasta dos arquivos aceita escrita (na Railway, o volume montado).
/// A resposta é só "Healthy" (200) ou "Unhealthy" (503): nenhum detalhe do erro vai para fora.
/// </summary>
public sealed class ChecagemSaude(MedicaoSolloDbContext db, IOptions<OpcoesArmazenamento> armazenamento, ILogger<ChecagemSaude> logger)
    : IHealthCheck
{
    public const string Rota = "/health";

    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (!await db.Database.CanConnectAsync(cancellationToken))
        {
            logger.LogWarning("Health: o banco não respondeu.");
            return HealthCheckResult.Unhealthy("banco");
        }

        try
        {
            var pasta = armazenamento.Value.Pasta;
            Directory.CreateDirectory(pasta);
            var teste = Path.Combine(pasta, $".health-{Guid.NewGuid():N}");
            await File.WriteAllTextAsync(teste, string.Empty, cancellationToken);
            File.Delete(teste);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("Health: a pasta dos arquivos não aceita escrita ({Erro}).", ex.GetType().Name);
            return HealthCheckResult.Unhealthy("pasta");
        }

        return HealthCheckResult.Healthy();
    }
}
