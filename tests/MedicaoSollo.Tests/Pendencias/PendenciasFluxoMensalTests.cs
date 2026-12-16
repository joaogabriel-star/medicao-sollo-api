using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Pendencias;

namespace MedicaoSollo.Tests.Pendencias;

/// <summary>
/// docs/04 4-G: pendências do fluxo novo a partir da conferência e dos registros, uma origem por teste. Novembro de 2083
/// (30 dias); E fictício = 3.000 (100 por dia).
/// </summary>
public sealed class PendenciasFluxoMensalTests
{
    private static readonly MesCompetencia Novembro = MesCompetencia.De(2083, 11);
    private static readonly Guid Colaborador = Guid.NewGuid();
    private static readonly Dictionary<Guid, decimal> ValorPosto = new() { [Colaborador] = 3000m };

    private static readonly PontoDiaConferencia SemBatida = new(SituacaoDiaPonto.SemBatida, null);
    private static readonly PontoDiaConferencia Atestado = new(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Atestado);
    private static readonly PontoDiaConferencia Comparecimento = new(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Comparecimento);

    private static DateOnly N(int dia) => new(2083, 11, dia);

    private static RegistroDiaConferencia Registro(
        TipoDocumentoAusencia tipo = TipoDocumentoAusencia.AtestadoMedico, decimal fracao = 1m, bool cobertura = false, bool dispensa = false) =>
        new(Guid.NewGuid(), tipo, fracao, StatusRegistroAusencia.Confirmado, cobertura, dispensa, false);

    private static DiaConferencia Dia(
        DateOnly data, PontoDiaConferencia? ponto, IReadOnlyList<RegistroDiaConferencia> registros,
        StatusConferencia? status = StatusConferencia.Confirmado, DecisaoConferencia? decisao = null)
    {
        var diaPonto = ponto is null ? null : new DiaPontoConferencia(Guid.Empty, Colaborador, data, ponto.Situacao, ponto.OcorrenciaTipo, null);
        return new DiaConferencia(Guid.Empty, Colaborador, data, diaPonto, registros, ConferenciaDiaPonto.Avaliar(ponto, registros), decisao, status);
    }

    private static DecisaoConferencia Decisao(DateOnly data, StatusConferencia status, string? anotacao, bool paraOficio)
    {
        var decisao = new DecisaoConferencia(Guid.Empty, Colaborador, data);
        decisao.Decidir(status, anotacao, paraOficio, ResultadoConferencia.FaltaSemRegistro, Guid.Empty, DateTimeOffset.UnixEpoch);
        return decisao;
    }

    private static IReadOnlyList<Infrastructure.Conferencia.Regras.PendenciaGerada> Gerar(
        IReadOnlyList<DiaConferencia> dias, IReadOnlyList<RegistroPendenciaMes>? registros = null) =>
        PendenciasFluxoMensal.Gerar(Novembro, new ConferenciaMes(false, dias), registros ?? [], ValorPosto);

    [Fact]
    public void Falta_confirmada_vira_falta_sem_justificativa_na_secao_3_com_a_glosa_do_dia()
    {
        var gerada = Gerar([Dia(N(6), SemBatida, [])]).ShouldHaveSingleItem();

        gerada.Regra.ShouldBe(RegraId.FaltaSemJustificativa);
        gerada.SecaoOficio.ShouldBe(3);
        gerada.Natureza.ShouldBe(NaturezaPendencia.Comprovada);
        gerada.Severidade.ShouldBe(Severidade.Pendencia);
        gerada.Datas.ShouldBe([N(6)]);
        gerada.GlosaSugerida.ShouldBe(100m);
        gerada.Chave.ShouldBe($"FaltaSemJustificativa|{Colaborador}|2083-11-06");
        gerada.Titulo.ShouldBe("Falta sem justificativa");
        gerada.Texto.ShouldBe("Ausência em 06/11/2083 sem justificativa e sem cobertura do posto. A glosa correspondente será aplicada na medição.");
    }

    [Fact]
    public void Falta_ainda_pendente_na_conferencia_nao_gera()
    {
        Gerar([Dia(N(6), SemBatida, [], status: StatusConferencia.Pendente)]).ShouldBeEmpty();
        Gerar([Dia(N(6), SemBatida, [], status: null)]).ShouldBeEmpty();
    }

    [Fact]
    public void Falta_devolvida_nao_gera_glosa()
    {
        Gerar([Dia(N(6), SemBatida, [], status: StatusConferencia.Devolvido)]).ShouldBeEmpty();
    }

