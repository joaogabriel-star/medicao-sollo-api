using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Tests.Conferencia.Regras;

/// <summary>
/// Etapa 3a, passo 5: R01, R05, R06, R09, R14, R19 e R21 viram pendências ou avisos, com texto padrão sem nome,
/// seção do ofício e chave de identidade (docs/02 seção 3.8). Novembro/2026 fictício (30 dias); posto de R$ 6.000.
/// </summary>
public sealed class GeradorPendenciasTests
{
    private static readonly MesCompetencia Novembro = MesCompetencia.De(2026, 11);
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();

    private static DateOnly Dia(int d) => new(2026, 11, d);

    private static ContaPonto Conta(params int[] semCobertura) =>
        new(30, semCobertura.Length, 0, 21 - semCobertura.Length, semCobertura.Select(Dia).ToList(), [], [], []);

    private static LinhaConferida Linha(
        ContaPonto? conta, DivergenciaDias? dias = null,
        IReadOnlyList<DivergenciaCalculo>? calculo = null, IReadOnlyList<DivergenciaValorCargo>? cargo = null, Guid? colaborador = null) =>
        new(new LinhaMedicao { ColaboradorId = colaborador ?? Ana, LinhaPlanilha = 7, ValorPosto = 6000m },
            conta, dias, calculo ?? Array.Empty<DivergenciaCalculo>(), cargo ?? Array.Empty<DivergenciaValorCargo>());

    private static IReadOnlyList<PendenciaGerada> Gerar(
        IReadOnlyList<LinhaConferida>? linhas = null, IReadOnlyList<AchadoCobertura>? achados = null,
        Dictionary<Guid, IReadOnlySet<DateOnly>>? dispensas = null, IReadOnlyList<CartaoSemLinha>? semLinha = null) =>
        GeradorPendencias.Gerar(new EntradaRegras(
            Novembro, linhas ?? Array.Empty<LinhaConferida>(), achados ?? Array.Empty<AchadoCobertura>(),
            dispensas ?? new Dictionary<Guid, IReadOnlySet<DateOnly>>(), semLinha ?? Array.Empty<CartaoSemLinha>()));

    // ---------- R01 ----------

    [Fact]
    public void R01_uma_pendencia_por_dia_com_a_glosa_do_dia_e_sem_as_dispensas()
    {
        var dispensas = new Dictionary<Guid, IReadOnlySet<DateOnly>> { [Ana] = new HashSet<DateOnly> { Dia(5) } };

        var r01 = Gerar([Linha(Conta(4, 5, 6))], dispensas: dispensas).Where(p => p.Regra == RegraId.R01).ToList();

        r01.Select(p => p.Datas.Single()).ToArray().ShouldBe(new[] { Dia(4), Dia(6) }); // o dia 5 é R03 (só glosa)
        r01.ShouldAllBe(p => p.Severidade == Severidade.Pendencia && p.SecaoOficio == 3 && p.LinhaPlanilha == 7);
        r01.ShouldAllBe(p => p.GlosaSugerida == 200m && p.ColaboradorId == Ana); // 6000 ÷ 30
        r01[0].Titulo.ShouldBe("Ausência de cobertura");
        r01[0].Texto.ShouldBe("Ausência de dia inteiro em 04/11/2026 sem cobertura registrada no ponto e sem dispensa ou compensação comprovada.");
        r01[0].Chave.ShouldBe($"R01|{Ana}|2026-11-04");
    }

    [Fact]
    public void Glosa_do_dia_arredonda_a_2_casas()
    {
        var linha = new LinhaConferida(new LinhaMedicao { ColaboradorId = Ana, LinhaPlanilha = 7, ValorPosto = 5897.73m },
            Conta(4), null, [], []);

        RegraR01.Gerar(linha, 30, null).Single().GlosaSugerida.ShouldBe(196.59m); // 196,591
    }

