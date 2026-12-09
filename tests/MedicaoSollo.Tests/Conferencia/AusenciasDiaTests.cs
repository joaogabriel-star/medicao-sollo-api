using MedicaoSollo.Api.Comum;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// Etapa 3c, passo 5 (docs/02 seção 3.7, v0.8): dias de ausência gravados pelo processamento
/// (<see cref="MontadorAusencias"/>) e o resultado calculado na leitura (<see cref="ResultadoAusencias"/>).
/// Novembro/2026 fictício, posto 6000 (diária 200), 30 dias.
/// </summary>
public sealed class AusenciasDiaTests
{
    private static readonly Guid Competencia = Guid.NewGuid();
    private static readonly Cargo Cargo = new(Guid.NewGuid(), "Cargo Fictício", null, null);
    private static readonly ValorCargo Tabela = Cargo.DefinirNovaVigencia(6000m, 3000m, 46.38m, new DateOnly(2026, 1, 1));
    private static readonly Colaborador Colaborador = new(Guid.NewGuid(), "106.000.001-XX", "COLABORADOR FICTICIO", new DateOnly(2020, 1, 1));
    private static readonly Guid Substituto = Guid.NewGuid();
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static ParametrosContrato Parametros() => new()
    {
        DivisorHoraDia = 8.8m,
        Percentuais = CalculadoraMedicaoTests.D16,
        ToleranciaValoresReais = 0.05m,
    };

    private static LancamentoPlanilha Lancamento(
        decimal l, decimal o = 0, DateOnly? demissao = null, decimal? horas = null, decimal? minutos = null, decimal? vt = null) => new()
    {
        LinhaPlanilha = 12,
        Admissao = new DateOnly(2020, 1, 1),
        Demissao = demissao,
        FaltaDias = l,
        Cobertura = o,
        FaltaHoras = horas,
        FaltaMinutos = minutos,
        OptanteVt = vt is not null,
        Calculados = new ValoresPlanilhaSollo
        {
            DiasFaturados = demissao is { } d ? d.Day : 30, ValorPosto = 6000m, Remuneracao = 3000m, ValorVaDia = 46.38m,
            DiasVa = 21, ValorVtGo = vt,
        },
    };

    private sealed record Cenario(LinhaConferida Linha, List<AusenciaDia> Dias);

    /// <summary>O mesmo caminho do processador: avaliador → ocorrências → coberturas → linha → dias de ausência.</summary>
    private static Cenario Processar(
        Func<DateOnly, DiaLido?> trocar, LancamentoPlanilha lancamento, IReadOnlyList<Cobertura>? coberturas = null,
        ParametrosContrato? p = null, IReadOnlySet<DateOnly>? dispensas = null)
    {
        var cartao = Cartao(20, trocar);
        var calendario = CalendarioCompetencia.Montar(Novembro, [cartao], []);
        var dias = AvaliadorDias.Avaliar(cartao, calendario, meioPeriodoSemBatidaEhAusencia: true);
        var conferencia = new CartaoConferencia(20, Colaborador.Id, [Colaborador.Nome], true, dias, new Dictionary<DateOnly, Guid>());
        var conciliacao = new ResultadoConciliacao(coberturas ?? [], [], 0);
        var ocorrencias = GeradorOcorrencias.Gerar(Competencia, Colaborador.Id, 20, dias, new Dictionary<DateOnly, Guid>());
        ConciliadorCoberturas.AplicarNasOcorrencias(ocorrencias, conciliacao);
        foreach (var o in ocorrencias.Where(o => dispensas?.Contains(o.DataInicio) == true))
        {
            o.Tratamento = Tratamento.Dispensa; // o que o VinculadorAnexos faz com o e-mail confirmado
        }

        var linha = MontadorLinhaMedicao.Montar(
            Competencia, Novembro, lancamento, Colaborador, Cargo.Id, ValoresCargoNoMes.Fixa(Tabela, Novembro), conferencia,
            conciliacao, p ?? Parametros(), Agora, dispensas);
        return new Cenario(linha, MontadorAusencias.Montar(Competencia, Colaborador.Id, linha.Conta!, dias, ocorrencias, conciliacao.Coberturas));
    }

    private static Cobertura CoberturaEm(int dia, StatusConciliacaoCobertura status = StatusConciliacaoCobertura.Conciliada, bool efetiva = true) => new()
    {
        CompetenciaId = Competencia, TitularId = Colaborador.Id, SubstitutoId = Substituto, Data = Nov(dia), Status = status,
        Efetiva = efetiva, SubstitutoComBatida = efetiva, SubstitutoNomeLido = "SUBSTITUTO FICTICIO",
    };

