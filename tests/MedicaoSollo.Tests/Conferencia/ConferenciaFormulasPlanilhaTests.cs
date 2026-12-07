using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// R19 com linhas FICTÍCIAS em mês de 31 dias, valores como a planilha grava (sem arredondar).
/// Os casos imitam os erros de agosto: Y155/Y176 (remuneração cheia) e T121 (VA zero).
/// </summary>
public sealed class ConferenciaFormulasPlanilhaTests
{
    private const decimal Tolerancia = 0.05m;

    /// <summary>E 6000, F 3000, K 31, L 1, R 46,38 × S 21. Tudo como a fórmula da planilha calcularia.</summary>
    private static LancamentoPlanilha LinhaCerta() => new()
    {
        LinhaPlanilha = 10,
        FaltaDias = 1,
        Calculados = new ValoresPlanilhaSollo
        {
            ValorPosto = 6000m, Remuneracao = 3000m, DiasFaturados = 31,
            TotalPosto = 5806.451612903226m,          // 30 × 6000/31
            ValorVaDia = 46.38m, DiasVa = 21, TotalVa = 973.98m,
            SalarioBruto = 2903.225806451613m,        // 3000/31 × 30
            DecimoTerceiro = 241.8387096774194m, Ferias = 351.2903225806452m, AdicionalFgts = 145.1612903225806m,
            GrupoA = 214.5483870967742m, TotalProvisionado = 952.8387096774194m,
        },
    };

    private static IReadOnlyList<DivergenciaCalculo> Conferir(LancamentoPlanilha linha) =>
        ConferenciaFormulasPlanilha.Conferir(linha, 31, 8.8m, CalculadoraMedicaoTests.D16, Tolerancia);

    [Fact]
    public void Linha_calculada_pela_formula_nao_diverge()
    {
        Conferir(LinhaCerta()).ShouldBeEmpty();
    }

    [Fact]
    public void Salario_com_a_remuneracao_cheia_diverge_so_no_Y()
    {
        // Como Y155 e Y176: Y = F mesmo com falta. As provisões estão certas sobre esse Y e não se repetem.
        var linha = LinhaCerta();
        linha.Calculados.SalarioBruto = 3000m;
        linha.Calculados.DecimoTerceiro = 249.9m;
        linha.Calculados.Ferias = 363m;
        linha.Calculados.AdicionalFgts = 150m;
        linha.Calculados.GrupoA = 221.7m;
        linha.Calculados.TotalProvisionado = 984.6m;

        Conferir(linha).ShouldHaveSingleItem().ShouldBe(new DivergenciaCalculo(CampoPlanilha.SalarioBruto, 2903.23m, 3000m));
    }

    [Fact]
    public void VA_zerado_com_dias_de_VA_diverge_no_T()
    {
        // Como T121.
        var linha = LinhaCerta();
        linha.Calculados.TotalVa = 0m;

        var d = Conferir(linha).ShouldHaveSingleItem();
        d.ShouldBe(new DivergenciaCalculo(CampoPlanilha.TotalVa, 973.98m, 0m));
        d.Diferenca.ShouldBe(-973.98m);
    }

    [Fact]
    public void Provisao_com_percentual_errado_diverge_no_item_e_no_total()
    {
        var linha = LinhaCerta();
        linha.Calculados.GrupoA = 2903.225806451613m * 0.0760m; // 7,60% em vez de 7,39%
        linha.Calculados.TotalProvisionado = 952.8387096774194m - 214.5483870967742m + linha.Calculados.GrupoA;

        Conferir(linha).Select(x => x.Campo).ToArray()
            .ShouldBe(new[] { CampoPlanilha.GrupoA, CampoPlanilha.TotalProvisionado });
    }

    [Theory]
    [InlineData("5806.50", true)]   // 0,05 acima do recalculado (5806,45): diverge
    [InlineData("5806.49", false)]  // 0,04: dentro da tolerância
    [InlineData("5806.40", true)]
    public void Tolerancia_de_cinco_centavos(string totalPosto, bool diverge)
    {
        var linha = LinhaCerta();
        linha.Calculados.TotalPosto = decimal.Parse(totalPosto, System.Globalization.CultureInfo.InvariantCulture);

        Conferir(linha).Any(x => x.Campo == CampoPlanilha.TotalPosto).ShouldBe(diverge);
    }

    [Fact]
    public void Falta_e_cobertura_da_linha_entram_no_P()
    {
        // L 2 e O 1 com K 31: (31 − 2 + 1) × 6000/31 = 5806,45, o mesmo P da linha certa.
        var linha = LinhaCerta();
        linha.FaltaDias = 2;
        linha.Cobertura = 1;
        linha.Calculados.SalarioBruto = 3000m / 31 * 29;
        linha.Calculados.DecimoTerceiro = linha.Calculados.SalarioBruto * 0.0833m;
        linha.Calculados.Ferias = linha.Calculados.SalarioBruto * 0.121m;
        linha.Calculados.AdicionalFgts = linha.Calculados.SalarioBruto * 0.05m;
        linha.Calculados.GrupoA = linha.Calculados.SalarioBruto * 0.0739m;
        linha.Calculados.TotalProvisionado = linha.Calculados.SalarioBruto * 0.3282m;

        Conferir(linha).ShouldBeEmpty();
    }

    [Fact]
    public void Sem_dias_faturados_P_e_Y_nao_sao_conferidos()
    {
        var linha = LinhaCerta();
        linha.Calculados.DiasFaturados = null;
        linha.Calculados.TotalPosto = 1m;
        linha.Calculados.SalarioBruto = 3000m; // não conferido; as provisões são conferidas sobre ele e batem
        linha.Calculados.DecimoTerceiro = 249.9m;
        linha.Calculados.Ferias = 363m;
        linha.Calculados.AdicionalFgts = 150m;
        linha.Calculados.GrupoA = 221.7m;
        linha.Calculados.TotalProvisionado = 984.6m;

        Conferir(linha).ShouldBeEmpty();
    }
}