    [Fact]
    public void Sem_cartao_nao_ha_R01_nem_R09_so_a_R14_ponto_ausente()
    {
        var geradas = Gerar([Linha(conta: null)]);

        var r14 = geradas.ShouldHaveSingleItem();
        (r14.Regra, r14.Variante, r14.Severidade, r14.Titulo, r14.LinhaPlanilha).ShouldBe(
            (RegraId.R14, (string?)"sem-cartao", Severidade.Pendencia, "Ponto ausente", (int?)7));
        r14.Texto.ShouldBe("Colaborador medido na linha 7 da planilha sem cartão de ponto no PDF.");
        r14.Datas.ShouldBeEmpty();
    }

    // ---------- R09 ----------

    [Fact]
    public void R09_faturado_a_mais_e_pendencia_com_a_proposta_e_as_datas_sem_cobertura()
    {
        // Sollo: K 30, L 1, O 2 → 31. Ponto: 28. Proposta: tira as 2 coberturas e sobe a falta para 2.
        var dias = new DivergenciaDias(31m, 28m, 1m, 2m, 2m, 0m, [Dia(4), Dia(5)], []);

        var r09 = Gerar([Linha(Conta(4, 5), dias)]).Single(p => p.Regra == RegraId.R09);

        (r09.Variante, r09.Severidade, r09.SecaoOficio, r09.Titulo).ShouldBe(("a-mais", Severidade.Pendencia, 2, "Divergência planilha × ponto"));
        r09.Datas.ToArray().ShouldBe(new[] { Dia(4), Dia(5) });
        r09.Texto.ShouldBe("A linha 7 da planilha fatura 31 dias e o ponto comprova 28 dias. " +
                           "Proposta de correção: cobertura de 2 dias para 0 dias e falta de 1 dia para 2 dias.");
        r09.Dados!.DiasPagosMedicao.ShouldBe(31m);
        r09.Dados.DiasPagosPonto.ShouldBe(28m);
        (r09.Dados.Proposta!.CoberturaDias, r09.Dados.Proposta.FaltaDias).ShouldBe(((decimal?)0m, (decimal?)2m));
        r09.Chave.ShouldBe($"R09:a-mais|{Ana}|"); // por colaborador (Q4): as datas ficam fora da chave
    }

    [Fact]
    public void R09_proposta_so_com_o_campo_que_muda()
    {
        var dias = new DivergenciaDias(30m, 28m, 0m, 2m, 0m, 0m, [], []);

        var r09 = Gerar([Linha(Conta(), dias)]).Single(p => p.Regra == RegraId.R09);

        (r09.Dados!.Proposta!.CoberturaDias, r09.Dados.Proposta.FaltaDias).ShouldBe(((decimal?)0m, (decimal?)null));
        r09.Texto.ShouldEndWith("Proposta de correção: cobertura de 2 dias para 0 dias.");
    }

    [Fact]
    public void R09_faturado_abaixo_do_ponto_e_aviso_sem_proposta()
    {
        var dias = new DivergenciaDias(27.5m, 30m, 2.5m, 0m, null, null, [], []);

        var r09 = Gerar([Linha(Conta(), dias)]).Single(p => p.Regra == RegraId.R09);

        (r09.Variante, r09.Severidade, r09.Titulo).ShouldBe(("abaixo", Severidade.Aviso, "Faturado abaixo do ponto"));
        r09.Texto.ShouldBe("A linha 7 da planilha fatura 27,5 dias e o ponto comprova 30 dias. " +
                           "O sistema não aumenta o faturado: valem os dias lançados pela Sollo.");
        r09.Dados!.Proposta.ShouldBeNull();
        r09.Chave.ShouldBe($"R09:abaixo|{Ana}|");
    }

    // ---------- R19 ----------

