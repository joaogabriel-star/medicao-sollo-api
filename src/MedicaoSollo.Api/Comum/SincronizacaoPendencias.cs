using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Pendencias;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Mvc;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// docs/04 4-G: depois de gravar um registro de ausência, uma decisão da conferência ou uma importação do ponto, o
/// controller atualiza as pendências do fluxo novo do mês (<see cref="AtualizacaoPendenciasMes"/>). A mudança principal já
/// foi gravada: se a atualização falhar, a resposta não muda e o erro vai para o log da aplicação (sem dado pessoal); o
/// ofício, o relatório e o fechamento atualizam o mês inteiro de novo antes de usar as pendências.
/// </summary>
public static class SincronizacaoPendencias
{
    public static async Task SincronizarMesAsync(
        this ControllerBase controller, MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, Guid? colaboradorId,
        Guid usuarioId, DateTimeOffset agora, CancellationToken ct)
    {
        try
        {
            await AtualizacaoPendenciasMes.SincronizarAsync(db, contratoId, mes, colaboradorId, usuarioId, agora, ct);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            Logger(controller).LogError(erro, "Falha ao atualizar as pendências do mês {Mes}", mes.ToString());
        }
    }

    public static async Task SincronizarPeriodosAsync(
        this ControllerBase controller, MedicaoSolloDbContext db, Guid contratoId, Guid colaboradorId,
        IEnumerable<(DateOnly De, DateOnly Ate)> periodos, Guid usuarioId, DateTimeOffset agora, CancellationToken ct)
    {
        try
        {
            await AtualizacaoPendenciasMes.SincronizarPeriodoAsync(db, contratoId, colaboradorId, periodos, usuarioId, agora, ct);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            Logger(controller).LogError(erro, "Falha ao atualizar as pendências depois de um registro de ausência");
        }
    }

    private static ILogger Logger(ControllerBase controller) =>
        controller.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SincronizacaoPendencias));
}