    [Fact]
    public void Atestado_sem_cobertura_confirmado_vira_atestado_medico_na_secao_3()
    {
        var gerada = Gerar([Dia(N(7), Atestado, [Registro()])]).ShouldHaveSingleItem();

        gerada.Regra.ShouldBe(RegraId.AtestadoMedico);
        gerada.SecaoOficio.ShouldBe(3);
        gerada.GlosaSugerida.ShouldBe(100m);
        gerada.Texto.ShouldBe(
            "Ausência em 07/11/2083 justificada por atestado médico, sem cobertura do posto. A glosa correspondente será aplicada na medição.");
    }

    [Fact]
    public void Atestado_com_dispensa_tambem_glosa()
    {
        Gerar([Dia(N(7), Atestado, [Registro(dispensa: true)])]).ShouldHaveSingleItem().Regra.ShouldBe(RegraId.AtestadoMedico);
    }

    [Fact]
    public void Atestado_com_cobertura_nao_gera()
    {
        Gerar([Dia(N(7), Atestado, [Registro(cobertura: true)])]).ShouldBeEmpty();
    }

    [Fact]
    public void Dois_comparecimentos_de_meio_periodo_sem_cobertura_viram_uma_pendencia_na_secao_3()
    {
        var registros = new[]
        {
            Registro(TipoDocumentoAusencia.Comparecimento, 0.5m), Registro(TipoDocumentoAusencia.Declaracao, 0.5m),
        };

        var gerada = Gerar([Dia(N(8), Comparecimento, registros)]).ShouldHaveSingleItem();

        gerada.Regra.ShouldBe(RegraId.DoisComparecimentos);
        gerada.SecaoOficio.ShouldBe(3);
        gerada.GlosaSugerida.ShouldBe(100m);
        gerada.Texto.ShouldStartWith("Dois comparecimentos (ou declarações) de meio período em 08/11/2083");
    }

    [Fact]
    public void Ocorrencia_sem_registro_vira_pendencia_na_secao_2_mesmo_sem_decisao()
    {
        var gerada = Gerar([Dia(N(9), Atestado, [], status: null)]).ShouldHaveSingleItem();

        gerada.Regra.ShouldBe(RegraId.OcorrenciaSemRegistro);
        gerada.SecaoOficio.ShouldBe(2);
        gerada.Natureza.ShouldBe(NaturezaPendencia.Esclarecimento);
        gerada.GlosaSugerida.ShouldBeNull();
        gerada.Texto.ShouldBe(
            "O ponto registra ocorrência em 09/11/2083 sem o registro de ausência correspondente e sem o documento comprobatório. " +
            "Solicita-se o envio do documento ou a justificativa.");
    }

    [Fact]
    public void Glosa_sem_valor_do_cargo_sai_sem_glosa_sugerida()
    {
        var gerada = PendenciasFluxoMensal.Gerar(
            Novembro, new ConferenciaMes(false, [Dia(N(6), SemBatida, [])]), [], new Dictionary<Guid, decimal>()).ShouldHaveSingleItem();

        gerada.GlosaSugerida.ShouldBeNull();
    }

    [Fact]
    public void Anotacao_para_o_oficio_vai_na_secao_da_origem_do_dia()
    {
        var data = N(6);
        var geradas = Gerar([Dia(data, SemBatida, [], decisao: Decisao(data, StatusConferencia.Confirmado, " Conferir a escala. ", true))]);

        geradas.Count.ShouldBe(2);
        var anotacao = geradas.Single(g => g.Regra == RegraId.AnotacaoConferencia);
        anotacao.SecaoOficio.ShouldBe(3); // a origem do dia é a falta sem justificativa
        anotacao.Titulo.ShouldBe("Anotação da fiscalização");
        anotacao.Texto.ShouldBe("Em 06/11/2083: Conferir a escala.");
        anotacao.Chave.ShouldBe($"AnotacaoConferencia|{Colaborador}|2083-11-06");
    }

    [Fact]
    public void Anotacao_para_o_oficio_sem_origem_vai_na_secao_2()
    {
        var data = N(10);
        var registro = Registro(cobertura: true);
        var dia = Dia(data, Atestado, [registro], decisao: Decisao(data, StatusConferencia.Devolvido, "Rever o documento.", true),
            status: StatusConferencia.Devolvido);

        Gerar([dia]).ShouldHaveSingleItem().SecaoOficio.ShouldBe(2);
    }

    [Fact]
    public void Anotacao_sem_marcar_para_o_oficio_ou_vazia_nao_gera()
    {
        var data = N(10);
        var coberto = new[] { Registro(cobertura: true) };

        Gerar([Dia(data, Atestado, coberto, decisao: Decisao(data, StatusConferencia.Confirmado, "Só interna.", false))]).ShouldBeEmpty();
        Gerar([Dia(data, Atestado, coberto, decisao: Decisao(data, StatusConferencia.Confirmado, null, true))]).ShouldBeEmpty();
    }