    [Fact]
    public void R19_calculo_e_tabela_sao_dois_avisos_com_os_valores_lado_a_lado()
    {
        var linha = Linha(Conta(),
            calculo: [new DivergenciaCalculo(CampoPlanilha.SalarioBruto, 2903.23m, 2903.20m)],
            cargo: [new DivergenciaValorCargo(CampoPlanilha.ValorPosto, 6000m, 6500m)]);

        var r19 = Gerar([linha]).Where(p => p.Regra == RegraId.R19).ToList();

        r19.Select(p => p.Variante).ToArray().ShouldBe(new[] { "calculo", "tabela" });
        r19.ShouldAllBe(p => p.Severidade == Severidade.Aviso && p.LinhaPlanilha == 7 && p.Datas.Count == 0);
        r19[0].Titulo.ShouldBe("Cálculo da planilha divergente");
        r19[0].Texto.ShouldBe("Linha 7 da planilha, cálculo diferente do recalculado com os números da própria linha: " +
                              "salário bruto: planilha R$ 2.903,20, recalculado R$ 2.903,23.");
        r19[1].Titulo.ShouldBe("Valor fora da tabela do cargo");
        r19[1].Texto.ShouldBe("Linha 7 da planilha, valor fora da tabela do cargo: valor do posto: planilha R$ 6.500,00, tabela R$ 6.000,00.");
        var d = r19[1].Dados!.Divergencias.ShouldHaveSingleItem();
        (d.Campo, d.ValorSollo, d.ValorSistema).ShouldBe(("ValorPosto", (decimal?)6500m, 6000m));
    }

    [Fact]
    public void Linha_sem_achado_nao_gera_nada()
    {
        Gerar([Linha(Conta())]).ShouldBeEmpty();
    }

    // ---------- R05, R06, R21 ----------

    [Fact]
    public void Achados_de_cobertura_ficam_com_o_titular_e_a_R21_com_quem_cobriu()
    {
        var achados = new[]
        {
            new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemCartao, Dia(3), Ana, null, 1),
            new AchadoCobertura(RegraId.R06, MotivoAchadoCobertura.PessoaDiferente, Dia(3), Ana, Bruno, 1),
            new AchadoCobertura(RegraId.R21, MotivoAchadoCobertura.CoberturaEmDobro, Dia(3), Ana, Bruno, 2),
        };

        var geradas = Gerar(achados: achados);

