using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>3c-B: observações da fiscalização nas linhas da planilha (<see cref="ObservacaoOficio"/>).</summary>
public static class ConsultasObservacoes
{
    /// <summary>Pendências de observação da competência (manuais, sem chave, com o número da linha).</summary>
    public static IQueryable<Pendencia> Observacoes(this MedicaoSolloDbContext db, Guid competenciaId) =>
        db.Pendencias.Where(p => p.CompetenciaId == competenciaId && p.Regra == RegraId.Manual
                                 && p.ChaveIdentidade == null && p.LinhaPlanilha != null);

    /// <summary><c>VinculoLinhaPlanilhaDto.observacaoOficio</c> por número da linha.</summary>
    public static async Task<IReadOnlyDictionary<int, ObservacaoOficioDto>> ObservacoesOficioAsync(
        this MedicaoSolloDbContext db, Guid competenciaId, CancellationToken ct) =>
        (await db.Observacoes(competenciaId).AsNoTracking()
            .Select(p => new { Linha = p.LinhaPlanilha!.Value, p.Id, p.Texto, p.CriadaEm })
            .ToListAsync(ct))
        .GroupBy(p => p.Linha)
        .ToDictionary(g => g.Key, g =>
        {
            var ultima = g.MaxBy(p => p.CriadaEm)!;
            return new ObservacaoOficioDto(ultima.Id, ultima.Texto);
        });
}
