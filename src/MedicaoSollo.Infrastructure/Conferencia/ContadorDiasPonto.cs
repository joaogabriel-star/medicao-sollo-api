namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// A conta do ponto de uma linha, nos termos da fórmula da planilha (K − L + O), para dar o mesmo total de dias
/// pagos do Conferidor (<c>pagosPonto</c>, verificação 2):
/// <list type="bullet">
/// <item>K: dias do vínculo no mês (corridos);</item>
/// <item>L: dias úteis do vínculo com ausência, cobertos ou não, menos os isentos (férias da R17 com Q28 desligado);</item>
/// <item>O: dessas ausências, as que tiveram cobertura efetiva, mais os dias cobertos fora do vínculo
/// (cobertura depois do desligamento, como o Conferidor);</item>
/// <item>dias de VA (Q27.1): dias úteis do vínculo, menos os sem VA (falta, licença, férias, desligamento, sem marcação).</item>
/// </list>
/// </summary>
public sealed record ContaPonto(
    int DiasVinculo,
    int Faltas,
    int Coberturas,
    int VaDias,
    IReadOnlyList<DateOnly> AusenciasSemCobertura,
    IReadOnlyList<DateOnly> AusenciasCobertas,
    IReadOnlyList<DateOnly> CobertasForaDoVinculo,
    IReadOnlyList<DateOnly> AusenciasIsentas)
{
    /// <summary>K − L + O.</summary>
    public int DiasPagos => DiasVinculo - Faltas + Coberturas;

    /// <summary>As datas dos <see cref="VaDias"/> (Q29: o VA usa o valor/dia vigente em cada dia).</summary>
    public IReadOnlyList<DateOnly> DiasComVa { get; init; } = [];

    /// <summary>O vínculo usado na conta (dias da ausência, v0.8). Nulo só em contas montadas à mão nos testes.</summary>
    public VinculoMes? Vinculo { get; init; }
}

public static class ContadorDiasPonto
{
    /// <param name="coberto">Titular com cobertura efetiva na data (<see cref="ResultadoConciliacao.Coberto"/>).</param>
    /// <param name="isento">Ausência que não vira falta (férias de cargo da R17 com o Q28 desligado; dispensa antes da D5).</param>
    public static ContaPonto Contar(
        VinculoMes vinculo, IReadOnlyList<DiaAvaliado> dias, Func<DateOnly, bool> coberto,
        Func<DiaAvaliado, bool> isento, bool descontoVaFalta)
    {
        var semCobertura = new List<DateOnly>();
        var cobertas = new List<DateOnly>();
        var foraDoVinculo = new List<DateOnly>();
        var isentas = new List<DateOnly>();
        var uteis = 0;
        var semVa = 0;
        var comVa = new List<DateOnly>();

        foreach (var dia in dias.OrderBy(d => d.Data))
        {
            if (!vinculo.Contem(dia.Data))
            {
                if (coberto(dia.Data))
                {
                    foraDoVinculo.Add(dia.Data);
                }

                continue;
            }

            if (!dia.Util)
            {
                continue;
            }

            uteis++;
            if (dia.SemVa)
            {
                semVa++;
            }

            if (!dia.SemVa || !descontoVaFalta)
            {
                comVa.Add(dia.Data);
            }

            if (!dia.Ausente)
            {
                continue;
            }

            if (isento(dia))
            {
                isentas.Add(dia.Data);
            }
            else if (coberto(dia.Data))
            {
                cobertas.Add(dia.Data);
            }
            else
            {
                semCobertura.Add(dia.Data);
            }
        }

        return new ContaPonto(
            vinculo.Dias,
            semCobertura.Count + cobertas.Count,
            cobertas.Count + foraDoVinculo.Count,
            uteis - (descontoVaFalta ? semVa : 0),
            semCobertura, cobertas, foraDoVinculo, isentas)
        {
            DiasComVa = comVa,
            Vinculo = vinculo,
        };
    }
}