    // ------------------------------------------------------------------ montador (processamento)

    [Fact]
    public void So_dias_uteis_de_ausencia_no_vinculo_entram_com_tratamento_e_cobertura()
    {
        var cobertura = CoberturaEm(3);
        var r = Processar(d => d.Day switch
        {
            3 or 4 => Dia(d, "ATESTADO MEDICO", 0, cobertura: d.Day == 3 ? TipoCoberturaPonto.Cob : null),
            5 => Dia(d, "FALTA", 0),
            12 => Dia(d, "FALTA", 0), // depois da demissão: fora do vínculo
            _ => null,
        }, Lancamento(l: 2, o: 1, demissao: Nov(10)), [cobertura]);

        r.Dias.Select(d => d.Data).ToArray().ShouldBe(new[] { Nov(3), Nov(4), Nov(5) });
        var coberto = r.Dias[0];
        (coberto.Tratamento, coberto.CoberturaId, coberto.Motivo, coberto.Fracao).ShouldBe((Tratamento.Cobertura, cobertura.Id, TipoOcorrencia.AtestadoMedico, 1m));
        (r.Dias[1].Tratamento, r.Dias[1].CoberturaId).ShouldBe((Tratamento.SemCobertura, null));
        r.Dias[2].Motivo.ShouldBe(TipoOcorrencia.FaltaInjustificada);
        r.Dias.ShouldAllBe(d => d.Origem == OrigemAusenciaDia.Ocorrencia && d.Isencao == null && d.ExigeCobertura && d.OcorrenciaId != null);
    }

    [Fact]
    public void Dia_sem_marcacao_e_motivo_nao_reconhecido_entram_sem_ocorrencia()
    {
        var r = Processar(d => d.Day switch
        {
            4 => Dia(d, batidas: 0), // carga e nenhuma batida
            5 => Dia(d, "ZZZ QQQ WWW", 0),
            _ => null,
        }, Lancamento(l: 2));

        var (semMarcacao, naoReconhecido) = (r.Dias.Single(d => d.Data == Nov(4)), r.Dias.Single(d => d.Data == Nov(5)));
        (semMarcacao.Origem, semMarcacao.Motivo, semMarcacao.OcorrenciaId).ShouldBe((OrigemAusenciaDia.SemMarcacao, null, null));
        naoReconhecido.Origem.ShouldBe(OrigemAusenciaDia.NaoReconhecido);
        ConsultasAusencias.Motivo(semMarcacao).ShouldBe("SemRegistro");
        ConsultasAusencias.Motivo(naoReconhecido).ShouldBe("NaoReconhecido");
        ConsultasAusencias.Motivo(new AusenciaDia { Origem = OrigemAusenciaDia.SemRegistro }).ShouldBe("SemRegistro");
    }

    [Fact]
    public void Meio_periodo_com_batida_e_compensacao_entram_sem_exigir_cobertura()
    {
        var r = Processar(d => d.Day switch
        {
            4 => Dia(d, "COMPARECIMENTO DP", 2),
            5 => Dia(d, "COMPENSACAO", 0),
            _ => null,
        }, Lancamento(l: 0));

        var meio = r.Dias.Single(d => d.Data == Nov(4));
        (meio.Fracao, meio.Isencao, meio.ExigeCobertura).ShouldBe((0.5m, IsencaoAusencia.MeioPeriodo, false));
        var compensacao = r.Dias.Single(d => d.Data == Nov(5));
        (compensacao.Tratamento, compensacao.Isencao, compensacao.ExigeCobertura).ShouldBe((Tratamento.Compensacao, null, false));
    }

    [Fact]
    public void Ferias_da_R17_e_dispensa_antes_da_vigencia_ficam_isentas()
    {
        var p = Parametros();
        p.CargosSemCoberturaFerias = [Cargo.Id];
        p.VigenciaGlosaDispensa = "2027-01";
        var r = Processar(d => d.Day switch
        {
            9 => Dia(d, "FERIAS", 0),
            6 => Dia(d, "ABONO", 0),
            _ => null,
        }, Lancamento(l: 0), p: p, dispensas: new HashSet<DateOnly> { Nov(6) });

        r.Dias.Single(d => d.Data == Nov(9)).Isencao.ShouldBe(IsencaoAusencia.FeriasR17);
        r.Dias.Single(d => d.Data == Nov(9)).ExigeCobertura.ShouldBeFalse();
        var dispensa = r.Dias.Single(d => d.Data == Nov(6));
        (dispensa.Tratamento, dispensa.Isencao, dispensa.ExigeCobertura).ShouldBe((Tratamento.Dispensa, IsencaoAusencia.DispensaAntesVigencia, true));
    }

