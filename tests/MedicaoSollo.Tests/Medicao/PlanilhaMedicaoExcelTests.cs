using ClosedXML.Excel;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Medicao;

namespace MedicaoSollo.Tests.Medicao;

/// <summary>
/// docs/04 4-F (M4, passo 3): o Excel no layout D18 (A–AD, fórmulas vivas, valores gravados) e a comparação com a
/// planilha da Sollo. A "planilha da Sollo" dos testes é o próprio arquivo gerado (lido pelo importador de sempre),
/// com uma célula alterada à mão. Só dados fictícios, dezembro de 2081.
/// </summary>
public sealed class PlanilhaMedicaoExcelTests
{
    private static readonly MesCompetencia Dezembro = MesCompetencia.De(2081, 12);
    private static readonly PercentuaisProvisao Percentuais = new() { DecimoTerceiro = 8.33m, Ferias = 12.10m, FgtsRescisao = 5m, GrupoA = 7.39m };

    private static readonly ColaboradorMedicao Ana =
        new(Guid.NewGuid(), "Ana Planilha Ficticia M4", "0123", "Recepcionista", new DateOnly(2080, 1, 2), null, 3100m, 1550m);

    private static readonly ColaboradorMedicao Bia =
        new(Guid.NewGuid(), "Bia Planilha Ficticia M4", "4567", "Copeira", new DateOnly(2080, 1, 2), new DateOnly(2081, 12, 21), 1000m, 1000m);

    private static readonly ColaboradorMedicao Caio =
        new(Guid.NewGuid(), "Caio Planilha Ficticio M4", "8910", "Cargo Sem Valor", new DateOnly(2080, 1, 2), null, null, null);

    private static MedicaoMes Medicao()
    {
        var parametros = new ParametrosCalculoMedicao(46.38m, new Dictionary<Guid, decimal> { [Ana.Id] = 123.45m }, 8.8m, Percentuais);
        var falta = new DiaConferencia(Guid.Empty, Ana.Id, new DateOnly(2081, 12, 3),
            new DiaPontoConferencia(Guid.Empty, Ana.Id, new DateOnly(2081, 12, 3), SituacaoDiaPonto.SemBatida, null, null), [],
            ConferenciaDiaPonto.Avaliar(new PontoDiaConferencia(SituacaoDiaPonto.SemBatida, null), []), null, StatusConferencia.Confirmado);
        var meio = new RegistroDiaConferencia(Guid.NewGuid(), TipoDocumentoAusencia.AtestadoMedico, 0.5m, StatusRegistroAusencia.Confirmado, true, false, false);
        var coberto = new DiaConferencia(Guid.Empty, Bia.Id, new DateOnly(2081, 12, 4), null, [meio],
            ConferenciaDiaPonto.Avaliar(null, [meio]), null, StatusConferencia.Confirmado);
        var conferencia = new ConferenciaMes(false, [falta, coberto]);
        var (linhas, avisos) = CalculoMedicaoMes.Calcular(Dezembro, [Caio, Bia, Ana], conferencia, new HashSet<Guid> { Ana.Id, Bia.Id, Caio.Id }, parametros);
        return new MedicaoMes(Dezembro, false, 0, linhas, avisos, parametros);
    }

