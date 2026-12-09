using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Tests.Conferencia.Regras;

/// <summary>
/// Etapa 3c, passo 1 (docs/02 v0.8, D32): natureza padrão de cada regra (tabela da seção 3.8), R07 por caso, e as
/// evidências (página do cartão; vazia nas regras da planilha). Novembro/2026 fictício; nomes inventados.
/// </summary>
public sealed class NaturezaEvidenciasTests
{
    private static readonly MesCompetencia Novembro = MesCompetencia.De(2026, 11);
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();
    private static readonly Guid Pdf = Guid.NewGuid();

    private static DateOnly Dia(int d) => new(2026, 11, d);

    private static DiaLido DiaDe(int d, int? carga = 480, int batidas = 4) => new(
        d, Dia(d), "SEG", null, carga, Enumerable.Range(0, batidas).Select(i => new BatidaLida(new TimeOnly(8 + i, 0), false)).ToList(),
        null, null, null, null, null, null, null, null, null, TipoDiaPonto.Normal, null);

    private static CartaoLido Cartao(int pagina, bool assinado = true, int? saldo = 0, params int[] dias) =>
        new(pagina, LayoutCartao.Simples, "NOME FICTICIO", "00123", "RECEPCIONISTA", "000.000.001-XX", new DateOnly(2024, 3, 1),
            null, null, Dia(1), Dia(30), assinado, new RodapeLido(20, saldo, 0, 0, 0), dias.Select(d => DiaDe(d)).ToList());

    /// <summary>Ana tem dois cartões (pág. 10 até o dia 15; pág. 11 depois); Bruno, um (pág. 20).</summary>
    private static readonly CartaoRegras[] Cartoes =
    [
        new(Ana, Cartao(10, dias: [3, 4, 5, 14])),
        new(Ana, Cartao(11, dias: [16, 17])),
        new(Bruno, Cartao(20, dias: [3, 4, 5])),
    ];

    private static readonly IndiceCartoes Indice = new(Cartoes);

    private static ContaPonto Conta(params int[] semCobertura) =>
        new(30, semCobertura.Length, 0, 21 - semCobertura.Length, semCobertura.Select(Dia).ToList(), [], [], []);

    private static LinhaConferida Linha(
        ContaPonto? conta, DivergenciaDias? dias = null, IReadOnlyList<DivergenciaCalculo>? calculo = null, Guid? colaborador = null) =>
        new(new LinhaMedicao { ColaboradorId = colaborador ?? Ana, LinhaPlanilha = 7, ValorPosto = 6000m },
            conta, dias, calculo ?? Array.Empty<DivergenciaCalculo>(), Array.Empty<DivergenciaValorCargo>());

    // ---------- natureza padrão (tabela da seção 3.8) ----------

    [Theory]
    [InlineData(RegraId.R01, NaturezaPendencia.Comprovada)]
    [InlineData(RegraId.R09, NaturezaPendencia.Comprovada)]
    [InlineData(RegraId.R11, NaturezaPendencia.Comprovada)]
    [InlineData(RegraId.R12, NaturezaPendencia.Comprovada)]
    [InlineData(RegraId.R13, NaturezaPendencia.Comprovada)]
    [InlineData(RegraId.R19, NaturezaPendencia.Comprovada)]
    [InlineData(RegraId.R21, NaturezaPendencia.Comprovada)]
    [InlineData(RegraId.R02, NaturezaPendencia.Esclarecimento)]
    [InlineData(RegraId.R04, NaturezaPendencia.Esclarecimento)]
    [InlineData(RegraId.R05, NaturezaPendencia.Esclarecimento)]
    [InlineData(RegraId.R06, NaturezaPendencia.Esclarecimento)]
    [InlineData(RegraId.R08, NaturezaPendencia.Esclarecimento)]
    [InlineData(RegraId.R14, NaturezaPendencia.Esclarecimento)]
    [InlineData(RegraId.R15, NaturezaPendencia.Esclarecimento)]
    [InlineData(RegraId.R07, NaturezaPendencia.Indicio)]
    [InlineData(RegraId.R16, NaturezaPendencia.Indicio)]
    [InlineData(RegraId.R20, NaturezaPendencia.Indicio)]
    [InlineData(RegraId.R30, NaturezaPendencia.Indicio)]
    public void Natureza_padrao_segue_a_tabela_da_secao_3_8(RegraId regra, NaturezaPendencia natureza)
    {
        CatalogoRegras.NaturezaPadrao(regra).ShouldBe(natureza);
        new PendenciaGerada(regra, null, Severidade.Pendencia, Ana, [], "T", "X").Natureza.ShouldBe(natureza);
    }

