using System.Data;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.PontoExcel;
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

    public decimal DiasFaturados => Linhas.Sum(l => l.DiasFaturados);
    public decimal FaltaDias => Linhas.Sum(l => l.FaltaDias);
    public decimal FaltaHoras => Linhas.Sum(l => l.FaltaHoras);
    public decimal FaltaMinutos => Linhas.Sum(l => l.FaltaMinutos);
    public decimal CoberturaDias => Linhas.Sum(l => l.CoberturaDias);

    /// <summary>Σ P das linhas com valor; null quando nenhuma linha tem valor (decisão de 15/12: <c>p: null</c>).</summary>
    public decimal? TotalPostosOuNulo => Linhas.Any(l => l.Valores is not null) ? TotalPostos : null;

    /// <summary>
    /// docs/04 4-G: Σ da glosa de cada posto em R$ (<see cref="LinhaMedicaoGerada.GlosaValor"/>, já a 2 casas); null quando
    /// nenhuma linha tem valor (como o <see cref="TotalPostosOuNulo"/>). Diferente de <see cref="Glosa"/> (Σ E + V − P),
    /// que inclui o VT.
    /// </summary>
    public decimal? GlosaTotalOuNulo => Linhas.Any(l => l.GlosaValor is not null) ? Linhas.Sum(l => l.GlosaValor ?? 0) : null;

    /// <summary>docs/04 4-H: o VA (do cargo) e o VT (do cadastro) de cada linha, gravados na geração.</summary>
    public IReadOnlyList<ValorUsadoMedicao> ValoresUsados => Linhas
        .Select(l => new ValorUsadoMedicao { ColaboradorId = l.Colaborador.Id, VaDia = l.VaDia, DiasVa = l.VaDias, VtGo = l.VtGo })
        .ToList();
}

/// <summary>docs/04 4-F: lê do banco o que o cálculo precisa e chama <see cref="CalculoMedicaoMes"/>.</summary>
public static class ConsultaMedicao
{
    /// <summary>
    /// Parâmetros do mês gravados, ou o padrão (VA null, nenhum VT). Obsoletos desde a 4-H (16/12): só o
    /// <c>GET /medicao/parametros</c> os lê; a medição usa o VA do cargo e o VT do cadastro.
    /// </summary>
    public static async Task<(decimal? Va, IReadOnlyList<VtColaboradorMes> Vts, bool Gravados)> ParametrosDoMesAsync(
        MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, CancellationToken ct)
    {
        var dia1 = mes.PrimeiroDia;
        var gravados = await db.ParametrosMedicaoMes.AsNoTracking()
            .SingleOrDefaultAsync(p => p.ContratoId == contratoId && p.Mes == dia1, ct);
        if (gravados is null)
        {
            return (null, Array.Empty<VtColaboradorMes>(), false);
        }

        return (gravados.Va, gravados.VtPorColaborador, true);
    }

    public static async Task<MedicaoMes> CarregarAsync(MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, CancellationToken ct)
    {
        var parametrosContrato = await db.Contratos.AsNoTracking()
            .Where(c => c.Id == contratoId)
            .Select(c => c.Parametros)
            .SingleAsync(ct);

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
                // 4-H: VA por dia do cargo e VT GO do cadastro (só do optante).
                return new ColaboradorMedicao(
                    c.Id, c.Nome, c.Matriculas.FirstOrDefault(), cargo?.Nome, c.Admissao, c.Demissao,
                    cargo?.ValorPostoContrato, cargo?.RemuneracaoContrato, cargo?.VaDiaContrato, c.OptanteVt ? c.VtGo : null);
            })
            .ToList();

        var comPonto = (await db.DiasPontoExcel.AsNoTracking()
                .Where(d => d.ContratoId == contratoId && d.Data >= inicio && d.Data <= fim)
                .Select(d => d.ColaboradorId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        // Saldo negativo (só informação desde a correção de 15/12; M e N são 0): os dias trabalhados com saldo negativo.
        var saldos = (await db.DiasPontoExcel.AsNoTracking()
                .Where(d => d.ContratoId == contratoId && d.Data >= inicio && d.Data <= fim
                            && d.Situacao == SituacaoDiaPonto.Trabalhado && d.SaldoMinutos < 0)
                .Select(d => new { d.ColaboradorId, d.Data, Saldo = d.SaldoMinutos!.Value })
                .ToListAsync(ct))
            .Select(d => new SaldoNegativoDia(d.ColaboradorId, d.Data, -d.Saldo))
            .ToList();

        var conferencia = await ConsultaConferencia.CarregarAsync(db, [contratoId], mes, null, ct);
        // 4-H: os parâmetros do mês (VA e VT) não entram mais: o VA vem do cargo e o VT do cadastro.
        var parametros = new ParametrosCalculoMedicao(
            0,
            new Dictionary<Guid, decimal>(),
            parametrosContrato.DivisorHoraDia,
            parametrosContrato.Percentuais);
        var (linhas, avisos) = CalculoMedicaoMes.Calcular(mes, colaboradores, conferencia, comPonto, parametros, saldos);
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

    /// <summary>
    /// Comando <c>comparar-medicao</c>: todos os colaboradores do contrato do seed (com ou sem vínculo no mês), só para
    /// explicar as linhas que não parearam. Transação <c>READ ONLY</c>; vazio se o contrato não existe.
    /// </summary>
    public static async Task<IReadOnlyList<CadastroComparacao>> CadastroDoSeedAsync(MedicaoSolloDbContext db, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        try
        {
            var colaboradores = await db.Colaboradores.AsNoTracking()
                .Where(c => db.Contratos.Any(k => k.Id == c.ContratoId && k.Numero == DadosSeed.NumeroContrato))
                .Select(c => new { c.Id, c.Nome, c.Matriculas, c.Admissao, c.Demissao })
                .ToListAsync(ct);
            return colaboradores
                .Select(c => new CadastroComparacao(c.Id, c.Nome, c.Matriculas, c.Admissao, c.Demissao))
                .ToList();
        }
        finally
        {
            await transacao.RollbackAsync(CancellationToken.None);
        }
    }
}