    // ------------------------------------------------------------------ resultado (leitura): uma linha da tabela por teste

    private static AusenciaDia Ausencia(
        Tratamento tratamento = Tratamento.SemCobertura, IsencaoAusencia? isencao = null,
        OrigemAusenciaDia origem = OrigemAusenciaDia.Ocorrencia, decimal fracao = 1m) => new()
    {
        CompetenciaId = Competencia, ColaboradorId = Colaborador.Id, Data = Nov(4), Tratamento = tratamento, Isencao = isencao,
        Origem = origem, Fracao = fracao,
    };

    private static AvaliacaoAusencia Avaliar(
        AusenciaDia dia, Cobertura? cobertura = null, SituacaoDocumento documento = SituacaoDocumento.NaoExige,
        TipoAnexo? exigido = null, bool emDobro = false, bool coberturaAtiva = false, bool dispensaGeraGlosa = true) =>
        ResultadoAusencias.Avaliar(new EntradaResultadoAusencia(dia, cobertura, documento, exigido, emDobro, coberturaAtiva, dispensaGeraGlosa));

    [Fact]
    public void Linha1_cobertura_conciliada_sem_dobro_e_SemGlosa()
    {
        var r = Avaliar(Ausencia(Tratamento.Cobertura), CoberturaEm(4));

        r.ShouldBe(new AvaliacaoAusencia(ResultadoAusencia.SemGlosa, "Coberto, confirmado no ponto de quem cobriu: sem glosa."));
    }

    [Fact]
    public void Linha2_nao_exige_cobertura_e_SemGlosa()
    {
        Avaliar(Ausencia(isencao: IsencaoAusencia.MeioPeriodo, fracao: 0.5m)).Resultado.ShouldBe(ResultadoAusencia.SemGlosa);
        Avaliar(Ausencia(isencao: IsencaoAusencia.FeriasR17)).Explicacao.ShouldContain("(R17)");
        Avaliar(Ausencia(Tratamento.Compensacao), documento: SituacaoDocumento.Comprovado, exigido: TipoAnexo.AcordoCompensacao)
            .ShouldBe(new AvaliacaoAusencia(ResultadoAusencia.SemGlosa,
                "Compensação autorizada pelo e-mail da chefia (R04): não exige cobertura, sem glosa."));
    }

    [Fact]
    public void Linha3_dispensa_com_email_e_Glosa_e_antes_da_vigencia_SemGlosa()
    {
        Avaliar(Ausencia(Tratamento.Dispensa))
            .ShouldBe(new AvaliacaoAusencia(ResultadoAusencia.Glosa, ResultadoAusencias.DispensaComEmail));
        Avaliar(Ausencia(Tratamento.Dispensa, IsencaoAusencia.DispensaAntesVigencia))
            .ShouldBe(new AvaliacaoAusencia(ResultadoAusencia.SemGlosa, "Dispensa anterior à vigência da glosa (D5): sem glosa."));

        // E-mail confirmado depois do processamento: a leitura já trata o abono como dispensa.
        Avaliar(Ausencia(), documento: SituacaoDocumento.Comprovado, exigido: TipoAnexo.EmailDispensa).Resultado
            .ShouldBe(ResultadoAusencia.Glosa);
        Avaliar(Ausencia(), documento: SituacaoDocumento.Comprovado, exigido: TipoAnexo.EmailDispensa, dispensaGeraGlosa: false).Resultado
            .ShouldBe(ResultadoAusencia.SemGlosa);
    }

