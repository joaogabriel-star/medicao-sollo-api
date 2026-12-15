using System.Diagnostics;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>
/// docs/04 4-E e Q42 (M3-b): <c>resultado</c> e <c>glosa</c> do dia (regra pura), um caso por teste, e a montagem do mês
/// (<see cref="ConsultaConferencia.Montar"/>), com a medida de tempo de um mês cheio.
/// </summary>
public class ConferenciaDiaPontoTests(ITestOutputHelper saida)
{
    private static readonly PontoDiaConferencia Trabalhado = new(SituacaoDiaPonto.Trabalhado, null);
    private static readonly PontoDiaConferencia SemBatida = new(SituacaoDiaPonto.SemBatida, null);
    private static readonly PontoDiaConferencia Folga = new(SituacaoDiaPonto.Folga, null);

    private static PontoDiaConferencia Ocorrencia(TipoTraducaoPonto tipo) => new(SituacaoDiaPonto.Ocorrencia, tipo);

    private static RegistroDiaConferencia Registro(
        TipoDocumentoAusencia tipo, decimal fracao = 1m, bool cobertura = false, bool dispensa = false, bool pontoPendente = false) =>
        new(Guid.NewGuid(), tipo, fracao, StatusRegistroAusencia.Registrado, cobertura, dispensa, pontoPendente);

    private static AvaliacaoDiaConferencia Avaliar(PontoDiaConferencia? ponto, params RegistroDiaConferencia[] registros) =>
        ConferenciaDiaPonto.Avaliar(ponto, registros);

    private static readonly GlosaDia Atestado = new(true, ConferenciaDiaPonto.MotivoAtestadoMedico);

    // ---- Casos do prompt da M3-b ----

