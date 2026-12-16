using MedicaoSollo.Domain.Contratos;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>Entradas das fórmulas, com as letras da planilha (docs/01 seção 7). Dinheiro sempre decimal.</summary>
/// <param name="DiasNoMes">d.</param>
/// <param name="ValorPosto">E.</param>
/// <param name="Remuneracao">F.</param>
/// <param name="DiasFaturados">K.</param>
/// <param name="FaltaDias">L.</param>
/// <param name="FaltaHoras">M.</param>
/// <param name="FaltaMinutos">N.</param>
/// <param name="CoberturaDias">O.</param>
/// <param name="Vt">V (valor mensal, somado uma vez, como na fórmula de P).</param>
/// <param name="VaDia">R.</param>
/// <param name="VaDias">S.</param>
public sealed record EntradaCalculo(
    int DiasNoMes, decimal ValorPosto, decimal Remuneracao, decimal DiasFaturados, decimal FaltaDias,
    decimal FaltaHoras, decimal FaltaMinutos, decimal CoberturaDias, decimal Vt, decimal VaDia, decimal VaDias);

/// <summary>Resultados, já arredondados a centavos.</summary>
public sealed record ValoresCalculados(
    decimal TotalPosto, decimal Glosa, decimal VaTotal, decimal SalarioBruto,
    decimal DecimoTerceiro, decimal Ferias, decimal FgtsRescisao, decimal GrupoA, decimal ProvisaoTotal);

/// <summary>
/// C01 a C05, as mesmas fórmulas da planilha da Sollo (conferidas nas fórmulas de agosto):
/// <list type="bullet">
/// <item>C01: P = (K − L + O) × E/d − M × E/(d × 8,8) − N × E/(d × 8,8 × 60) + V;</item>
/// <item>C02: glosa = E − P;</item>
/// <item>C03: VA = R × S;</item>
/// <item>C04: Y = F/K × (K − L) (zero quando K = 0);</item>
/// <item>C05: provisões = Y × percentual de cada item; total = soma dos itens.</item>
/// </list>
/// A planilha não arredonda nada. Aqui cada valor é arredondado a 2 casas (meio para longe do zero) no fim da sua conta;
/// as provisões partem do Y sem arredondar, como na planilha. O total (AD) soma as provisões SEM arredondar item a item
/// e só então arredonda (decisão da coordenação de 16/12, como a Sollo): pode diferir em centavos da soma dos itens
/// mostrados.
/// </summary>
public static class CalculadoraMedicao
{
    public static decimal Arredondar(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    public static ValoresCalculados Calcular(EntradaCalculo e, decimal divisorHoraDia, PercentuaisProvisao percentuais)
    {
        var totalPosto = Arredondar(TotalPostoSemArredondar(e, divisorHoraDia));
        var salario = SalarioBrutoSemArredondar(e.Remuneracao, e.DiasFaturados, e.FaltaDias);
        var (decimo, ferias, fgts, grupoA, total) = Provisoes(salario, percentuais);

        return new ValoresCalculados(
            totalPosto,
            Arredondar(e.ValorPosto) - totalPosto,
            Arredondar(e.VaDia * e.VaDias),
            Arredondar(salario),
            decimo, ferias, fgts, grupoA, total);
    }

    /// <summary>C01 sem arredondar.</summary>
    public static decimal TotalPostoSemArredondar(EntradaCalculo e, decimal divisorHoraDia)
    {
        if (e.DiasNoMes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(e), "O mês precisa ter dias.");
        }

        var diaria = e.ValorPosto / e.DiasNoMes;
        var hora = diaria / divisorHoraDia;
        return (e.DiasFaturados - e.FaltaDias + e.CoberturaDias) * diaria
               - e.FaltaHoras * hora
               - e.FaltaMinutos * hora / 60
               + e.Vt;
    }

    /// <summary>C04 sem arredondar.</summary>
    public static decimal SalarioBrutoSemArredondar(decimal remuneracao, decimal diasFaturados, decimal faltaDias) =>
        diasFaturados == 0 ? 0 : remuneracao / diasFaturados * (diasFaturados - faltaDias);

    /// <summary>
    /// C05 a partir de um Y (sem arredondar). Percentuais "humanos": 8,33 = 8,33%. Cada item é arredondado; o total é a
    /// soma dos itens SEM arredondar, arredondada só no fim (decisão de 16/12, como a Sollo).
    /// </summary>
    public static (decimal DecimoTerceiro, decimal Ferias, decimal FgtsRescisao, decimal GrupoA, decimal Total) Provisoes(
        decimal salarioBruto, PercentuaisProvisao p)
    {
        var decimo = salarioBruto * p.DecimoTerceiro / 100;
        var ferias = salarioBruto * p.Ferias / 100;
        var fgts = salarioBruto * p.FgtsRescisao / 100;
        var grupoA = salarioBruto * p.GrupoA / 100;
        return (Arredondar(decimo), Arredondar(ferias), Arredondar(fgts), Arredondar(grupoA),
            Arredondar(decimo + ferias + fgts + grupoA));
    }
}
