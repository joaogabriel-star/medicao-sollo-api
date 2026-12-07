using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Dias do mês em que a pessoa tem vínculo com o posto (K, "dias faturados"), contando o dia da admissão e o da
/// demissão, como o Conferidor (<c>inV</c>). Admissão desconhecida (D2) = desde o dia 1; demissão depois do mês = até o
/// último dia (Q7).
/// </summary>
public sealed record VinculoMes(DateOnly Inicio, DateOnly Fim)
{
    public int Dias => Fim.DayNumber - Inicio.DayNumber + 1;

    public bool Contem(DateOnly data) => Inicio <= data && data <= Fim;

    /// <summary>Vínculo sem nenhum dia no mês (K = 0): nada conta, só a cobertura do posto fora do vínculo.</summary>
    public static VinculoMes Vazio(MesCompetencia mes) => new(mes.PrimeiroDia, mes.PrimeiroDia.AddDays(-1));

    /// <summary>Null quando o vínculo não toca o mês (admitido depois ou demitido antes).</summary>
    public static VinculoMes? NoMes(MesCompetencia mes, DateOnly? admissao, DateOnly? demissao)
    {
        var inicio = admissao is { } a && a > mes.PrimeiroDia ? a : mes.PrimeiroDia;
        var fim = demissao is { } d && d < mes.UltimoDia ? d : mes.UltimoDia;
        return inicio <= fim ? new VinculoMes(inicio, fim) : null;
    }
}