        geradas.Select(p => (p.Regra, p.ColaboradorId, p.SecaoOficio)).ToArray().ShouldBe(new[]
        {
            (RegraId.R05, (Guid?)Ana, 2), (RegraId.R06, (Guid?)Ana, 2), (RegraId.R21, (Guid?)Bruno, 2),
        });
        geradas.ShouldAllBe(p => p.Severidade == Severidade.Pendencia && p.Datas.Single() == Dia(3));
        geradas[0].Texto.ShouldBe("Cobertura registrada no ponto do titular em 03/11/2026, sem o cartão de ponto de quem cobriu.");
        geradas[1].Texto.ShouldBe("Em 03/11/2026, o \"Cob.:\" do titular e o \"Sub.:\" de quem cobriu apontam pessoas diferentes.");
        geradas[2].Titulo.ShouldBe("Cobertura em dobro");
        geradas[0].Chave.ShouldBe($"R05|{Ana}|2026-11-03");
    }

    [Theory]
    [InlineData(MotivoAchadoCobertura.SubstitutoSemBatida, "sem marcação de ponto de quem cobriu no dia.")]
    [InlineData(MotivoAchadoCobertura.SemSubNoSubstituto, "sem o registro \"Sub.:\" correspondente no cartão de quem cobriu.")]
    public void Texto_da_R05_por_motivo(MotivoAchadoCobertura motivo, string fim)
    {
        var r05 = Gerar(achados: [new AchadoCobertura(RegraId.R05, motivo, Dia(3), Ana, Bruno, 1)]).ShouldHaveSingleItem();

        r05.Texto.ShouldEndWith(fim);
    }

    [Fact]
    public void Mesma_chave_duas_vezes_fica_uma_so()
    {
        var achados = new[]
        {
            new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemCartao, Dia(3), Ana, null, 1),
            new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SemSubNoSubstituto, Dia(3), Ana, Bruno, 1),
        };

        Gerar(achados: achados).ShouldHaveSingleItem().Texto.ShouldContain("sem o cartão de ponto");
    }

    // ---------- R14 sem linha ----------

    [Fact]
    public void Cartao_sem_linha_na_planilha_e_R14_uma_por_colaborador_com_a_primeira_pagina()
    {
        var r14 = Gerar(semLinha: [new CartaoSemLinha(Bruno, 12), new CartaoSemLinha(Bruno, 10)]).ShouldHaveSingleItem();

        (r14.Regra, r14.Variante, r14.ColaboradorId, r14.Titulo).ShouldBe((RegraId.R14, (string?)"sem-linha", (Guid?)Bruno, "Colaborador não medido"));
        r14.Texto.ShouldBe("Cartão de ponto da pág. 10 sem linha correspondente na planilha.");
        r14.Chave.ShouldBe($"R14:sem-linha|{Bruno}|");
    }

    // ---------- chave e catálogo ----------

    [Fact]
    public void Chave_ordena_e_tira_datas_repetidas()
    {
        ChavePendencia.Montar(RegraId.R08, null, Ana, [Dia(5), Dia(3), Dia(5)]).ShouldBe($"R08|{Ana}|2026-11-03,2026-11-05");
        ChavePendencia.Montar(RegraId.R16, "x", null, []).ShouldBe("R16:x|-|");
    }

    [Theory]
    [InlineData(RegraId.R07, 1)]
    [InlineData(RegraId.R02, 2)]
    [InlineData(RegraId.R04, 2)]
    [InlineData(RegraId.R05, 2)]
    [InlineData(RegraId.R06, 2)]
    [InlineData(RegraId.R08, 2)]
    [InlineData(RegraId.R09, 2)]
    [InlineData(RegraId.R13, 2)]
    [InlineData(RegraId.R15, 2)]
    [InlineData(RegraId.R21, 2)]
    [InlineData(RegraId.R01, 3)]
    [InlineData(RegraId.R10, 3)]
    [InlineData(RegraId.R11, 4)]
    [InlineData(RegraId.R12, 4)]
    [InlineData(RegraId.R14, 2)] // coordenação, 08/12
    [InlineData(RegraId.R16, 2)] // avisos: só entram promovidos a manual, na seção 2
    [InlineData(RegraId.R19, 2)]
    [InlineData(RegraId.R20, 2)]
    public void Secao_do_oficio_pelo_mapa_da_secao_3_8(RegraId regra, int secao)
    {
        CatalogoRegras.SecaoOficio(regra).ShouldBe(secao);
    }

    [Theory]
    [InlineData(RegraId.R01, true)]
    [InlineData(RegraId.R05, true)]
    [InlineData(RegraId.R06, true)]
    [InlineData(RegraId.R12, true)]
    [InlineData(RegraId.R21, true)]
    [InlineData(RegraId.R02, true)]
    [InlineData(RegraId.R04, false)] // por colaborador desde 08/12
    [InlineData(RegraId.R08, true)]
    [InlineData(RegraId.R10, true)]
    [InlineData(RegraId.R07, false)]
    [InlineData(RegraId.R09, false)]
    [InlineData(RegraId.R11, false)]
    [InlineData(RegraId.R13, false)]
    [InlineData(RegraId.R14, false)]
    [InlineData(RegraId.R15, false)]
    [InlineData(RegraId.R16, false)]
    [InlineData(RegraId.R19, false)]
    public void Granularidade_da_chave_pela_Q4(RegraId regra, bool comDatas)
    {
        CatalogoRegras.ChaveComDatas(regra).ShouldBe(comDatas);
    }
}