    [Theory]
    [InlineData(OrigemAusenciaDia.Ocorrencia, "Ausência sem cobertura (R01): glosa do dia.")]
    [InlineData(OrigemAusenciaDia.NaoReconhecido, "Motivo do ponto não reconhecido, tratado como ausência sem cobertura (R01): glosa do dia.")]
    [InlineData(OrigemAusenciaDia.SemMarcacao, "Dia útil sem marcação e sem ocorrência no ponto, sem cobertura (R01): glosa do dia.")]
    [InlineData(OrigemAusenciaDia.SemRegistro, "Dia útil sem registro no cartão de ponto, sem cobertura (R01): glosa do dia.")]
    public void Linha4_sem_cobertura_e_sem_dispensa_e_Glosa(OrigemAusenciaDia origem, string explicacao)
    {
        // Atestado sem documento também é Glosa (R01): o documento não muda a falta de cobertura.
        Avaliar(Ausencia(origem: origem), documento: SituacaoDocumento.SemDocumento, exigido: TipoAnexo.AtestadoMedico)
            .ShouldBe(new AvaliacaoAusencia(ResultadoAusencia.Glosa, explicacao));
    }

    [Theory]
    [InlineData("SoTitular", "(R05)")]
    [InlineData("SoSubstituto", "só no ponto de quem cobriu")]
    [InlineData("Divergente", "(R06)")]
    [InlineData("EmDobro", "(R21)")]
    [InlineData("Abono", "(R02)")]
    [InlineData("Compensacao", "(R04)")]
    public void Linha5_depende_da_empresa_e_Pendente(string caso, string trecho)
    {
        var r = caso switch
        {
            "SoTitular" => Avaliar(Ausencia(Tratamento.Cobertura), CoberturaEm(4, StatusConciliacaoCobertura.SoTitular)),
            "SoSubstituto" => Avaliar(Ausencia(Tratamento.Cobertura), CoberturaEm(4, StatusConciliacaoCobertura.SoSubstituto)),
            "Divergente" => Avaliar(Ausencia(Tratamento.Cobertura), CoberturaEm(4, StatusConciliacaoCobertura.Divergente, efetiva: false)),
            "EmDobro" => Avaliar(Ausencia(Tratamento.Cobertura), CoberturaEm(4), emDobro: true),
            "Abono" => Avaliar(Ausencia(), documento: SituacaoDocumento.Sugerido, exigido: TipoAnexo.EmailDispensa),
            _ => Avaliar(Ausencia(Tratamento.Compensacao), documento: SituacaoDocumento.SemDocumento, exigido: TipoAnexo.AcordoCompensacao),
        };

        r.Resultado.ShouldBe(ResultadoAusencia.Pendente);
        r.Explicacao.ShouldContain(trecho);
        r.Explicacao.ShouldEndWith("Se a empresa não comprovar, vira glosa.");
    }

    [Fact]
    public void Linha6_conciliada_com_pendencia_de_cobertura_em_aberto_e_Pendente()
    {
        // Coordenação, 09/12: ex. R05 por falta de marcação de quem cobriu, ainda Aberta.
        var r = Avaliar(Ausencia(Tratamento.Cobertura), CoberturaEm(4, efetiva: false), coberturaAtiva: true);

        r.Resultado.ShouldBe(ResultadoAusencia.Pendente);
        r.Explicacao.ShouldBe("Coberto nos dois cartões, mas com pendência de cobertura em aberto: pendente. Se a empresa não comprovar, vira glosa.");
    }

    // ------------------------------------------------------------------ AvaliarDias (pendências e documento do dia)

    [Fact]
    public void AvaliarDias_R21_do_substituto_poe_em_dobro_e_R07_ativa_derruba_o_requisito()
    {
        var cobertura = CoberturaEm(4);
        var dia = Ausencia(Tratamento.Cobertura);
        dia.CoberturaId = cobertura.Id;
        var r21 = new PendenciaDoDia(Guid.NewGuid(), Substituto, RegraId.R21, StatusPendencia.Aberta, [Nov(4)]);
        var r07 = new PendenciaDoDia(Guid.NewGuid(), Substituto, RegraId.R07, StatusPendencia.Respondida, [Nov(4)]);
        var r07OutroDia = new PendenciaDoDia(Guid.NewGuid(), Substituto, RegraId.R07, StatusPendencia.Aberta, [Nov(5)]);
        var coberturas = new Dictionary<Guid, Cobertura> { [cobertura.Id] = cobertura };

        var a = ResultadoAusencias.AvaliarDias([dia], coberturas, [], [], [r21, r07, r07OutroDia], true).Single();

        (a.EmDobro, a.RequisitoOk, a.Avaliacao.Resultado).ShouldBe((true, false, ResultadoAusencia.Pendente));
        a.Avaliacao.Explicacao.ShouldContain("(R21)");
        a.PendenciaIds.ToArray().ShouldBe(new[] { r21.Id, r07.Id });
    }

