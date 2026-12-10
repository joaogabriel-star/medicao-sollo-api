using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>B2 (3c-C): o estado atual dos alvos dos avisos do último processamento, para <see cref="AvisosEmAberto"/>.</summary>
public static class ConsultasAvisos
{
    public static async Task<EstadoAlvosAvisos> EstadoAlvosAvisosAsync(this MedicaoSolloDbContext db, Guid competenciaId, CancellationToken ct)
    {
        var linhas = await db.LancamentosPlanilha.AsNoTracking()
            .Where(l => l.CompetenciaId == competenciaId)
            .Select(l => new { l.LinhaPlanilha, l.StatusVinculo, l.ColaboradorId })
            .ToListAsync(ct);
        var anotadas = await db.Observacoes(competenciaId).AsNoTracking().Select(p => p.LinhaPlanilha!.Value).ToListAsync(ct);
        var confirmados = linhas.Where(l => l.StatusVinculo == StatusVinculo.Confirmado && l.ColaboradorId != null)
            .Select(l => l.ColaboradorId!.Value).ToHashSet();

        var ligadas = (await db.Ocorrencias.AsNoTracking()
                .Where(o => o.CompetenciaId == competenciaId && o.PaginaAnexaId != null)
                .Select(o => o.PaginaAnexaId!.Value)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();
        var paginas = await db.PaginasAnexas.AsNoTracking()
            .Where(p => p.CompetenciaId == competenciaId)
            .Select(p => new { p.Id, p.PaginaInicial, p.PaginaFinal, p.Status })
            .ToListAsync(ct);

        var cartoes = await db.CartoesPonto.AsNoTracking()
            .Where(c => c.CompetenciaId == competenciaId && c.ColaboradorId != null)
            .Select(c => new { c.PaginaPdf, ColaboradorId = c.ColaboradorId!.Value })
            .ToListAsync(ct);

        return new EstadoAlvosAvisos(
            linhas.Where(l => l.StatusVinculo == StatusVinculo.Confirmado).Select(l => l.LinhaPlanilha).Concat(anotadas).ToHashSet(),
            paginas.Select(p => new PaginaAlvoAviso(p.PaginaInicial, p.PaginaFinal, p.Status, ligadas.Contains(p.Id))).ToList(),
            cartoes.Where(c => confirmados.Contains(c.ColaboradorId)).Select(c => c.PaginaPdf).ToHashSet());
    }
}