    [Fact]
    public void Layout_A_a_AD_com_formulas_e_valores_gravados()
    {
        var medicao = Medicao();
        using var livro = new XLWorkbook(new MemoryStream(PlanilhaMedicaoExcel.Gerar(medicao)));

        livro.Worksheets.Count.ShouldBe(1);
        var aba = livro.Worksheet(1);
        aba.Name.ShouldBe(PlanilhaMedicaoExcel.NomeAba);
        aba.Row(1).CellsUsed().Count().ShouldBe(30); // A a AD
        aba.Cell("AD1").GetString().ShouldBe("TOTAL A SER PROVISIONADO (32,82%)");
        aba.Cell("Z1").GetString().ShouldBe("13° SALÁRIO (8,33%)");

        // Linha 2 = Ana (ordem por nome): falta de 1 dia em 31, VT 123,45, VA 46,38 × 23 úteis.
        aba.Cell("H2").GetString().ShouldBe(Ana.Nome);
        aba.Cell("G2").GetString().ShouldBe("0123");
        aba.Cell("G2").DataType.ShouldBe(XLDataType.Text);
        aba.Cell("B2").GetDateTime().ShouldBe(new DateTime(2081, 12, 1));
        aba.Cell("K2").GetDouble().ShouldBe(31d);
        aba.Cell("L2").GetDouble().ShouldBe(1d);
        aba.Cell("Q2").GetDouble().ShouldBe(123.45d);
        aba.Cell("P2").HasFormula.ShouldBeTrue();
        aba.Cell("P2").FormulaA1.ShouldContain("ROUND(");
        aba.Cell("Y2").HasFormula.ShouldBeTrue();
        // AD soma as provisões sem arredondar item a item e arredonda só o total (16/12), não SUM(Z:AC).
        aba.Cell("AD2").FormulaA1.ShouldStartWith("ROUND(");
        aba.Cell("AD2").FormulaA1.ShouldNotContain("Z2");
        aba.Cell("U2").IsEmpty().ShouldBeTrue();
        aba.Cell("W2").IsEmpty().ShouldBeTrue();

        // Os valores gravados no arquivo (o que se vê sem recalcular) batem com o cálculo em decimal.
        var ana = medicao.Linhas[0];
        Gravado(aba.Cell("P2")).ShouldBe(ana.Valores!.TotalPosto);
        Gravado(aba.Cell("T2")).ShouldBe(ana.Valores.VaTotal);
        Gravado(aba.Cell("Y2")).ShouldBe(ana.Valores.SalarioBruto);
        Gravado(aba.Cell("Z2")).ShouldBe(ana.Valores.DecimoTerceiro);
        Gravado(aba.Cell("AD2")).ShouldBe(ana.Valores.ProvisaoTotal);

        // Linha 4 = Caio, cargo sem valor: sem E, F, P, Y e provisões; "NÃO OPTANTE".
        aba.Cell("H4").GetString().ShouldBe(Caio.Nome);
        foreach (var coluna in new[] { "E", "F", "P", "Y", "Z", "AD" })
        {
            aba.Cell($"{coluna}4").IsEmpty().ShouldBeTrue(coluna);
        }

        aba.Cell("Q4").GetString().ShouldBe(PlanilhaMedicaoExcel.NaoOptante);

        // Linha de totais.
        aba.Cell("H5").GetString().ShouldBe("TOTAL");
        Gravado(aba.Cell("P5")).ShouldBe(medicao.TotalPostos);
    }

    [Fact]
    public void O_importador_da_Sollo_le_o_arquivo_gerado()
    {
        var medicao = Medicao();
        var leitura = LeitorPlanilha.Ler(new MemoryStream(PlanilhaMedicaoExcel.Gerar(medicao)), Dezembro);

        leitura.Sucesso.ShouldBeTrue();
        leitura.Linhas.Count.ShouldBe(3); // a linha TOTAL fica de fora
        leitura.Cabecalho!.Count.ShouldBe(30);
        var bia = leitura.Linhas.Single(l => l.Nome == Bia.Nome);
        (bia.FaltaDias, bia.Cobertura, bia.Calculados.DiasFaturados).ShouldBe(((decimal?)10.5m, (decimal?)0.5m, (decimal?)31m));
        bia.Demissao.ShouldBe(new DateOnly(2081, 12, 21));
        bia.OptanteVt.ShouldBe(false);
    }

    [Fact]
    public void Comparar_o_gerado_com_ele_mesmo_nao_tem_diferenca()
    {
        var medicao = Medicao();
        var leitura = LeitorPlanilha.Ler(new MemoryStream(PlanilhaMedicaoExcel.Gerar(medicao)), Dezembro);

        var relatorio = ComparacaoMedicao.Comparar(medicao, leitura);

        (relatorio.LinhasSollo, relatorio.LinhasSistema, relatorio.PareadasPorMatricula, relatorio.PareadasPorNome,
            relatorio.SoNaSollo, relatorio.SoNoSistema, relatorio.Ambiguas).ShouldBe((3, 3, 3, 0, 0, 0, 0));
        relatorio.Colunas.ShouldAllBe(c => c.Diferentes == 0);
        relatorio.Colunas.Single(c => c.Letra == "P").TotalSollo.ShouldBe(medicao.TotalPostos);
    }

