using MedicaoSollo.Api.ComandosLocais;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Medicao;

namespace MedicaoSollo.Tests.Medicao;

/// <summary>
/// docs/04 4-F (pedido de 15/12): o comparador com <c>--faltas-da-sollo</c>, a diferença em E por cargo, os motivos das
/// linhas só de um lado e os avisos por código. Linhas montadas à mão, nomes inventados e bem diferentes entre si (a
/// semelhança de nomes não pode passar de 0,88 sem querer). Novembro de 2082 (30 dias); E = 3.000 = 100 por dia.
/// </summary>
public sealed class ComparacaoMedicaoTests
{
    private static readonly MesCompetencia Novembro = MesCompetencia.De(2082, 11);
    private static readonly PercentuaisProvisao Percentuais = new() { DecimoTerceiro = 8.33m, Ferias = 12.10m, FgtsRescisao = 5m, GrupoA = 7.39m };
    private static readonly ParametrosCalculoMedicao Parametros = new(0, new Dictionary<Guid, decimal>(), 8.8m, Percentuais);

    private static DateOnly N(int dia) => new(2082, 11, dia);

    private static ColaboradorMedicao Colaborador(
        string nome, string? matricula, string? cargo = "Recepcionista", decimal? valorPosto = 3000m, decimal? remuneracao = 1500m,
        DateOnly? demissao = null) =>
        new(Guid.NewGuid(), nome, matricula, cargo, new DateOnly(2080, 1, 2), demissao, valorPosto, remuneracao);

    private static LinhaMedicaoGerada Sistema(ColaboradorMedicao c) => CalculoMedicaoMes.Linha(c, Novembro, [], Parametros);

    /// <summary>Linha da Sollo com os valores que a mesma fórmula daria para L, M, N e O (ou os dados à mão).</summary>
    private static LinhaPlanilhaLida Sollo(
        string nome, string? matricula, string? cargo = "Recepcionista", decimal valorPosto = 3000m, decimal l = 0, decimal m = 0,
        decimal n = 0, decimal o = 0, decimal ajusteP = 0, DateOnly? demissao = null)
    {
        var v = CalculadoraMedicao.Calcular(new EntradaCalculo(30, valorPosto, 1500m, 30, l, m, n, o, 0, 0, 0), 8.8m, Percentuais);
        var calculados = new ValoresCalculadosSollo(
            valorPosto, 1500m, 30, v.TotalPosto + ajusteP, null, null, null, null, null, null,
            v.SalarioBruto, v.DecimoTerceiro, v.Ferias, v.FgtsRescisao, v.GrupoA, v.ProvisaoTotal);
        return new LinhaPlanilhaLida(2, nome, matricula, cargo, null, Novembro.PrimeiroDia, new DateOnly(2080, 1, 2), demissao,
            l, m, n, o, false, null, null, calculados);
    }

    private static MedicaoMes Medicao(IReadOnlyList<LinhaMedicaoGerada> linhas, params AvisoMedicao[] avisos) =>
        new(Novembro, false, 0, linhas, avisos, Parametros);

    private static ResultadoLeituraPlanilha Planilha(params LinhaPlanilhaLida[] linhas) => new("Medicao", 1, linhas, [], []);

    private static DiferencaColuna Coluna(IEnumerable<DiferencaColuna> colunas, string letra) => colunas.Single(c => c.Letra == letra);

    // ------------------------------------------------------------------ --faltas-da-sollo

