using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Regras;

namespace MedicaoSollo.Tests.Conferencia.Regras;

/// <summary>R02, R04, R08 e R15: documento exigido por período contínuo; só a página CONFIRMADA comprova. Novembro/2026 fictício.</summary>
public sealed class RegrasDocumentoTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();
    private static readonly Guid Confirmada = Guid.NewGuid();
    private static readonly Guid Sugerida = Guid.NewGuid();

    private static readonly Dictionary<Guid, AnexoResumo> Anexos = new()
    {
        [Confirmada] = new AnexoResumo(280, true),
        [Sugerida] = new AnexoResumo(301, false),
    };

    private static DateOnly Dia(int d) => new(2026, 11, d);

    private static Ocorrencia Nova(int dia, TipoOcorrencia tipo, TipoAnexo? documento, Guid? anexo = null,
        Tratamento tratamento = Tratamento.SemCobertura, Guid? colaborador = null) => new()
    {
        ColaboradorId = colaborador ?? Ana, DataInicio = Dia(dia), DataFim = Dia(dia), Tipo = tipo,
        DocumentoExigido = documento, PaginaAnexaId = anexo, Tratamento = tratamento, ContaComoAusencia = true,
    };

    private static Ocorrencia Atestado(int dia, Guid? anexo = null, Tratamento tratamento = Tratamento.SemCobertura) =>
        Nova(dia, TipoOcorrencia.AtestadoMedico, TipoAnexo.AtestadoMedico, anexo, tratamento);

    private static List<PendenciaGerada> Gerar(params Ocorrencia[] ocorrencias) =>
        RegrasDocumento.Gerar(ocorrencias, Anexos, new HashSet<Guid> { Ana }).ToList();

    [Fact]
    public void R08_um_periodo_continuo_atravessa_o_fim_de_semana()
    {
        // Sexta 6, segunda 9 e terça 10: um período só (folga de até 3 dias).
        var r08 = Gerar(Atestado(6), Atestado(9), Atestado(10)).ShouldHaveSingleItem();

        (r08.Regra, r08.Severidade, r08.SecaoOficio, r08.Titulo).ShouldBe((RegraId.R08, Severidade.Pendencia, 2, "Atestado não localizado"));
        r08.Datas.ToArray().ShouldBe(new[] { Dia(6), Dia(9), Dia(10) });
        r08.Texto.ShouldBe("Ocorrência de 06/11/2026 a 10/11/2026 sem o documento exigido anexado (atestado médico).");
        r08.Chave.ShouldBe($"R08|{Ana}|2026-11-06,2026-11-09,2026-11-10");
    }

    [Fact]
    public void R08_dois_periodos_separados_sao_duas_pendencias()
    {
        Gerar(Atestado(3), Atestado(17)).Select(p => p.Datas.Single()).ToArray().ShouldBe(new[] { Dia(3), Dia(17) });
    }

    [Fact]
    public void Pagina_confirmada_comprova_e_nao_gera_nada_mesmo_com_cobertura()
    {
        Gerar(Atestado(3, Confirmada), Atestado(4, Confirmada, Tratamento.Cobertura)).ShouldBeEmpty();
    }

    [Fact]
    public void Pagina_so_sugerida_nao_comprova_e_o_texto_cita_a_pagina()
    {
        var r08 = Gerar(Atestado(3, Sugerida)).ShouldHaveSingleItem();

        r08.Texto.ShouldBe("Ocorrência em 03/11/2026 sem o documento exigido anexado (atestado médico). " +
                           "Há sugestão de página (pág. 301) aguardando confirmação na T03.");
    }

    // "Outros documentos" (coordenação, 09/12): anexo avulso com colaborador, data e tipo compatível comprova o dia na R08.
    private static List<PendenciaGerada> ComAvulsos(Ocorrencia[] ocorrencias, params AnexoAvulso[] avulsos) =>
        RegrasDocumento.Gerar(ocorrencias, Anexos, new HashSet<Guid> { Ana }, avulsos: avulsos).ToList();

    [Fact]
    public void Anexo_avulso_no_dia_comprova_e_nao_gera_R08()
    {
        ComAvulsos([Atestado(3)], new AnexoAvulso(Guid.NewGuid(), Ana, Dia(3), TipoAnexo.AtestadoMedico)).ShouldBeEmpty();
    }

    [Fact]
    public void Anexo_avulso_sem_tipo_tambem_comprova()
    {
        ComAvulsos([Atestado(3)], new AnexoAvulso(Guid.NewGuid(), Ana, Dia(3))).ShouldBeEmpty();
    }

    [Fact]
    public void Anexo_avulso_de_um_dia_tira_so_esse_dia_do_periodo()
    {
        var r08 = ComAvulsos([Atestado(3), Atestado(4), Atestado(5)], new AnexoAvulso(Guid.NewGuid(), Ana, Dia(4)))
            .ShouldHaveSingleItem();

        r08.Datas.ToArray().ShouldBe(new[] { Dia(3), Dia(5) });
    }

    [Fact]
    public void Anexo_avulso_que_nao_serve_nao_comprova()
    {
        // Tipo diferente, outro dia ou outro colaborador: a R08 continua.
        ComAvulsos([Atestado(3)],
                new AnexoAvulso(Guid.NewGuid(), Ana, Dia(3), TipoAnexo.DeclaracaoComparecimento),
                new AnexoAvulso(Guid.NewGuid(), Ana, Dia(4), TipoAnexo.AtestadoMedico),
                new AnexoAvulso(Guid.NewGuid(), Bruno, Dia(3), TipoAnexo.AtestadoMedico))
            .ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R08);
    }

    [Fact]
    public void Anexo_avulso_nao_resolve_a_R02_do_abono()
    {
        // Abono depende do e-mail confirmado virar dispensa (Q5): o avulso não muda a R02.
        ComAvulsos([Nova(3, TipoOcorrencia.Abono, TipoAnexo.EmailDispensa)],
                new AnexoAvulso(Guid.NewGuid(), Ana, Dia(3), TipoAnexo.EmailDispensa))
            .ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R02);
    }

    [Fact]
    public void Atestado_coberto_sem_anexo_tambem_e_R08()
    {
        Gerar(Atestado(3, tratamento: Tratamento.Cobertura)).ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R08);
    }

    [Theory]
    [InlineData(TipoOcorrencia.DeclaracaoComparecimento, TipoAnexo.DeclaracaoComparecimento, "declaração de comparecimento")]
    [InlineData(TipoOcorrencia.AtestadoObito, TipoAnexo.AtestadoObito, "atestado de óbito")]
    [InlineData(TipoOcorrencia.DoacaoSangue, TipoAnexo.Outro, "declaração ou documento comprobatório")]
    public void R08_cita_o_documento_exigido(TipoOcorrencia tipo, TipoAnexo documento, string nome)
    {
        Gerar(Nova(3, tipo, documento)).ShouldHaveSingleItem().Texto.ShouldContain($"({nome})");
    }

    [Fact]
    public void Ocorrencia_sem_documento_exigido_nao_gera_nada()
    {
        Gerar(Nova(3, TipoOcorrencia.FaltaInjustificada, null), Nova(4, TipoOcorrencia.Ferias, null)).ShouldBeEmpty();
    }

    [Fact]
    public void R04_compensacao_sem_o_email_da_chefia()
    {
        var r04 = Gerar(Nova(5, TipoOcorrencia.Compensacao, TipoAnexo.AcordoCompensacao, tratamento: Tratamento.Compensacao))
            .ShouldHaveSingleItem();

        (r04.Regra, r04.Titulo, r04.SecaoOficio).ShouldBe((RegraId.R04, "Compensação sem comprovação", 2));
        r04.Texto.ShouldBe("Compensação em 05/11/2026 sem o e-mail da chefia autorizando a compensação das horas.");
    }

    private static Ocorrencia Compensacao(int dia, Guid? anexo = null, Guid? colaborador = null) =>
        Nova(dia, TipoOcorrencia.Compensacao, TipoAnexo.AcordoCompensacao, anexo, Tratamento.Compensacao, colaborador);

    [Fact]
    public void R04_uma_por_colaborador_com_a_lista_de_datas()
    {
        // Três períodos separados (dias 3, 12 e 24) viram UMA pendência (08/12), com chave por colaborador.
        var r04 = Gerar(Compensacao(12), Compensacao(3), Compensacao(24)).ShouldHaveSingleItem();

        r04.Datas.ToArray().ShouldBe(new[] { Dia(3), Dia(12), Dia(24) });
        r04.Texto.ShouldBe("Compensação nos dias 03/11/2026, 12/11/2026 e 24/11/2026 sem o e-mail da chefia autorizando a compensação das horas.");
        r04.Chave.ShouldBe($"R04|{Ana}|");
    }

    [Fact]
    public void R04_um_email_confirmado_do_colaborador_comprova_todas_as_compensacoes_do_mes()
    {
        // A autorização está numa página confirmada que não foi ligada a nenhuma das ocorrências.
        var anexos = new Dictionary<Guid, AnexoResumo>
        {
            [Guid.NewGuid()] = new AnexoResumo(150, true, Ana, TipoAnexo.AcordoCompensacao),
            [Guid.NewGuid()] = new AnexoResumo(160, true, Bruno, TipoAnexo.AcordoCompensacao), // de outro colaborador
        };
        var medidos = new HashSet<Guid> { Ana, Bruno };

        var geradas = RegrasDocumento.Gerar([Compensacao(3), Compensacao(12), Compensacao(4, colaborador: Bruno)], anexos, medidos).ToList();

        geradas.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false, TipoAnexo.AcordoCompensacao)] // só sugerida: não comprova
    [InlineData(true, TipoAnexo.AtestadoMedico)]     // confirmada, mas de outro tipo
    public void R04_nao_comprova_sem_autorizacao_confirmada(bool confirmada, TipoAnexo tipo)
    {
        var anexos = new Dictionary<Guid, AnexoResumo> { [Guid.NewGuid()] = new AnexoResumo(150, confirmada, Ana, tipo) };

        var r04 = RegrasDocumento.Gerar([Compensacao(3)], anexos, new HashSet<Guid> { Ana }).ShouldHaveSingleItem();

        r04.Regra.ShouldBe(RegraId.R04);
        r04.Texto.EndsWith("aguardando confirmação na T03.").ShouldBe(!confirmada); // a sugerida é citada
    }

    [Fact]
    public void R02_abono_sem_cobertura_e_sem_dispensa()
    {
        var r02 = Gerar(Nova(11, TipoOcorrencia.AbonoSemCompensacao, TipoAnexo.EmailDispensa)).ShouldHaveSingleItem();

        (r02.Regra, r02.Titulo, r02.SecaoOficio).ShouldBe((RegraId.R02, "Dispensa sem comprovação", 2));
        r02.Texto.ShouldBe("Abono em 11/11/2026 sem cobertura e sem o e-mail da chefia imediata com a data da dispensa.");
    }

    [Theory]
    [InlineData(Tratamento.Dispensa)]  // e-mail confirmado com a data (Q5): comprovado (R03, só glosa)
    [InlineData(Tratamento.Cobertura)] // coberto: não precisa de dispensa
    public void Abono_com_dispensa_ou_cobertura_nao_e_R02(Tratamento tratamento)
    {
        Gerar(Nova(11, TipoOcorrencia.Abono, TipoAnexo.EmailDispensa, tratamento: tratamento)).ShouldBeEmpty();
    }

    [Fact]
    public void Q33_abono_de_horas_num_dia_com_batidas_nao_e_R02()
    {
        // Dia 11 com batidas (não conta como ausência): sem R02. Dia 12, ausência: R02 só com o dia 12.
        var deHoras = Nova(11, TipoOcorrencia.Abono, TipoAnexo.EmailDispensa);
        deHoras.ContaComoAusencia = false;

        var r02 = Gerar(deHoras, Nova(12, TipoOcorrencia.Abono, TipoAnexo.EmailDispensa)).ShouldHaveSingleItem();

        r02.Regra.ShouldBe(RegraId.R02);
        r02.Datas.ToArray().ShouldBe(new[] { Dia(12) });
        Gerar(deHoras).ShouldBeEmpty();
    }

    [Fact]
    public void Q33_atestado_num_dia_com_batidas_continua_exigindo_documento()
    {
        // A Q33 vale só para o abono: o atestado de comparecimento (meio período com batida) segue na R08.
        var comparecimento = Nova(11, TipoOcorrencia.AtestadoComparecimento, TipoAnexo.AtestadoComparecimento);
        comparecimento.ContaComoAusencia = false;

        Gerar(comparecimento).ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R08);
    }

    [Fact]
    public void So_colaboradores_com_linha_na_medicao()
    {
        Gerar(Nova(3, TipoOcorrencia.AtestadoMedico, TipoAnexo.AtestadoMedico, colaborador: Bruno)).ShouldBeEmpty();
    }

    // ---------- R15 ----------

    [Fact]
    public void R15_demissao_no_mes_sem_TRCT_confirmado()
    {
        var desligamentos = new[] { new Desligamento(Ana, 12, Dia(20)), new Desligamento(Bruno, 15, Dia(25)) };

        var r15 = RegrasDocumento.R15(desligamentos, new HashSet<Guid> { Bruno }).ShouldHaveSingleItem();

        (r15.Regra, r15.ColaboradorId, r15.LinhaPlanilha, r15.SecaoOficio, r15.Titulo)
            .ShouldBe((RegraId.R15, (Guid?)Ana, (int?)12, 2, "Documentação demissional"));
        r15.Texto.ShouldBe("Demissão em 20/11/2026 (linha 12 da planilha) sem o TRCT anexado.");
        r15.Chave.ShouldBe($"R15|{Ana}|"); // por colaborador (Q4)
    }
}