    [Fact]
    public void Comparar_conta_diferencas_por_coluna_e_pareia_pelo_nome_sem_matricula()
    {
        var medicao = Medicao();
        using var livro = new XLWorkbook(new MemoryStream(PlanilhaMedicaoExcel.Gerar(medicao)));
        var aba = livro.Worksheet(1);
        aba.Cell("L3").Value = 12.5;         // Bia: 2 dias de falta a mais que o sistema
        aba.Cell("G4").Value = string.Empty; // Caio sem matrícula: pareia pelo nome
        aba.Row(2).InsertRowsBelow(1);
        aba.Cell("H3").Value = "Pessoa So Na Sollo";
        using var fluxo = new MemoryStream();
        livro.SaveAs(fluxo, new SaveOptions { EvaluateFormulasBeforeSaving = true }); // P e Y da Bia seguem o L novo
        fluxo.Position = 0;

        var relatorio = ComparacaoMedicao.Comparar(medicao, LeitorPlanilha.Ler(fluxo, Dezembro));

        (relatorio.PareadasPorMatricula, relatorio.PareadasPorNome, relatorio.SoNaSollo, relatorio.SoNoSistema).ShouldBe((2, 1, 1, 0));
        var l = relatorio.Colunas.Single(c => c.Letra == "L");
        (l.Comparadas, l.Diferentes, l.SomaDiferencas).ShouldBe((3, 1, -2m));
        // P da Bia: 1.000/31 × (31 − 10,5 + 0,5) = 677,42 no sistema; 1.000/31 × (31 − 12,5 + 0,5) = 612,90 na "Sollo".
        var p = relatorio.Colunas.Single(c => c.Letra == "P");
        (p.Diferentes, p.SomaDiferencas).ShouldBe((1, 64.52m));
        relatorio.Colunas.Where(c => c.Letra is "E" or "F" or "K" or "M" or "N" or "O" or "R" or "S" or "T" or "V")
            .ShouldAllBe(c => c.Diferentes == 0);

        var saida = string.Join('\n', ComparacaoMedicao.Linhas(Dezembro, relatorio));
        saida.ShouldContain("H: NOME");
        saida.ShouldNotContain("Ficticia");
        saida.ShouldNotContain("Ficticio");
        saida.ShouldNotContain("Sollo Na");
        saida.ShouldNotContain("0123");
    }

    [Fact]
    public void Faltas_da_Sollo_com_as_formulas_do_Excel_nao_tem_diferenca()
    {
        // A "Sollo" lança outras faltas para a Bia (L, M e N) e o Excel recalcula P, Y e provisões com as fórmulas vivas:
        // a nossa fórmula, com essas mesmas faltas, tem de dar o mesmo resultado (só a falta difere, não a fórmula).
        var medicao = Medicao();
        using var livro = new XLWorkbook(new MemoryStream(PlanilhaMedicaoExcel.Gerar(medicao)));
        var aba = livro.Worksheet(1);
        aba.Cell("L3").Value = 12.5;
        aba.Cell("M3").Value = 1;
        aba.Cell("N3").Value = 10;
        // Sem mudança de estrutura, o ClosedXML mantém o valor guardado das fórmulas: regravá-las força o recálculo.
        foreach (var coluna in new[] { "P", "Y", "Z", "AA", "AB", "AC", "AD" })
        {
            var celula = aba.Cell($"{coluna}3");
            celula.FormulaA1 = celula.FormulaA1;
        }

        using var fluxo = new MemoryStream();
        livro.SaveAs(fluxo, new SaveOptions { EvaluateFormulasBeforeSaving = true });
        fluxo.Position = 0;
        var leitura = LeitorPlanilha.Ler(fluxo, Dezembro);

        var normal = ComparacaoMedicao.Comparar(medicao, leitura);
        var comFaltas = ComparacaoMedicao.Comparar(medicao, leitura, faltasDaSollo: true);

        normal.Colunas.Single(c => c.Letra == "P").Diferentes.ShouldBe(1);
        comFaltas.ColunasFaltasDaSollo!.ShouldAllBe(c => c.Diferentes == 0);
        comFaltas.SemValorFaltasDaSollo.ShouldBe(1); // Caio: cargo sem valor
        comFaltas.ColunasFaltasDaSollo!.Single(c => c.Letra == "P").Comparadas.ShouldBe(2);
    }

    [Fact]
    public void Letras_das_colunas()
    {
        ComparacaoMedicao.Letra(1).ShouldBe("A");
        ComparacaoMedicao.Letra(26).ShouldBe("Z");
        ComparacaoMedicao.Letra(27).ShouldBe("AA");
        ComparacaoMedicao.Letra(30).ShouldBe("AD");
    }

    private static decimal Gravado(IXLCell celula) =>
        Math.Round((decimal)(celula.HasFormula ? celula.CachedValue : celula.Value).GetNumber(), 2);
}