    [Fact]
    public void Faltas_da_Sollo_com_a_mesma_formula_nao_tem_diferenca()
    {
        var c = Colaborador("Alfa Ficticio Um", "1001");
        // A Sollo lançou 1 dia, 1 h e 15 min: P = 2.900 − 1 × 100/8,8 − 15 × 100/8,8/60 = 2.885,7954... → 2.885,80.
        var sollo = Sollo("Alfa Ficticio Um", "1001", l: 1, m: 1, n: 15);
        sollo.Calculados.TotalPosto.ShouldBe(2885.80m);

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(c)]), Planilha(sollo), faltasDaSollo: true);

        r.ColunasFaltasDaSollo!.Select(x => x.Letra).ShouldBe(["E", "F", "P", "Y", "Z", "AA", "AB", "AC", "AD"]);
        r.ColunasFaltasDaSollo!.ShouldAllBe(x => x.Diferentes == 0 && x.Comparadas == 1);
        r.SemValorFaltasDaSollo.ShouldBe(0);
    }

    [Fact]
    public void Sem_a_opcao_a_diferenca_de_faltas_aparece_em_P()
    {
        var c = Colaborador("Alfa Ficticio Um", "1001");
        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(c)]), Planilha(Sollo("Alfa Ficticio Um", "1001", l: 1, m: 1, n: 15)));

        r.ColunasFaltasDaSollo.ShouldBeNull();
        var p = Coluna(r.Colunas, "P");
        (p.Diferentes, p.SomaDiferencas).ShouldBe((1, 114.20m)); // 3.000 − 2.885,80
    }

    [Fact]
    public void Faltas_da_Sollo_acusa_o_erro_da_formula()
    {
        var c = Colaborador("Alfa Ficticio Um", "1001");
        var sollo = Sollo("Alfa Ficticio Um", "1001", l: 2, ajusteP: 10m); // P da Sollo 10 acima da fórmula

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(c)]), Planilha(sollo), faltasDaSollo: true);

        var p = Coluna(r.ColunasFaltasDaSollo!, "P");
        (p.Diferentes, p.SomaDiferencas).ShouldBe((1, -10m));
        Coluna(r.ColunasFaltasDaSollo!, "Y").Diferentes.ShouldBe(0);
    }

    [Fact]
    public void Faltas_da_Sollo_deixa_fora_o_cargo_sem_valor()
    {
        var c = Colaborador("Alfa Ficticio Um", "1001", valorPosto: null, remuneracao: null);

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(c)]), Planilha(Sollo("Alfa Ficticio Um", "1001")), faltasDaSollo: true);

        r.SemValorFaltasDaSollo.ShouldBe(1);
        r.ColunasFaltasDaSollo!.ShouldAllBe(x => x.Comparadas == 0);
    }

    [Fact]
    public void ComFaltasDaSollo_usa_L_M_N_e_O_da_Sollo_e_E_F_K_do_sistema()
    {
        var c = Colaborador("Alfa Ficticio Um", "1001");
        var linha = ComparacaoMedicao.ComFaltasDaSollo(Sistema(c), Sollo("Alfa Ficticio Um", "1001", valorPosto: 9999m, l: 1, o: 1), Parametros)!;

        (linha.FaltaDias, linha.CoberturaDias, linha.DiasFaturados).ShouldBe((1m, 1m, 30m));
        linha.Valores!.TotalPosto.ShouldBe(3000m); // E do sistema (3.000), não o da Sollo; a cobertura repõe o dia
        linha.Valores.SalarioBruto.ShouldBe(1450m); // Y = 1.500/30 × 29
    }

    // ------------------------------------------------------------------ E por cargo

    [Fact]
    public void Diferenca_em_E_agrupada_por_cargo()
    {
        var a = Colaborador("Alfa Ficticio Um", "1001");
        var b = Colaborador("Beatriz Inventada Dois", "1002");
        var c = Colaborador("Carlos Exemplo Tres", "1003", cargo: "Copeira");
        var planilha = Planilha(
            Sollo("Alfa Ficticio Um", "1001"),
            Sollo("Beatriz Inventada Dois", "1002", valorPosto: 2900m),
            Sollo("Carlos Exemplo Tres", "1003", cargo: "Copeira (A)"));

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(a), Sistema(b), Sistema(c)]), planilha);

        r.EPorCargo.ShouldBe(
        [
            new DiferencaEPorCargo("Copeira", 1, 0, 0m, 3000m, 3000m, 3000m, 1),
            new DiferencaEPorCargo("Recepcionista", 2, 1, 100m, 3000m, 2900m, 3000m, 0),
        ]);
    }

    // ------------------------------------------------------------------ Só no sistema

    [Fact]
    public void So_no_sistema_sem_matricula_e_matricula_ausente()
    {
        var curta = Colaborador("Diana Modelo Quatro", "12");
        var ausente = Colaborador("Eduardo Simulado Cinco", "5005");

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(curta), Sistema(ausente)]), Planilha());

        r.SoNoSistema.ShouldBe(2);
        r.MotivosSoNoSistema.ShouldBe(
        [
            new ContagemMotivo(ComparacaoMedicao.MotivoSemMatricula, 1),
            new ContagemMotivo(ComparacaoMedicao.MotivoMatriculaNaoEstaNaSollo, 1),
        ]);
    }

    [Fact]
    public void So_no_sistema_sem_ponto_desligado_e_sem_cargo()
    {
        var c = Colaborador("Fernanda Teste Seis", "6006", cargo: null, demissao: N(10));
        var avisos = new[]
        {
            new AvisoMedicao(CalculoMedicaoMes.AvisoSemPonto, c.Id, "Sem ponto."),
            new AvisoMedicao(CalculoMedicaoMes.AvisoSemCargo, c.Id, "Sem cargo."),
        };

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(c)], avisos), Planilha());

        r.MotivosSoNoSistema.ShouldContain(new ContagemMotivo(ComparacaoMedicao.MotivoSemPonto, 1));
        r.MotivosSoNoSistema.ShouldContain(new ContagemMotivo(ComparacaoMedicao.MotivoDesligadoNoMes, 1));
        r.MotivosSoNoSistema.ShouldContain(new ContagemMotivo(ComparacaoMedicao.MotivoSemCargo, 1));
    }

    [Fact]
    public void Nome_parecido_dos_dois_lados_aponta_matricula_diferente()
    {
        var c = Colaborador("Helena Parecida Oito", "8001");
        var sollo = Sollo("Helena Parecida Oyto", "8002");
        SemelhancaNome.Calcular(c.Nome, sollo.Nome).ShouldBeGreaterThanOrEqualTo(SemelhancaNome.Minima);

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(c)]), Planilha(sollo));

        (r.SoNoSistema, r.SoNaSollo).ShouldBe((1, 1));
        r.MotivosSoNoSistema.ShouldContain(new ContagemMotivo(ComparacaoMedicao.MotivoNomeParecidoSoNaSollo, 1));
        r.MotivosSoNaSollo.ShouldContain(new ContagemMotivo(ComparacaoMedicao.MotivoNomeParecidoSoNoSistema, 1));
    }

    [Fact]
    public void Matricula_antiga_do_cadastro_na_planilha_da_Sollo()
    {
        var c = Colaborador("Igor Abreviado Nove", "9001");
        var cadastro = new[] { new CadastroComparacao(c.Id, c.Nome, ["9001", "7001"], c.Admissao, null) };

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(c)]), Planilha(Sollo("Outro Texto Qualquer", "7001")), cadastro);

        r.MotivosSoNoSistema.ShouldContain(new ContagemMotivo(ComparacaoMedicao.MotivoMatriculaAntigaNaSollo, 1));
        r.MotivosSoNaSollo.ShouldContain(new ContagemMotivo(ComparacaoMedicao.MotivoMatriculaAntigaNoCadastro, 1));
    }

    // ------------------------------------------------------------------ Só na Sollo

    [Fact]
    public void So_na_Sollo_fora_do_cadastro_e_sem_matricula()
    {
        var cadastro = Array.Empty<CadastroComparacao>();

        var r = ComparacaoMedicao.Comparar(Medicao([]), Planilha(Sollo("Lucia Desconhecida Doze", "1212"), Sollo("Mario Sem Treze", null)), cadastro);

        r.MotivosSoNaSollo.ShouldBe(
        [
            new ContagemMotivo(ComparacaoMedicao.MotivoSemMatricula, 1),
            new ContagemMotivo(ComparacaoMedicao.MotivoForaDoCadastro, 2),
        ]);
    }

    [Fact]
    public void So_na_Sollo_desligado_antes_do_mes()
    {
        var cadastro = new[] { new CadastroComparacao(Guid.NewGuid(), "Kleber Antigo Onze", ["4444"], new DateOnly(2080, 1, 2), new DateOnly(2082, 9, 30)) };

        var r = ComparacaoMedicao.Comparar(Medicao([]), Planilha(Sollo("Kleber Antigo Onze", "1111", demissao: new DateOnly(2082, 9, 30))), cadastro);

        r.MotivosSoNaSollo.ShouldBe(
        [
            new ContagemMotivo(ComparacaoMedicao.MotivoForaDoVinculo, 1),
            new ContagemMotivo(ComparacaoMedicao.MotivoDemissaoAntesDoMes, 1),
        ]);
    }

    [Fact]
    public void So_na_Sollo_achado_pelo_nome_com_outra_matricula()
    {
        var cadastro = new[] { new CadastroComparacao(Guid.NewGuid(), "Joana Cadastro Dez", ["1010"], new DateOnly(2080, 1, 2), null) };

        var r = ComparacaoMedicao.Comparar(Medicao([]), Planilha(Sollo("Joana Cadastro Dez", "2020")), cadastro);

        r.MotivosSoNaSollo.ShouldBe([new ContagemMotivo(ComparacaoMedicao.MotivoMatriculaDiferente, 1)]);
    }

    [Fact]
    public void Sem_cadastro_nao_ha_motivos_do_cadastro()
    {
        var r = ComparacaoMedicao.Comparar(Medicao([]), Planilha(Sollo("Lucia Desconhecida Doze", "1212")));

        r.MotivosSoNaSollo.ShouldBe([new ContagemMotivo(ComparacaoMedicao.MotivoNenhum, 1)]);
    }

    // ------------------------------------------------------------------ Avisos e saída

    [Fact]
    public void Avisos_do_sistema_contados_por_codigo()
    {
        var a = Colaborador("Alfa Ficticio Um", "1001", cargo: null);
        var b = Colaborador("Beatriz Inventada Dois", "1002", cargo: null);
        var avisos = new[]
        {
            new AvisoMedicao(CalculoMedicaoMes.AvisoSemCargo, a.Id, "Sem cargo."),
            new AvisoMedicao(CalculoMedicaoMes.AvisoSemCargo, b.Id, "Sem cargo."),
            new AvisoMedicao(CalculoMedicaoMes.AvisoSemPonto, b.Id, "Sem ponto."),
        };

        var r = ComparacaoMedicao.Comparar(Medicao([Sistema(a), Sistema(b)], avisos), Planilha());

        r.AvisosSistema.ShouldBe([new ContagemMotivo("SEM_CARGO", 2), new ContagemMotivo("SEM_PONTO", 1)]);
    }

    [Fact]
    public void Saida_tem_as_secoes_novas_e_nenhum_nome_ou_matricula()
    {
        var a = Colaborador("Alfa Ficticio Um", "1001");
        var b = Colaborador("Eduardo Simulado Cinco", "5005", cargo: null);
        var r = ComparacaoMedicao.Comparar(
            Medicao([Sistema(a), Sistema(b)], new AvisoMedicao(CalculoMedicaoMes.AvisoSemCargo, b.Id, "Sem cargo.")),
            Planilha(Sollo("Alfa Ficticio Um", "1001", l: 1), Sollo("Lucia Desconhecida Doze", "1212")),
            [new CadastroComparacao(a.Id, a.Nome, ["1001"], a.Admissao, null)],
            faltasDaSollo: true);

        var saida = string.Join('\n', ComparacaoMedicao.Linhas(Novembro, r));

        saida.ShouldContain("Diferença em E por cargo");
        saida.ShouldContain("  Recepcionista: 1 | 0 |");
        saida.ShouldContain("Só no sistema (1), por motivo");
        saida.ShouldContain("Só na Sollo (1), por motivo");
        saida.ShouldContain("  SEM_CARGO: 1");
        saida.ShouldContain("--faltas-da-sollo:");
        foreach (var proibido in new[] { "Alfa", "Eduardo", "Lucia", "1001", "5005", "1212" })
        {
            saida.ShouldNotContain(proibido);
        }
    }

    // ------------------------------------------------------------------ Argumentos do comando

    [Fact]
    public void Argumentos_sem_a_opcao()
    {
        var argumentos = ComandoCompararMedicao.LerArgumentos(["comparar-medicao", "2082-11", "C:\\x.xlsx"]);

        argumentos.ShouldBe(new ComandoCompararMedicao.Argumentos(Novembro, "C:\\x.xlsx", false));
    }

    [Fact]
    public void Argumentos_com_a_opcao_em_qualquer_posicao()
    {
        ComandoCompararMedicao.LerArgumentos(["comparar-medicao", "--faltas-da-sollo", "2082-11", "C:\\x.xlsx"])!.FaltasDaSollo.ShouldBeTrue();
        ComandoCompararMedicao.LerArgumentos(["comparar-medicao", "2082-11", "C:\\x.xlsx", "--FALTAS-DA-SOLLO"])!.FaltasDaSollo.ShouldBeTrue();
    }

    [Fact]
    public void Argumentos_com_opcao_desconhecida_ou_faltando_sao_recusados()
    {
        ComandoCompararMedicao.LerArgumentos(["comparar-medicao", "2082-11", "C:\\x.xlsx", "--outra"]).ShouldBeNull();
        ComandoCompararMedicao.LerArgumentos(["comparar-medicao", "2082-11", "--faltas-da-sollo"]).ShouldBeNull();
    }
}