    [Fact]
    public void Anotacao_de_decisao_reaberta_nao_gera()
    {
        var data = N(10);
        var dia = Dia(data, Atestado, [Registro(cobertura: true)],
            decisao: Decisao(data, StatusConferencia.Confirmado, "Anotação antiga.", true), status: StatusConferencia.Pendente);

        Gerar([dia]).ShouldBeEmpty();
    }

    [Fact]
    public void Registro_devolvido_vira_pendencia_com_o_periodo_dentro_do_mes()
    {
        var registro = new RegistroPendenciaMes(Guid.NewGuid(), Colaborador, new DateOnly(2083, 10, 30), N(2), StatusRegistroAusencia.Devolvido, false, false);

        var gerada = Gerar([], [registro]).ShouldHaveSingleItem();

        gerada.Regra.ShouldBe(RegraId.RegistroDevolvido);
        gerada.SecaoOficio.ShouldBe(2);
        gerada.Datas.ShouldBe([N(1), N(2)]);
        gerada.Texto.ShouldBe(
            "O registro de ausência de 01/11/2083 a 02/11/2083 foi devolvido para correção e ainda não foi corrigido. " +
            "Solicita-se a correção, com o documento comprobatório.");
    }

    [Fact]
    public void Cobertura_sem_o_ponto_de_quem_cobriu_vira_pendencia_na_secao_2()
    {
        var registro = new RegistroPendenciaMes(Guid.NewGuid(), Colaborador, N(13), N(13), StatusRegistroAusencia.Confirmado, true, false);

        var gerada = Gerar([], [registro]).ShouldHaveSingleItem();

        gerada.Regra.ShouldBe(RegraId.PontoCoberturaPendente);
        gerada.SecaoOficio.ShouldBe(2);
        gerada.Texto.ShouldBe(
            "A ausência de 13/11/2083 foi coberta, mas a folha de ponto de quem realizou a cobertura não foi apresentada. " +
            "Solicita-se o envio do ponto do substituto.");
    }

    [Fact]
    public void Cobertura_com_o_ponto_e_registro_confirmado_nao_geram()
    {
        var registro = new RegistroPendenciaMes(Guid.NewGuid(), Colaborador, N(13), N(14), StatusRegistroAusencia.Confirmado, true, true);

        Gerar([], [registro]).ShouldBeEmpty();
    }

    [Fact]
    public void Registro_fora_do_mes_nao_gera()
    {
        var registro = new RegistroPendenciaMes(
            Guid.NewGuid(), Colaborador, new DateOnly(2083, 12, 1), new DateOnly(2083, 12, 2), StatusRegistroAusencia.Devolvido, true, false);

        Gerar([], [registro]).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(RegraId.OcorrenciaSemRegistro)]
    [InlineData(RegraId.FaltaSemJustificativa)]
    [InlineData(RegraId.AtestadoMedico)]
    [InlineData(RegraId.DoisComparecimentos)]
    [InlineData(RegraId.RegistroDevolvido)]
    [InlineData(RegraId.PontoCoberturaPendente)]
    public void Texto_padrao_de_cada_origem_tem_as_datas_e_nao_tem_espaco_para_nome(RegraId regra)
    {
        var texto = TextosPendenciaMes.Texto(regra, [N(3), N(5)]);

        texto.ShouldContain("03/11/2083");
        texto.ShouldContain("05/11/2083");
        texto.ShouldNotContain("{");
        texto.ShouldEndWith(".");
        TextosPendenciaMes.Titulo(regra).ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Texto_com_varios_dias_usa_a_lista()
    {
        TextosPendenciaMes.Texto(RegraId.FaltaSemJustificativa, [N(5), N(3), N(4)])
            .ShouldStartWith("Ausência nos dias 03/11/2083, 04/11/2083 e 05/11/2083 sem justificativa");
    }

    [Fact]
    public void Regras_automaticas_do_fluxo_novo_sao_as_sete_e_a_manual_nao_entra()
    {
        RegrasFluxoMensal.Automaticas.Count.ShouldBe(7);
        RegrasFluxoMensal.Automaticas.ShouldAllBe(r => RegrasFluxoMensal.Automatica(r));
        RegrasFluxoMensal.Automatica(RegraId.Manual).ShouldBeFalse();
        RegrasFluxoMensal.Automatica(RegraId.R01).ShouldBeFalse();
    }
}