    [Fact]
    public void AvaliarDias_R07_decidida_mantem_o_requisito_e_documento_vem_da_situacao_do_dia()
    {
        var cobertura = CoberturaEm(4);
        var coberto = Ausencia(Tratamento.Cobertura);
        coberto.CoberturaId = cobertura.Id;
        var abono = new AusenciaDia
        {
            CompetenciaId = Competencia, ColaboradorId = Colaborador.Id, Data = Nov(6), Origem = OrigemAusenciaDia.Ocorrencia,
            Motivo = TipoOcorrencia.Abono, Tratamento = Tratamento.SemCobertura,
        };
        var ocorrencia = new Ocorrencia
        {
            CompetenciaId = Competencia, ColaboradorId = Colaborador.Id, DataInicio = Nov(6), DataFim = Nov(6), Tipo = TipoOcorrencia.Abono,
            DocumentoExigido = TipoAnexo.EmailDispensa, Origem = OrigemOcorrencia.Ponto,
        };
        abono.OcorrenciaId = ocorrencia.Id;
        var documento = new DiaDocumento(Colaborador.Id, Nov(6), TipoOcorrencia.Abono, 1m, TipoAnexo.EmailDispensa,
            SituacaoDocumento.Sugerido, [], []);
        var r07Sanada = new PendenciaDoDia(Guid.NewGuid(), Substituto, RegraId.R07, StatusPendencia.Sanada, [Nov(4)]);

        var r = ResultadoAusencias.AvaliarDias(
            [coberto, abono], new Dictionary<Guid, Cobertura> { [cobertura.Id] = cobertura }, [ocorrencia], [documento], [r07Sanada], true);

        (r[0].RequisitoOk, r[0].Avaliacao.Resultado).ShouldBe((true, ResultadoAusencia.SemGlosa));
        (r[1].Documento, r[1].RequisitoOk, r[1].Avaliacao.Resultado).ShouldBe((SituacaoDocumento.Sugerido, (bool?)null, ResultadoAusencia.Pendente));
        r[1].Avaliacao.Explicacao.ShouldContain("(R02)");
    }

    [Fact]
    public void Explicacoes_nao_trazem_nome()
    {
        var r = Avaliar(Ausencia(Tratamento.Cobertura), CoberturaEm(4));
        r.Explicacao.ShouldNotContain("FICTICIO");
    }

    // ------------------------------------------------------------------ soma × glosa da linha (coordenação, 09/12)

    private static decimal SomaGlosa(Cenario c) => c.Dias
        .Select(d => (Dia: d, Avaliacao: Avaliar(d)))
        .Where(x => x.Avaliacao.Resultado == ResultadoAusencia.Glosa)
        .Sum(x => ResultadoAusencias.ValorDia(c.Linha.Linha.ValorPosto, Novembro.DiasNoMes, x.Dia.Fracao));

    private static DiaLido? DuasFaltas(DateOnly d) => d.Day switch
    {
        4 => Dia(d, "ATESTADO MEDICO", 0),
        5 => Dia(d, "FALTA", 0),
        _ => null,
    };

    [Fact]
    public void Caso_limpo_a_soma_dos_dias_fecha_com_a_glosa_da_linha()
    {
        // Mês inteiro no vínculo, ponto prevalecendo, sem horas, minutos nem VT: 2 dias × 200 = 400.
        var c = Processar(DuasFaltas, Lancamento(l: 2));

        c.Linha.Linha.Glosa.ShouldBe(400m);
        ResultadoAusencias.ValorDia(6000m, 30, 1m).ShouldBe(200m);
        SomaGlosa(c).ShouldBe(400m);
    }

    [Fact]
    public void Com_horas_minutos_e_VT_a_soma_dos_dias_nao_fecha_com_a_glosa_da_linha()
    {
        // P = 28 × 200 − 2 h × 22,7273 − 30 min × 22,7273 ÷ 60 + VT 150 = 5.693,18 → glosa da linha 306,82.
        // Os dias continuam valendo 400: valorGlosa é só o valor do dia (docs/02 3.7, 09/12).
        var c = Processar(DuasFaltas, Lancamento(l: 2, horas: 2, minutos: 30, vt: 150m));

        c.Linha.Linha.Glosa.ShouldBe(306.82m);
        SomaGlosa(c).ShouldBe(400m);
        (SomaGlosa(c) - c.Linha.Linha.Glosa).ShouldBe(93.18m); // VT 150 − horas e minutos 56,82
    }
}
