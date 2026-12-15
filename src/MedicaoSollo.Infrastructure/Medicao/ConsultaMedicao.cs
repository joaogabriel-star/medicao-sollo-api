using System.Data;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Medicao;

/// <summary>
/// A medição do mês de um contrato: linhas, avisos, dias pendentes na conferência e os parâmetros usados (o Excel
/// precisa do divisor e dos percentuais para as fórmulas).
/// </summary>
public sealed record MedicaoMes(
    MesCompetencia Mes,
    bool SemPonto,
    int Pendentes,
    IReadOnlyList<LinhaMedicaoGerada> Linhas,
    IReadOnlyList<AvisoMedicao> Avisos,
    ParametrosCalculoMedicao Parametros)
{
    public int Postos => Linhas.Count;
    public decimal ValorCheio => Linhas.Sum(l => l.Colaborador.ValorPosto ?? 0);
    public decimal TotalPostos => Linhas.Sum(l => l.Valores?.TotalPosto ?? 0);
    public decimal TotalVa => Linhas.Sum(l => l.VaTotal ?? 0);
    public decimal TotalVt => Linhas.Where(l => l.Valores is not null).Sum(l => l.VtGo ?? 0);

    /// <summary>O que as faltas descontam: Σ E + Σ V − Σ P (só linhas com valor).</summary>
    public decimal Glosa => Linhas.Where(l => l.Valores is not null).Sum(l => l.Colaborador.ValorPosto!.Value + (l.VtGo ?? 0) - l.Valores!.TotalPosto);

    public decimal FaltaDias => Linhas.Sum(l => l.FaltaDias);
    public decimal CoberturaDias => Linhas.Sum(l => l.CoberturaDias);
}

/// <summary>docs/04 4-F: lê do banco o que o cálculo precisa e chama <see cref="CalculoMedicaoMes"/>.</summary>
public static class ConsultaMedicao
{
    /// <summary>Parâmetros do mês gravados, ou o padrão (VA 0, nenhum VT).</summary>
    public static async Task<(decimal Va, IReadOnlyList<VtColaboradorMes> Vts, bool Gravados)> ParametrosDoMesAsync(
        MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, CancellationToken ct)
    {
        var dia1 = mes.PrimeiroDia;
        var gravados = await db.ParametrosMedicaoMes.AsNoTracking()
            .SingleOrDefaultAsync(p => p.ContratoId == contratoId && p.Mes == dia1, ct);
        if (gravados is null)
        {
            return (0m, Array.Empty<VtColaboradorMes>(), false);
        }

        return (gravados.Va, gravados.VtPorColaborador, true);
    }

    public static async Task<MedicaoMes> CarregarAsync(MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, CancellationToken ct)
    {
        var parametrosContrato = await db.Contratos.AsNoTracking()
            .Where(c => c.Id == contratoId)
            .Select(c => c.Parametros)
            .SingleAsync(ct);
        var (va, vts, _) = await ParametrosDoMesAsync(db, contratoId, mes, ct);

        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
        var cargos = await db.Cargos.AsNoTracking()
            .Where(c => c.ContratoId == contratoId)
            .ToDictionaryAsync(c => c.Id, ct);
        var colaboradores = (await db.Colaboradores.AsNoTracking()
                .Where(c => c.ContratoId == contratoId
                            && (c.Admissao == null || c.Admissao <= fim)
                            && (c.Demissao == null || c.Demissao >= inicio))
                .ToListAsync(ct))
            .Select(c =>
            {
                var cargo = c.CargoAtualId is { } id ? cargos.GetValueOrDefault(id) : null;
                return new ColaboradorMedicao(
                    c.Id, c.Nome, c.Matriculas.FirstOrDefault(), cargo?.Nome, c.Admissao, c.Demissao,
                    cargo?.ValorPostoContrato, cargo?.RemuneracaoContrato);
            })
            .ToList();

        var comPonto = (await db.DiasPontoExcel.AsNoTracking()
                .Where(d => d.ContratoId == contratoId && d.Data >= inicio && d.Data <= fim)
                .Select(d => d.ColaboradorId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        var conferencia = await ConsultaConferencia.CarregarAsync(db, [contratoId], mes, null, ct);
        var parametros = new ParametrosCalculoMedicao(
            va,
            vts.ToDictionary(v => v.ColaboradorId, v => v.VtGo),
            parametrosContrato.DivisorHoraDia,
            parametrosContrato.Percentuais);
        var (linhas, avisos) = CalculoMedicaoMes.Calcular(mes, colaboradores, conferencia, comPonto, parametros);
        return new MedicaoMes(mes, conferencia.SemPonto, conferencia.Dias.Count(d => d.Pendente), linhas, avisos, parametros);
    }

    /// <summary>
    /// Comando <c>comparar-medicao</c>: a medição do contrato do seed (22/2025), numa transação <c>READ ONLY</c>. Null se o
    /// contrato não existe neste banco. Nunca grava (nem o registro da geração).
    /// </summary>
    public static async Task<MedicaoMes?> CarregarDoSeedAsync(MedicaoSolloDbContext db, MesCompetencia mes, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        try
        {
            var contratoId = await db.Contratos.AsNoTracking()
                .Where(c => c.Numero == DadosSeed.NumeroContrato)
                .Select(c => (Guid?)c.Id)
                .SingleOrDefaultAsync(ct);
            return contratoId is null ? null : await CarregarAsync(db, contratoId.Value, mes, ct);
        }
        finally
        {
            await transacao.RollbackAsync(CancellationToken.None);
        }
    }
}