    [Fact]
    public void R30_e_aviso_por_dia_fora_do_oficio_secao_2()
    {
        CatalogoRegras.ChaveComDatas(RegraId.R30).ShouldBeTrue();
        CatalogoRegras.SecaoOficio(RegraId.R30).ShouldBe(2);
    }

    // ---------- R07 ----------

    private static readonly Cargo Recepcionista = new(Guid.NewGuid(), "Recepcionista", null, new RequisitosCargo { Escolaridade = Escolaridade.Medio });
    private static readonly Cargo Tecnico = new(Guid.NewGuid(), "Técnico Fictício", null, new RequisitosCargo { Escolaridade = Escolaridade.Tecnico });
    private static readonly Cargo Secretario = new(Guid.NewGuid(), "Secretário Fictício", null, new RequisitosCargo { Escolaridade = Escolaridade.Superior });

    private static Cobertura Cob(int dia) => new() { Data = Dia(dia), TitularId = Ana, SubstitutoId = Bruno, Efetiva = true };

    /// <summary>Compara as evidências na ordem (nulo conta como lista vazia).</summary>
    private static void Deve(IReadOnlyList<PaginaEvidencia>? atual, params PaginaEvidencia[] esperado) =>
        (atual ?? Array.Empty<PaginaEvidencia>()).ToArray().ShouldBe(esperado);

    [Fact]
    public void R07_com_escolaridade_cadastrada_acima_de_medio_e_comprovada()
    {
        // A linha da Ana (titular) dá o cargo coberto; Bruno (quem cobriu) não tem linha nem cargo no cadastro.
        var r07 = RegraR07.Gerar([Cob(3)], [LinhaComCargo(Secretario)], [Recepcionista, Tecnico, Secretario],
            new Dictionary<Guid, Escolaridade> { [Bruno] = Escolaridade.Tecnico }, null, Indice).ShouldHaveSingleItem();

        r07.Natureza.ShouldBe(NaturezaPendencia.Comprovada);
    }

    [Fact]
    public void R07_com_escolaridade_presumida_pelo_cargo_e_indicio()
    {
        var r07 = RegraR07.Gerar([Cob(3)], [LinhaComCargo(Secretario)], [Recepcionista, Tecnico, Secretario],
            new Dictionary<Guid, Escolaridade>(), new Dictionary<Guid, Guid> { [Bruno] = Tecnico.Id }, Indice).ShouldHaveSingleItem();

        r07.Texto.ShouldContain("(a exigida pelo cargo dele)");
        r07.Natureza.ShouldBe(NaturezaPendencia.Indicio);
    }

    [Fact]
    public void R07_com_nivel_medio_no_cadastro_e_indicio_porque_pode_ser_nao_informado()
    {
        var r07 = RegraR07.Gerar([Cob(3)], [LinhaComCargo(Secretario)], [Recepcionista, Secretario],
            new Dictionary<Guid, Escolaridade> { [Bruno] = Escolaridade.Medio }, null, Indice).ShouldHaveSingleItem();

        r07.Natureza.ShouldBe(NaturezaPendencia.Indicio);
    }

    [Theory]
    [InlineData(Escolaridade.Medio, false, NaturezaPendencia.Indicio)]
    [InlineData(Escolaridade.Tecnico, false, NaturezaPendencia.Comprovada)]
    [InlineData(Escolaridade.Superior, false, NaturezaPendencia.Comprovada)]
    [InlineData(Escolaridade.Tecnico, true, NaturezaPendencia.Indicio)]
    [InlineData(Escolaridade.Superior, true, NaturezaPendencia.Indicio)]
    public void R07_natureza_pela_escolaridade_usada(Escolaridade usada, bool presumida, NaturezaPendencia natureza)
    {
        RegraR07.Natureza(usada, presumida).ShouldBe(natureza);
    }