    [Fact]
    public void Atestado_medico_sem_cobertura_glosa()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Atestado), Registro(TipoDocumentoAusencia.AtestadoMedico))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, Atestado));
    }

    [Fact]
    public void Atestado_medico_com_cobertura_nao_glosa()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Atestado), Registro(TipoDocumentoAusencia.AtestadoMedico, cobertura: true))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma));
    }

    [Fact]
    public void Dois_comparecimentos_de_meio_periodo_sem_cobertura_glosam()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Comparecimento),
                Registro(TipoDocumentoAusencia.Comparecimento, 0.5m), Registro(TipoDocumentoAusencia.Declaracao, 0.5m))
            .ShouldBe(new AvaliacaoDiaConferencia(
                ResultadoConferencia.Justificada, new GlosaDia(true, ConferenciaDiaPonto.MotivoDoisComparecimentos)));
    }

    [Fact]
    public void Dois_comparecimentos_com_cobertura_nao_glosam_nem_quando_so_um_esta_coberto()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Comparecimento),
                Registro(TipoDocumentoAusencia.Comparecimento, 0.5m, cobertura: true),
                Registro(TipoDocumentoAusencia.Comparecimento, 0.5m, cobertura: true))
            .Glosa.ShouldBe(GlosaDia.Nenhuma);
        Avaliar(Ocorrencia(TipoTraducaoPonto.Comparecimento),
                Registro(TipoDocumentoAusencia.Comparecimento, 0.5m, cobertura: true),
                Registro(TipoDocumentoAusencia.Comparecimento, 0.5m))
            .Glosa.ShouldBe(GlosaDia.Nenhuma); // sobra um só sem cobertura
    }

    [Fact]
    public void Um_so_comparecimento_nao_glosa()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Comparecimento), Registro(TipoDocumentoAusencia.Comparecimento, 0.5m))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma));
        Avaliar(SemBatida, Registro(TipoDocumentoAusencia.Declaracao))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma)); // dia inteiro também
    }

    [Fact]
    public void Dispensa_de_cobertura_glosa()
    {
        Avaliar(SemBatida, Registro(TipoDocumentoAusencia.AtestadoMedico, dispensa: true))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, Atestado));
        Avaliar(Ocorrencia(TipoTraducaoPonto.Comparecimento),
                Registro(TipoDocumentoAusencia.Comparecimento, 0.5m, dispensa: true),
                Registro(TipoDocumentoAusencia.Comparecimento, 0.5m, dispensa: true))
            .Glosa.ShouldBe(new GlosaDia(true, ConferenciaDiaPonto.MotivoDoisComparecimentos));
    }

    [Fact]
    public void Feriado_nao_glosa_e_com_registro_e_justificado()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Feriado))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.SemOcorrencia, GlosaDia.Nenhuma));
        Avaliar(Ocorrencia(TipoTraducaoPonto.Feriado), Registro(TipoDocumentoAusencia.AtestadoMedico))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma));
    }

    [Fact]
    public void Folga_nao_glosa_e_com_registro_e_justificada()
    {
        Avaliar(Folga).ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.SemOcorrencia, GlosaDia.Nenhuma));
        Avaliar(Folga, Registro(TipoDocumentoAusencia.AtestadoMedico))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma)); // atestado no fim de semana
        Avaliar(Ocorrencia(TipoTraducaoPonto.Folga), Registro(TipoDocumentoAusencia.AtestadoMedico))
            .Glosa.ShouldBe(GlosaDia.Nenhuma);
        Avaliar(Ocorrencia(TipoTraducaoPonto.Compensacao), Registro(TipoDocumentoAusencia.AtestadoMedico))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma));
    }

    [Fact]
    public void Abono_no_ponto_nao_glosa()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Abono), Registro(TipoDocumentoAusencia.AtestadoMedico))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma));
    }

    [Fact]
    public void Falta_sem_registro_glosa_pela_batida_ou_pela_ocorrencia()
    {
        var falta = new AvaliacaoDiaConferencia(
            ResultadoConferencia.FaltaSemRegistro, new GlosaDia(true, ConferenciaDiaPonto.MotivoFaltaSemJustificativa));
        Avaliar(SemBatida).ShouldBe(falta);
        Avaliar(Ocorrencia(TipoTraducaoPonto.Falta)).ShouldBe(falta);
    }

    [Fact]
    public void Falta_com_registro_e_justificada_e_so_glosa_pelo_tipo_do_registro()
    {
        Avaliar(Ocorrencia(TipoTraducaoPonto.Falta), Registro(TipoDocumentoAusencia.Outro))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma));
        Avaliar(SemBatida, Registro(TipoDocumentoAusencia.AtestadoMedico))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, Atestado));
    }

    [Fact]
    public void Registro_sem_ocorrencia_no_ponto()
    {
        Avaliar(Trabalhado, Registro(TipoDocumentoAusencia.Comparecimento, 0.5m))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.RegistroSemOcorrenciaNoPonto, GlosaDia.Nenhuma));

        // A glosa segue o registro (a fiscalização decide a divergência).
        Avaliar(Trabalhado, Registro(TipoDocumentoAusencia.AtestadoMedico))
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.RegistroSemOcorrenciaNoPonto, Atestado));

        // Sem o dia no ponto, futuro, sem jornada, batida incompleta, não reconhecida e "Outro" também.
        foreach (var ponto in new PontoDiaConferencia?[]
                 {
                     null, new(SituacaoDiaPonto.Futuro, null), new(SituacaoDiaPonto.SemJornada, null),
                     new(SituacaoDiaPonto.BatidaIncompleta, null), new(SituacaoDiaPonto.OcorrenciaNaoReconhecida, null),
                     Ocorrencia(TipoTraducaoPonto.Outro),
                 })
        {
            Avaliar(ponto, Registro(TipoDocumentoAusencia.Outro)).Resultado.ShouldBe(ResultadoConferencia.RegistroSemOcorrenciaNoPonto);
        }
    }

    [Fact]
    public void Ocorrencia_sem_registro_nao_glosa()
    {
        foreach (var tipo in new[] { TipoTraducaoPonto.Atestado, TipoTraducaoPonto.Comparecimento, TipoTraducaoPonto.Abono })
        {
            Avaliar(Ocorrencia(tipo)).ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.OcorrenciaSemRegistro, GlosaDia.Nenhuma));
        }
    }

    [Fact]
    public void Ponto_da_cobertura_pendente_nao_glosa()
    {
        var registro = Registro(TipoDocumentoAusencia.AtestadoMedico, cobertura: true, pontoPendente: true);
        Avaliar(Ocorrencia(TipoTraducaoPonto.Atestado), registro)
            .ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.Justificada, GlosaDia.Nenhuma));
    }

    [Fact]
    public void Sem_registro_e_sem_ocorrencia_nao_entra()
    {
        foreach (var ponto in new PontoDiaConferencia[]
                 {
                     Trabalhado, Folga, new(SituacaoDiaPonto.Futuro, null), new(SituacaoDiaPonto.SemJornada, null),
                     new(SituacaoDiaPonto.BatidaIncompleta, null), new(SituacaoDiaPonto.OcorrenciaNaoReconhecida, null),
                     Ocorrencia(TipoTraducaoPonto.Compensacao), Ocorrencia(TipoTraducaoPonto.Outro),
                 })
        {
            Avaliar(ponto).ShouldBe(new AvaliacaoDiaConferencia(ResultadoConferencia.SemOcorrencia, GlosaDia.Nenhuma));
        }
    }

    // ---- Decisão ----

    [Fact]
    public void Decisao_reabre_quando_o_resultado_muda()
    {
        ConferenciaDiaPonto.StatusDecisao(null, null, ResultadoConferencia.Justificada).ShouldBeNull();
        ConferenciaDiaPonto.StatusDecisao(StatusConferencia.Confirmado, ResultadoConferencia.Justificada, ResultadoConferencia.Justificada)
            .ShouldBe(StatusConferencia.Confirmado);
        ConferenciaDiaPonto.StatusDecisao(StatusConferencia.Devolvido, ResultadoConferencia.FaltaSemRegistro, ResultadoConferencia.Justificada)
            .ShouldBe(StatusConferencia.Pendente);
    }

    [Fact]
    public void Decisao_so_aceita_confirmado_ou_devolvido()
    {
        var decisao = new DecisaoConferencia(Guid.NewGuid(), Guid.NewGuid(), new DateOnly(2079, 1, 2));
        Should.Throw<ExcecaoDominio>(() => decisao.Decidir(
            StatusConferencia.Pendente, null, false, ResultadoConferencia.Justificada, Guid.NewGuid(), DateTimeOffset.UnixEpoch));
    }

    // ---- Montagem do mês ----

    private static readonly MesCompetencia Mes = MesCompetencia.De(2079, 1);
    private static readonly Guid Contrato = Guid.NewGuid();

    private static DiaPontoConferencia Ponto(Guid colaborador, int dia, SituacaoDiaPonto situacao, TipoTraducaoPonto? tipo = null) =>
        new(Contrato, colaborador, new DateOnly(2079, 1, dia), situacao, tipo, null);

    private static RegistroConferencia RegistroPeriodo(
        Guid colaborador, DateOnly inicio, DateOnly fim, TipoDocumentoAusencia tipo = TipoDocumentoAusencia.AtestadoMedico,
        bool cobertura = false, bool dispensa = false, bool pontoCobertura = false) =>
        new(Guid.NewGuid(), Contrato, colaborador, inicio, fim, tipo, 1.000000m, StatusRegistroAusencia.Registrado,
            cobertura, dispensa, pontoCobertura);

    [Fact]
    public void Montar_cobre_cada_dia_do_registro_dentro_do_mes_e_deixa_fora_o_sem_ocorrencia()
    {
        var ana = Guid.NewGuid();
        var dias = Enumerable.Range(1, 31).Select(d => Ponto(ana, d, d is 4 or 5 ? SituacaoDiaPonto.SemBatida : SituacaoDiaPonto.Trabalhado)).ToList();
        dias[30] = Ponto(ana, 31, SituacaoDiaPonto.Folga);

        // De 30/12 a 02/01: entram só 01 e 02 (trabalhados = registro sem ocorrência no ponto).
        var registro = RegistroPeriodo(ana, new DateOnly(2078, 12, 30), new DateOnly(2079, 1, 2), cobertura: true);
        var conferencia = ConsultaConferencia.Montar(Mes, dias, [registro], []);

        conferencia.SemPonto.ShouldBeFalse();
        conferencia.Dias.OrderBy(d => d.Data).Select(d => (d.Data.Day, d.Avaliacao.Resultado)).ShouldBe(
        [
            (1, ResultadoConferencia.RegistroSemOcorrenciaNoPonto),
            (2, ResultadoConferencia.RegistroSemOcorrenciaNoPonto),
            (4, ResultadoConferencia.FaltaSemRegistro),
            (5, ResultadoConferencia.FaltaSemRegistro),
        ]);

        // Fração sem os zeros da coluna; cobertura sem ponto = pendente; dispensa só sem cobertura.
        var doDia = conferencia.Dias.First(d => d.Data.Day == 1).Registros.Single();
        doDia.ShouldBe(new RegistroDiaConferencia(registro.Id, TipoDocumentoAusencia.AtestadoMedico, 1m,
            StatusRegistroAusencia.Registrado, Cobertura: true, Dispensa: false, PontoCoberturaPendente: true));
    }

    [Fact]
    public void Montar_registro_sem_o_dia_no_ponto_aparece_com_ponto_null()
    {
        var ana = Guid.NewGuid();
        var bia = Guid.NewGuid();
        var conferencia = ConsultaConferencia.Montar(Mes, [Ponto(ana, 1, SituacaoDiaPonto.Trabalhado)],
            [RegistroPeriodo(bia, new DateOnly(2079, 1, 3), new DateOnly(2079, 1, 3), dispensa: true)], []);

        var dia = conferencia.Dias.Single();
        (dia.ColaboradorId, dia.Ponto, dia.Avaliacao.Resultado).ShouldBe((bia, (DiaPontoConferencia?)null, ResultadoConferencia.RegistroSemOcorrenciaNoPonto));
        dia.Registros.Single().Dispensa.ShouldBeTrue();
        dia.ContratoId.ShouldBe(Contrato);
    }

    [Fact]
    public void Montar_sem_ponto_no_mes_nao_tem_conferencia()
    {
        var conferencia = ConsultaConferencia.Montar(Mes, [],
            [RegistroPeriodo(Guid.NewGuid(), new DateOnly(2079, 1, 3), new DateOnly(2079, 1, 3))], []);
        conferencia.SemPonto.ShouldBeTrue();
        conferencia.Dias.ShouldBeEmpty();
        ConsultaConferencia.Resumir(conferencia).SemPonto.ShouldBeTrue();
    }

    [Fact]
    public void Montar_aplica_a_decisao_e_a_reabre_quando_o_resultado_mudou_e_o_resumo_conta()
    {
        var ana = Guid.NewGuid();
        var dias = new[]
        {
            Ponto(ana, 4, SituacaoDiaPonto.SemBatida), Ponto(ana, 5, SituacaoDiaPonto.SemBatida),
            Ponto(ana, 6, SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Atestado), Ponto(ana, 7, SituacaoDiaPonto.SemBatida),
        };
        var registro = RegistroPeriodo(ana, new DateOnly(2079, 1, 6), new DateOnly(2079, 1, 6));
        DecisaoConferencia Decisao(int dia, StatusConferencia status, ResultadoConferencia resultado)
        {
            var d = new DecisaoConferencia(Contrato, ana, new DateOnly(2079, 1, dia));
            d.Decidir(status, status == StatusConferencia.Devolvido ? "anotação" : null, false, resultado, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
            return d;
        }

        var conferencia = ConsultaConferencia.Montar(Mes, dias, [registro],
        [
            Decisao(4, StatusConferencia.Confirmado, ResultadoConferencia.FaltaSemRegistro),
            Decisao(5, StatusConferencia.Devolvido, ResultadoConferencia.FaltaSemRegistro),
            Decisao(6, StatusConferencia.Confirmado, ResultadoConferencia.OcorrenciaSemRegistro), // o registro chegou depois
        ]);

        conferencia.Dias.OrderBy(d => d.Data).Select(d => d.StatusDecisao).ShouldBe(
            [StatusConferencia.Confirmado, StatusConferencia.Devolvido, StatusConferencia.Pendente, null]);

        var resumo = ConsultaConferencia.Resumir(conferencia);
        resumo.TotalDias.ShouldBe(4);
        // FaltaSemRegistro, Justificada, RegistroSemOcorrenciaNoPonto, OcorrenciaSemRegistro.
        ConsultaConferencia.ResultadosListados.Select(r => resumo.PorResultado[r]).ShouldBe([3, 1, 0, 0]);
        (resumo.Pendentes, resumo.Confirmados, resumo.Devolvidos, resumo.Glosas).ShouldBe((2, 1, 1, 4));
        resumo.GlosasPorMotivo[ConferenciaDiaPonto.MotivoFaltaSemJustificativa].ShouldBe(3);
        resumo.GlosasPorMotivo[ConferenciaDiaPonto.MotivoAtestadoMedico].ShouldBe(1);
        resumo.GlosasPorMotivo[ConferenciaDiaPonto.MotivoDoisComparecimentos].ShouldBe(0);
    }

    [Fact]
    public void Linhas_do_comando_so_tem_contagens()
    {
        var resumo = ConsultaConferencia.Resumir(ConsultaConferencia.Montar(Mes, [Ponto(Guid.NewGuid(), 4, SituacaoDiaPonto.SemBatida)], [], []));
        var linhas = ConsultaConferencia.Linhas(Mes, resumo, TimeSpan.FromMilliseconds(12)).ToList();
        linhas.ShouldContain("Dias na conferência: 1");
        linhas.ShouldContain("  FaltaSemRegistro: 1");
        linhas.ShouldContain($"  {ConferenciaDiaPonto.MotivoFaltaSemJustificativa}: 1");
        linhas.ShouldContain("Pendentes: 1  Confirmados: 0  Devolvidos: 0");

        ConsultaConferencia.Linhas(Mes, ConsultaConferencia.Resumir(new ConferenciaMes(true, [])), TimeSpan.Zero)
            .ShouldContain("Sem ponto importado neste mês: não há conferência.");
    }

    /// <summary>Um mês cheio (267 colaboradores × 30 dias, como novembro) só na parte pura: bem abaixo de 2 s.</summary>
    [Fact]
    public void Montar_um_mes_cheio_e_rapido()
    {
        var mes = MesCompetencia.De(2079, 11);
        var colaboradores = Enumerable.Range(0, 267).Select(_ => Guid.NewGuid()).ToList();
        var dias = colaboradores.SelectMany((c, i) => Enumerable.Range(1, 30).Select(d => new DiaPontoConferencia(
            Contrato, c, new DateOnly(2079, 11, d),
            (i + d) % 7 == 0 ? SituacaoDiaPonto.SemBatida : (i + d) % 5 == 0 ? SituacaoDiaPonto.Folga : SituacaoDiaPonto.Trabalhado,
            null, null))).ToList();
        var registros = colaboradores.Where((_, i) => i % 3 == 0)
            .Select((c, i) => RegistroPeriodo(c, new DateOnly(2079, 11, 1 + i % 25), new DateOnly(2079, 11, 3 + i % 25)))
            .ToList();

        var cronometro = Stopwatch.StartNew();
        var conferencia = ConsultaConferencia.Montar(mes, dias, registros, []);
        var resumo = ConsultaConferencia.Resumir(conferencia);
        cronometro.Stop();

        saida.WriteLine($"Montar + Resumir, {dias.Count} dias e {registros.Count} registros: {cronometro.ElapsedMilliseconds} ms");
        resumo.TotalDias.ShouldBeGreaterThan(0);
        cronometro.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(2));
    }
}
