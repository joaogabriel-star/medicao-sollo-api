using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Dias úteis da competência (etapa 3a, passo 2). Feriado = data de <c>feriadosExtras</c> do contrato, ou dia de semana
/// em que metade ou mais dos cartões que têm aquele dia marcam feriado ou ponto facultativo (técnica do Conferidor,
/// docs/03 seção 6). Recalculado a cada processamento, só em memória.
/// </summary>
public sealed class CalendarioCompetencia
{
    private CalendarioCompetencia(MesCompetencia mes, IReadOnlySet<DateOnly> detectados, IReadOnlySet<DateOnly> extras)
    {
        Mes = mes;
        FeriadosDetectados = detectados;
        FeriadosExtras = extras;
        Feriados = detectados.Union(extras).ToHashSet();
    }

    public MesCompetencia Mes { get; }

    /// <summary>Detectados nos cartões (≥ 50% dos cartões com o dia).</summary>
    public IReadOnlySet<DateOnly> FeriadosDetectados { get; }

    /// <summary>Do parâmetro do contrato, só os deste mês.</summary>
    public IReadOnlySet<DateOnly> FeriadosExtras { get; }

    public IReadOnlySet<DateOnly> Feriados { get; }

    public bool EhUtil(DateOnly data) =>
        data.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !Feriados.Contains(data);

    public IEnumerable<DateOnly> Dias => Enumerable.Range(0, Mes.DiasNoMes).Select(i => Mes.PrimeiroDia.AddDays(i));

    public IEnumerable<DateOnly> DiasUteis => Dias.Where(EhUtil);

    /// <summary>Null só num mês sem dia útil (todos feriados), o que não acontece na prática.</summary>
    public DateOnly? PrimeiroDiaUtil => DiasUteis.Select(d => (DateOnly?)d).FirstOrDefault();

    /// <param name="cartoes">Os cartões que contam para a detecção (o processador passa os dos colaboradores da planilha).</param>
    public static CalendarioCompetencia Montar(MesCompetencia mes, IEnumerable<CartaoLido> cartoes, IEnumerable<DateOnly> feriadosExtras)
    {
        var porData = cartoes
            .SelectMany(c => c.Dias)
            .GroupBy(d => d.Data)
            .ToDictionary(g => g.Key, g => (Total: g.Count(), Feriado: g.Count(d => d.TipoDia == TipoDiaPonto.Feriado)));

        var detectados = Enumerable.Range(0, mes.DiasNoMes)
            .Select(i => mes.PrimeiroDia.AddDays(i))
            .Where(d => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            .Where(d => porData.TryGetValue(d, out var c) && c.Total > 0 && c.Feriado * 2 >= c.Total)
            .ToHashSet();

        var extras = feriadosExtras.Where(d => d.Year == mes.Ano && d.Month == mes.Mes).ToHashSet();
        return new CalendarioCompetencia(mes, detectados, extras);
    }
}