    [Fact]
    public void R07_evidencia_e_o_cartao_de_quem_cobriu_nos_dias_da_cobertura()
    {
        var r07 = RegraR07.Gerar([Cob(3), Cob(5)], [LinhaComCargo(Secretario)], [Secretario],
            new Dictionary<Guid, Escolaridade>(), null, Indice).ShouldHaveSingleItem();

        Deve(r07.Paginas, new PaginaEvidencia(20, "Cartão de ponto, dias 03/11 e 05/11"));
    }

    private static LinhaConferida LinhaComCargo(Cargo cargo) =>
        new(new LinhaMedicao { ColaboradorId = Ana, LinhaPlanilha = 7, CargoId = cargo.Id, ValorPosto = 6000m }, null, null, [], []);

    // ---------- índice de cartões ----------

    [Fact]
    public void Indice_escolhe_o_cartao_que_tem_o_dia_e_agrupa_por_pagina()
    {
        Indice.Pagina(Ana, Dia(16)).ShouldBe(11);
        Indice.Pagina(Ana, Dia(28)).ShouldBe(10); // nenhum cartão traz o dia: o primeiro
        Indice.Pagina(Ana).ShouldBe(10);
        Indice.Pagina(Guid.NewGuid(), Dia(3)).ShouldBeNull();

        Deve(Indice.Evidencias(Ana, [Dia(4), Dia(16), Dia(3)]),
            new PaginaEvidencia(10, "Cartão de ponto, dias 03/11 e 04/11"),
            new PaginaEvidencia(11, "Cartão de ponto, dia 16/11"));
        Deve(Indice.Evidencias(Ana, []), new PaginaEvidencia(10, "Cartão de ponto"));
        Deve(Indice.Evidencias(Guid.NewGuid(), [Dia(3)]));
    }

    // ---------- evidências por regra ----------

    private static IReadOnlyList<PendenciaGerada> Gerar(
        IReadOnlyList<LinhaConferida>? linhas = null, IReadOnlyList<AchadoCobertura>? achados = null,
        IReadOnlyList<CartaoSemLinha>? semLinha = null) =>
        GeradorPendencias.Gerar(new EntradaRegras(
            Novembro, linhas ?? Array.Empty<LinhaConferida>(), achados ?? Array.Empty<AchadoCobertura>(),
            new Dictionary<Guid, IReadOnlySet<DateOnly>>(), semLinha ?? Array.Empty<CartaoSemLinha>(), Cartoes: Cartoes));

    [Fact]
    public void R01_aponta_o_cartao_com_o_dia()
    {
        var r01 = Gerar([Linha(Conta(14))]).Single(p => p.Regra == RegraId.R01);

        Deve(r01.Paginas, new PaginaEvidencia(10, "Cartão de ponto, dia 14/11"));
        r01.Natureza.ShouldBe(NaturezaPendencia.Comprovada);
    }

    [Fact]
    public void R05_e_R06_apontam_o_cartao_do_titular_e_o_de_quem_cobriu()
    {
        var geradas = Gerar(achados: [
            new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemBatida, Dia(4), Ana, Bruno, 10),
            new AchadoCobertura(RegraId.R06, MotivoAchadoCobertura.PessoaDiferente, Dia(5), Ana, Bruno, 10),
        ]);

