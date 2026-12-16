using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Infrastructure.Conferencia;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>C01 a C05 com valores redondos e fictícios, conferidos à mão no comentário de cada caso.</summary>
public sealed class CalculadoraMedicaoTests
{
    /// <summary>D16: 8,33 + 12,10 + 5,00 + 7,39 = 32,82.</summary>
    internal static readonly PercentuaisProvisao D16 = new() { DecimoTerceiro = 8.33m, Ferias = 12.10m, FgtsRescisao = 5m, GrupoA = 7.39m };

    private static EntradaCalculo Entrada(
        int d = 30, decimal e = 6000m, decimal f = 3000m, decimal k = 30, decimal l = 0, decimal m = 0, decimal n = 0,
        decimal o = 0, decimal v = 0, decimal vaDia = 0, decimal vaDias = 0) =>
        new(d, e, f, k, l, m, n, o, v, vaDia, vaDias);

    private static ValoresCalculados Calcular(EntradaCalculo e) => CalculadoraMedicao.Calcular(e, 8.8m, D16);

    [Fact]
    public void C01_e_C02_com_falta_e_cobertura_em_dias()
    {
        // Diária 6000/30 = 200. (30 − 2 + 1) × 200 = 5800.
        var r = Calcular(Entrada(l: 2, o: 1));

        r.TotalPosto.ShouldBe(5800m);
        r.Glosa.ShouldBe(200m);
    }

    [Fact]
    public void C01_com_falta_em_horas_e_minutos()
    {
        // 4 h × 200/8,8 = 90,9090...; 30 min × 200/8,8/60 = 11,3636... → 6000 − 102,2727... = 5897,7272... → 5897,73.
        var r = Calcular(Entrada(m: 4, n: 30));

        r.TotalPosto.ShouldBe(5897.73m);
        r.Glosa.ShouldBe(102.27m);
    }

    [Fact]
    public void C01_soma_o_VT_uma_vez()
    {
        var r = Calcular(Entrada(l: 1, v: 150m));

        r.TotalPosto.ShouldBe(5950m); // 29 × 200 + 150
        r.Glosa.ShouldBe(50m);
    }

    [Fact]
    public void C01_com_mes_de_31_dias_arredonda_no_fim()
    {
        // 30 × 6000/31 = 5806,4516... → 5806,45.
        Calcular(Entrada(d: 31, k: 31, l: 1)).TotalPosto.ShouldBe(5806.45m);
    }

    [Fact]
    public void C04_e_C05_partem_do_salario_sem_arredondar()
    {
        // Y = 3000/31 × 30 = 2903,2258...; 13º 241,8387 → 241,84; férias 351,2903 → 351,29;
        // FGTS 145,1613 → 145,16; Grupo A 214,5484 → 214,55; total = 2903,2258... × 32,82% = 952,838... → 952,84.
        var r = Calcular(Entrada(d: 31, k: 31, l: 1));

        r.SalarioBruto.ShouldBe(2903.23m);
        r.DecimoTerceiro.ShouldBe(241.84m);
        r.Ferias.ShouldBe(351.29m);
        r.FgtsRescisao.ShouldBe(145.16m);
        r.GrupoA.ShouldBe(214.55m);
        r.ProvisaoTotal.ShouldBe(952.84m);
    }

    [Fact]
    public void C05_total_soma_as_provisoes_sem_arredondar_e_arredonda_so_no_fim()
    {
        // Decisão de 16/12 (como a Sollo). Percentuais de 1% para a conta ficar à vista: cada item 100,45 × 1% = 1,0045
        // → 1,00, e a soma dos itens mostrados daria 4,00; o total é 4,018 → 4,02.
        var umPorCento = new PercentuaisProvisao { DecimoTerceiro = 1m, Ferias = 1m, FgtsRescisao = 1m, GrupoA = 1m };

        var (decimo, ferias, fgts, grupoA, total) = CalculadoraMedicao.Provisoes(100.45m, umPorCento);

        (decimo, ferias, fgts, grupoA).ShouldBe((1.00m, 1.00m, 1.00m, 1.00m));
        total.ShouldBe(4.02m);
    }

    [Fact]
    public void C04_sem_dias_faturados_da_zero()
    {
        var r = Calcular(Entrada(k: 0));

        r.SalarioBruto.ShouldBe(0m);
        r.ProvisaoTotal.ShouldBe(0m);
    }

    [Fact]
    public void C03_VA()
    {
        Calcular(Entrada(vaDia: 46.38m, vaDias: 21)).VaTotal.ShouldBe(973.98m);
    }

    [Theory]
    [InlineData("2.345", "2.35")]
    [InlineData("2.344", "2.34")]
    [InlineData("-2.345", "-2.35")]
    [InlineData("0.005", "0.01")]
    public void Arredonda_meio_centavo_para_longe_do_zero(string valor, string esperado)
    {
        CalculadoraMedicao.Arredondar(decimal.Parse(valor, System.Globalization.CultureInfo.InvariantCulture))
            .ShouldBe(decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));
    }
}
