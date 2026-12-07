using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>Uma coluna calculada da planilha que não bate com a fórmula: os dois valores lado a lado (R19).</summary>
public sealed record DivergenciaCalculo(CampoPlanilha Campo, decimal Sistema, decimal Sollo)
{
    public decimal Diferenca => Sollo - Sistema;
}

/// <summary>
/// R19: confere cada coluna calculada pela Sollo refazendo a fórmula com as colunas DA PRÓPRIA LINHA, como vieram.
/// Assim cada erro aparece uma vez, na coluna em que nasceu (Y155 e Y176 com a remuneração cheia; T121 com VA zero) e
/// não se repete nas colunas que dependem dela: as provisões partem do Y da Sollo, não do Y refeito. Diferenças de
/// lançamento (falta, cobertura, dias) são da conta do ponto (R01/R09), não daqui.
/// <list type="bullet">
/// <item>P (TOTAL DO POSTO) ← E, K, L, M, N, O, V;</item>
/// <item>T (VALOR TOTAL DO VA) ← R × S;</item>
/// <item>Y (SALÁRIO BRUTO) ← F, K, L;</item>
/// <item>Z, AA, AB, AC ← Y da Sollo × percentual; AD ← soma dos quatro.</item>
/// </list>
/// Coluna sem valor, ou sem as entradas da sua fórmula, não é conferida. Diverge quando a diferença é de
/// <c>toleranciaValoresReais</c> (R$ 0,05) ou mais.
/// </summary>
public static class ConferenciaFormulasPlanilha
{
    public static IReadOnlyList<DivergenciaCalculo> Conferir(
        LancamentoPlanilha linha, int diasNoMes, decimal divisorHoraDia, PercentuaisProvisao percentuais, decimal tolerancia)
    {
        var c = linha.Calculados;
        var divergencias = new List<DivergenciaCalculo>();

        void Comparar(CampoPlanilha campo, decimal? sollo, decimal? sistemaSemArredondar)
        {
            if (sollo is not { } s || sistemaSemArredondar is not { } bruto)
            {
                return;
            }

            var sistema = CalculadoraMedicao.Arredondar(bruto);
            if (Math.Abs(s - sistema) >= tolerancia)
            {
                divergencias.Add(new DivergenciaCalculo(campo, sistema, s));
            }
        }

        // P
        if (c.ValorPosto is { } e && c.DiasFaturados is { } k)
        {
            var entrada = new EntradaCalculo(
                diasNoMes, e, c.Remuneracao ?? 0, k, linha.FaltaDias ?? 0, linha.FaltaHoras ?? 0, linha.FaltaMinutos ?? 0,
                linha.Cobertura ?? 0, c.ValorVtGo ?? 0, 0, 0);
            Comparar(CampoPlanilha.TotalPosto, c.TotalPosto, CalculadoraMedicao.TotalPostoSemArredondar(entrada, divisorHoraDia));
        }

        // T
        if (c.ValorVaDia is { } vaDia && c.DiasVa is { } vaDias)
        {
            Comparar(CampoPlanilha.TotalVa, c.TotalVa, vaDia * vaDias);
        }

        // Y
        if (c.Remuneracao is { } f && c.DiasFaturados is { } kY)
        {
            Comparar(CampoPlanilha.SalarioBruto, c.SalarioBruto,
                CalculadoraMedicao.SalarioBrutoSemArredondar(f, kY, linha.FaltaDias ?? 0));
        }

        // Z a AD, a partir do Y da Sollo.
        if (c.SalarioBruto is { } y)
        {
            var (decimo, ferias, fgts, grupoA, total) = CalculadoraMedicao.Provisoes(y, percentuais);
            Comparar(CampoPlanilha.DecimoTerceiro, c.DecimoTerceiro, decimo);
            Comparar(CampoPlanilha.Ferias, c.Ferias, ferias);
            Comparar(CampoPlanilha.AdicionalFgts, c.AdicionalFgts, fgts);
            Comparar(CampoPlanilha.GrupoA, c.GrupoA, grupoA);
            Comparar(CampoPlanilha.TotalProvisionado, c.TotalProvisionado, total);
        }

        return divergencias;
    }
}