        Deve(geradas.Single(p => p.Regra == RegraId.R05).Paginas,
            new PaginaEvidencia(10, "Cartão de ponto do titular, dia 04/11"),
            new PaginaEvidencia(20, "Cartão de ponto de quem cobriu, dia 04/11"));
        Deve(geradas.Single(p => p.Regra == RegraId.R06).Paginas,
            new PaginaEvidencia(10, "Cartão de ponto do titular, dia 05/11"),
            new PaginaEvidencia(20, "Cartão de ponto de quem cobriu, dia 05/11"));
    }

    [Fact]
    public void R05_sem_cartao_de_quem_cobriu_aponta_so_o_do_titular()
    {
        var r05 = Gerar(achados: [new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemCartao, Dia(4), Ana, null, 10)])
            .ShouldHaveSingleItem();

        Deve(r05.Paginas, new PaginaEvidencia(10, "Cartão de ponto do titular, dia 04/11"));
    }

    [Fact]
    public void R21_aponta_os_dois_cartoes()
    {
        // A pendência é de quem cobriu (Bruno); a página do achado é a dele.
        var r21 = Gerar(achados: [new AchadoCobertura(RegraId.R21, MotivoAchadoCobertura.CoberturaEmDobro, Dia(3), Ana, Bruno, 20)])
            .ShouldHaveSingleItem();

        Deve(r21.Paginas,
            new PaginaEvidencia(20, "Cartão de ponto, dia 03/11"),
            new PaginaEvidencia(10, "Cartão de ponto do colaborador coberto, dia 03/11"));
    }

    [Fact]
    public void R14_sem_linha_aponta_o_cartao_e_sem_cartao_vem_vazia()
    {
        var geradas = Gerar([Linha(null)], semLinha: [new CartaoSemLinha(Bruno, 20)]);

        Deve(geradas.Single(p => p.Variante == "sem-linha").Paginas, new PaginaEvidencia(20, "Cartão de ponto"));
        Deve(geradas.Single(p => p.Variante == "sem-cartao").Paginas);
    }

    [Fact]
    public void R09_e_R19_sao_da_planilha_e_vem_sem_evidencia()
    {
        var dias = new DivergenciaDias(31m, 28m, 1m, 2m, 2m, 0m, [Dia(4), Dia(5)], []);
        var geradas = Gerar([Linha(Conta(4, 5), dias, [new DivergenciaCalculo(CampoPlanilha.SalarioBruto, 2903.23m, 2903.20m)])]);

        var r09 = geradas.Single(p => p.Regra == RegraId.R09);
        var r19 = geradas.Single(p => p.Regra == RegraId.R19);
        Deve(r09.Paginas);
        Deve(r19.Paginas);
        (r09.Natureza, r19.Natureza).ShouldBe((NaturezaPendencia.Comprovada, NaturezaPendencia.Comprovada));
    }

    [Fact]
    public void R15_e_da_planilha_e_vem_sem_evidencia()
    {
        var r15 = RegrasDocumento.R15([new Desligamento(Ana, 7, Dia(20))], new HashSet<Guid>()).ShouldHaveSingleItem();

        Deve(r15.Paginas);
        r15.Natureza.ShouldBe(NaturezaPendencia.Esclarecimento);
    }

    [Fact]
    public void R11_R12_e_R13_apontam_a_pagina_do_cartao()
    {
        var dias = new[]
        {
            DiaDe(3, 480, 2) with { Batidas = [new BatidaLida(new TimeOnly(7, 0), false), new BatidaLida(new TimeOnly(14, 0), false)] },
            DiaDe(4, 480, 4),
        };
        var cartoes = new[]
        {
            new CartaoRegras(Ana, Cartao(10, saldo: 30) with { Dias = dias }),
            new CartaoRegras(Ana, Cartao(11, assinado: false)),
        };

        var geradas = RegrasCartao.Gerar(cartoes, new HashSet<Guid> { Ana }).ToList();

        Deve(geradas.Single(p => p.Regra == RegraId.R11).Paginas, new PaginaEvidencia(10, "Cartão de ponto, saldo do mês"));
        Deve(geradas.Single(p => p.Regra == RegraId.R12).Paginas, new PaginaEvidencia(10, "Cartão de ponto, dia 03/11"));
        Deve(geradas.Single(p => p.Regra == RegraId.R13).Paginas, new PaginaEvidencia(11, "Cartão de ponto sem assinatura"));
    }

    [Fact]
    public void R08_aponta_o_cartao_e_a_pagina_sugerida()
    {
        var sugerida = Guid.NewGuid();
        var atestado = new Ocorrencia
        {
            ColaboradorId = Ana, DataInicio = Dia(14), DataFim = Dia(14), Tipo = TipoOcorrencia.AtestadoMedico,
            DocumentoExigido = TipoAnexo.AtestadoMedico, PaginaAnexaId = sugerida, Tratamento = Tratamento.SemCobertura,
            ContaComoAusencia = true,
        };

        var r08 = RegrasDocumento.Gerar([atestado], new Dictionary<Guid, AnexoResumo> { [sugerida] = new(301, false) },
            new HashSet<Guid> { Ana }, Indice).ShouldHaveSingleItem();

        Deve(r08.Paginas,
            new PaginaEvidencia(10, "Cartão de ponto, dia 14/11"),
            new PaginaEvidencia(301, "Página sugerida, aguardando confirmação na T03"));
        r08.Natureza.ShouldBe(NaturezaPendencia.Esclarecimento);
    }

    [Fact]
    public void R02_e_R04_apontam_o_cartao()
    {
        Ocorrencia Nova(int dia, TipoOcorrencia tipo, TipoAnexo documento) => new()
        {
            ColaboradorId = Ana, DataInicio = Dia(dia), DataFim = Dia(dia), Tipo = tipo, DocumentoExigido = documento,
            Tratamento = Tratamento.SemCobertura, ContaComoAusencia = true,
        };

        var geradas = RegrasDocumento.Gerar(
            [Nova(3, TipoOcorrencia.Abono, TipoAnexo.EmailDispensa), Nova(16, TipoOcorrencia.Compensacao, TipoAnexo.AcordoCompensacao)],
            new Dictionary<Guid, AnexoResumo>(), new HashSet<Guid> { Ana }, Indice).ToList();

        Deve(geradas.Single(p => p.Regra == RegraId.R02).Paginas, new PaginaEvidencia(10, "Cartão de ponto, dia 03/11"));
        Deve(geradas.Single(p => p.Regra == RegraId.R04).Paginas, new PaginaEvidencia(11, "Cartão de ponto, dia 16/11"));
    }

    [Fact]
    public void R16_aponta_o_cartao()
    {
        var lancamento = new LancamentoPlanilha
        {
            LinhaPlanilha = 7, NomeNaPlanilha = "Outro Nome Fictício", MatriculaNaPlanilha = "00123", CargoNaPlanilha = "RECEPCIONISTA",
        };

        var r16 = RegraR16.Gerar([LinhaComCargo(Recepcionista)], [lancamento], [Cartoes[0]], [Recepcionista]).ShouldHaveSingleItem();

        Deve(r16.Paginas, new PaginaEvidencia(10, "Cartão de ponto, cabeçalho"));
        r16.Natureza.ShouldBe(NaturezaPendencia.Indicio);
    }

    // ---------- reconciliação ----------

    [Fact]
    public void Reconciliacao_grava_natureza_e_evidencias_com_o_pdf_e_atualiza_ao_mudar()
    {
        var competencia = Guid.NewGuid();
        var antes = new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
        var agora = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        PendenciaGerada R01(int pagina) => new(RegraId.R01, null, Severidade.Pendencia, Ana, [Dia(14)], "T", "X",
            Paginas: [new PaginaEvidencia(pagina, "Cartão de ponto, dia 14/11"), new PaginaEvidencia(pagina, "Cartão de ponto, dia 14/11")]);

        var nova = ReconciliadorPendencias.Reconciliar(competencia, [], [R01(10)], antes, Pdf).Novas.ShouldHaveSingleItem();

        nova.Natureza.ShouldBe(NaturezaPendencia.Comprovada);
        nova.Evidencias.Count.ShouldBe(1); // a repetida sai
        (nova.Evidencias[0].ArquivoId, nova.Evidencias[0].Pagina, nova.Evidencias[0].Descricao)
            .ShouldBe((Pdf, 10, "Cartão de ponto, dia 14/11"));

        ReconciliadorPendencias.Reconciliar(competencia, [nova], [R01(10)], agora, Pdf);
        nova.AtualizadaEm.ShouldBe(antes); // nada mudou

        ReconciliadorPendencias.Reconciliar(competencia, [nova], [R01(12)], agora, Pdf);
        nova.Evidencias[0].Pagina.ShouldBe(12);
        nova.AtualizadaEm.ShouldBe(agora);
    }

    [Fact]
    public void Reconciliacao_sem_pdf_deixa_as_evidencias_vazias()
    {
        var gerada = new PendenciaGerada(RegraId.R13, null, Severidade.Pendencia, Ana, [], "T", "X",
            Paginas: [new PaginaEvidencia(10, "Cartão de ponto sem assinatura")]);

        ReconciliadorPendencias.Reconciliar(Guid.NewGuid(), [], [gerada], DateTimeOffset.UnixEpoch).Novas.Single().Evidencias.ShouldBeEmpty();
    }

    [Fact]
    public void Descricao_das_evidencias_nao_tem_nome()
    {
        var todas = Gerar([Linha(Conta(14))], [new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemBatida, Dia(4), Ana, Bruno, 10)])
            .SelectMany(p => p.Paginas ?? Array.Empty<PaginaEvidencia>())
            .ToList();

        todas.ShouldNotBeEmpty();
        todas.ShouldAllBe(e => !e.Descricao.Contains("FICTICIO", StringComparison.OrdinalIgnoreCase));
    }
}
