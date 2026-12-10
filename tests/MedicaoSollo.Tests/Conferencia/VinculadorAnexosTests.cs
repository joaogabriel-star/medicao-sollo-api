using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Páginas anexas ligadas às ausências (seção 3.6, passo 4) e dispensa pelo e-mail (Q5). Dados fictícios.</summary>
public sealed class VinculadorAnexosTests
{
    private static readonly Guid Titular = Guid.NewGuid();
    private static readonly Guid Outro = Guid.NewGuid();

    private static Ocorrencia Ausencia(int dia, TipoOcorrencia tipo = TipoOcorrencia.AtestadoMedico, Guid? colaborador = null)
    {
        var (_, documento) = OcorrenciasPonto.DoTipo(tipo);
        return new Ocorrencia
        {
            ColaboradorId = colaborador ?? Titular, DataInicio = Nov(dia), DataFim = Nov(dia), Tipo = tipo,
            Tratamento = Tratamento.SemCobertura, Origem = OrigemOcorrencia.Ponto, DocumentoExigido = documento,
            ContaComoAusencia = true,
        };
    }

    private static AnexoCandidato Pagina(
        int pagina, bool confirmada = false, TipoAnexo? tipo = null, Guid? dono = null, int[]? diasEscritos = null) =>
        new(Guid.NewGuid(), pagina, dono ?? Titular, confirmada, tipo, (diasEscritos ?? []).Select(d => new DiaMes(d, 11)).ToHashSet());

    [Fact]
    public void Atestado_de_varios_dias_seguidos_fica_numa_pagina_so()
    {
        // Sexta 06/11 a terça 10/11: o fim de semana no meio não parte o período.
        var ocorrencias = new[] { Ausencia(6), Ausencia(9), Ausencia(10) };
        var pagina = Pagina(300);

        var r = VinculadorAnexos.Ligar(ocorrencias, [pagina]);

        ocorrencias.ShouldAllBe(o => o.PaginaAnexaId == pagina.Id);
        r.AnexosLigados.ToArray().ShouldBe(new[] { pagina.Id });
    }

    [Fact]
    public void A_data_escrita_na_pagina_desempata_e_a_pagina_nao_e_reaproveitada()
    {
        var dia3 = Ausencia(3);
        var dia24 = Ausencia(24);
        var semData = Pagina(300);
        var comData24 = Pagina(301, diasEscritos: [24]);

        VinculadorAnexos.Ligar([dia3, dia24], [semData, comData24]);

        dia24.PaginaAnexaId.ShouldBe(comData24.Id); // a datada vai para o período certo, mesmo sendo o segundo
        dia3.PaginaAnexaId.ShouldBe(semData.Id);
    }

    [Fact]
    public void Uma_pagina_para_dois_periodos_cobre_so_o_primeiro()
    {
        var dia3 = Ausencia(3);
        var dia24 = Ausencia(24);
        var unica = Pagina(300);

        VinculadorAnexos.Ligar([dia24, dia3], [unica]);

        dia3.PaginaAnexaId.ShouldBe(unica.Id);
        dia24.PaginaAnexaId.ShouldBeNull(); // a falta do segundo documento aparece (R08)
    }

    [Fact]
    public void Confirmada_vem_antes_da_sugerida_e_o_tipo_precisa_bater()
    {
        var atestado = Ausencia(3);
        var sugerida = Pagina(300);
        var deOutroTipo = Pagina(301, confirmada: true, tipo: TipoAnexo.AtestadoComparecimento);
        var confirmada = Pagina(302, confirmada: true, tipo: TipoAnexo.AtestadoMedico);

        VinculadorAnexos.Ligar([atestado], [sugerida, deOutroTipo, confirmada]);

        atestado.PaginaAnexaId.ShouldBe(confirmada.Id);
    }

    [Fact]
    public void Pagina_de_outro_colaborador_nao_e_usada()
    {
        var atestado = Ausencia(3);

        var r = VinculadorAnexos.Ligar([atestado], [Pagina(300, dono: Outro, diasEscritos: [3])]);

        atestado.PaginaAnexaId.ShouldBeNull();
        r.AnexosLigados.ShouldBeEmpty();
    }

    [Fact]
    public void Ocorrencia_sem_documento_exigido_nao_pega_pagina()
    {
        var ferias = Ausencia(3, TipoOcorrencia.Ferias);

        VinculadorAnexos.Ligar([ferias], [Pagina(300, diasEscritos: [3])]);

        ferias.PaginaAnexaId.ShouldBeNull();
    }

    [Fact]
    public void Email_de_dispensa_confirmado_com_a_data_vira_dispensa()
    {
        var falta = Ausencia(4, TipoOcorrencia.FaltaInjustificada);
        var abono = Ausencia(5, TipoOcorrencia.Abono);
        var email = Pagina(310, confirmada: true, tipo: TipoAnexo.EmailDispensa, diasEscritos: [4, 5]);

        var r = VinculadorAnexos.Ligar([falta, abono], [email]);

        falta.Tratamento.ShouldBe(Tratamento.Dispensa);
        falta.PaginaAnexaId.ShouldBe(email.Id);
        abono.Tratamento.ShouldBe(Tratamento.Dispensa);
        abono.PaginaAnexaId.ShouldBe(email.Id);
        r.Dispensas.ShouldBe(2);
    }

    [Fact]
    public void Email_sem_a_data_ou_so_sugerido_nao_e_dispensa()
    {
        var semData = Ausencia(4, TipoOcorrencia.FaltaInjustificada);
        var sugerido = Ausencia(10, TipoOcorrencia.FaltaInjustificada);

        VinculadorAnexos.Ligar([semData, sugerido],
        [
            Pagina(310, confirmada: true, tipo: TipoAnexo.EmailDispensa, diasEscritos: [5]),
            Pagina(311, confirmada: false, tipo: null, diasEscritos: [10]),
        ]);

        semData.Tratamento.ShouldBe(Tratamento.SemCobertura);
        sugerido.Tratamento.ShouldBe(Tratamento.SemCobertura);
    }

    [Fact]
    public void Ausencia_com_cobertura_nao_vira_dispensa()
    {
        var coberta = Ausencia(4, TipoOcorrencia.FaltaInjustificada);
        coberta.Tratamento = Tratamento.Cobertura;

        VinculadorAnexos.Ligar([coberta], [Pagina(310, confirmada: true, tipo: TipoAnexo.EmailDispensa, diasEscritos: [4])]);

        coberta.Tratamento.ShouldBe(Tratamento.Cobertura);
    }

    // ---------- v0.8: dias escolhidos pela fiscalização (PUT de página com datas) ----------

    [Fact]
    public void Pagina_com_datas_escolhidas_liga_exatamente_esses_dias_e_sai_do_automatico()
    {
        // 03 a 05/11 formariam um período só; a fiscalização disse que a página comprova só o dia 4.
        var dia3 = Ausencia(3);
        var dia4 = Ausencia(4);
        var dia5 = Ausencia(5);
        var escolhida = new AnexoCandidato(
            Guid.NewGuid(), 300, Titular, true, TipoAnexo.AtestadoComparecimento, // tipo diferente: a escolha vale assim mesmo
            new HashSet<DiaMes> { new(4, 11) }, new HashSet<DateOnly> { Nov(4) });
        var automatica = Pagina(301);

        var r = VinculadorAnexos.Ligar([dia3, dia4, dia5], [escolhida, automatica]);

        dia4.PaginaAnexaId.ShouldBe(escolhida.Id);
        dia3.PaginaAnexaId.ShouldBe(automatica.Id); // o resto do período fica com o vínculo automático
        dia5.PaginaAnexaId.ShouldBe(automatica.Id);
        r.AnexosLigados.Count.ShouldBe(2);
    }

    [Fact]
    public void Datas_escolhidas_nao_pegam_dia_de_outro_colaborador_nem_sem_documento()
    {
        var doOutro = Ausencia(4, colaborador: Outro);
        var ferias = Ausencia(5, TipoOcorrencia.Ferias);
        var escolhida = new AnexoCandidato(
            Guid.NewGuid(), 300, Titular, true, null, new HashSet<DiaMes>(), new HashSet<DateOnly> { Nov(4), Nov(5) });

        var r = VinculadorAnexos.Ligar([doOutro, ferias], [escolhida]);

        doOutro.PaginaAnexaId.ShouldBeNull();
        ferias.PaginaAnexaId.ShouldBeNull();
        r.AnexosLigados.ShouldBeEmpty();
    }

    [Fact]
    public void Candidato_da_pagina_confirmada_com_datas_usa_as_datas_escolhidas()
    {
        var pagina = new MedicaoSollo.Domain.Importacao.PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 300, 300);
        pagina.Confirmar(Titular, TipoAnexo.EmailDispensa, Guid.NewGuid(), DateTimeOffset.UtcNow, [Nov(4)]);
        var falta = Ausencia(4, TipoOcorrencia.FaltaInjustificada);

        var candidato = AnexoCandidato.De(pagina, new Dictionary<int, PaginaNaoCartao>())!;
        VinculadorAnexos.Ligar([falta], [candidato]);

        candidato.TemDatasEscolhidas.ShouldBeTrue();
        candidato.Datas.ShouldContain(new DiaMes(4, 11));
        falta.Tratamento.ShouldBe(Tratamento.Dispensa); // o e-mail escolhido para o dia 4 dispensa a ausência
    }

    // ---------- 3c-B: datas dd/mm/aaaa lidas no texto (datasLidas) ----------

    private static AnexoCandidato ComDatasLidas(int pagina, int[] lidas, int[]? diasEscritos = null) =>
        Pagina(pagina, diasEscritos: diasEscritos) with { DatasLidas = lidas.Select(Nov).ToHashSet() };

    [Fact]
    public void Data_lida_igual_a_um_dia_com_ocorrencia_liga_nesse_dia()
    {
        // Caso do piloto: a declaração diz "23/11/2026", mas também traz um "12/11" solto (o critério antigo, pela ordem
        // dos períodos, a punha no dia 12). Com a data lida, vai para o 23; o 12 fica com a página sem data.
        var dia12 = Ausencia(12, TipoOcorrencia.AtestadoComparecimento);
        var dia23 = Ausencia(23, TipoOcorrencia.AtestadoComparecimento);
        var declaracao = ComDatasLidas(300, lidas: [23], diasEscritos: [12, 23]);
        var semData = Pagina(301);

        VinculadorAnexos.Ligar([dia12, dia23], [declaracao, semData]);

        dia23.PaginaAnexaId.ShouldBe(declaracao.Id);
        dia12.PaginaAnexaId.ShouldBe(semData.Id);
    }

    [Fact]
    public void Data_lida_sem_ocorrencia_mantem_a_regra_atual()
    {
        // A página diz 23/11, mas o colaborador só tem ausência no 12: segue a proximidade (primeira página livre).
        var dia12 = Ausencia(12);
        var pagina = ComDatasLidas(300, lidas: [23], diasEscritos: [23]);

        VinculadorAnexos.Ligar([dia12], [pagina]);

        dia12.PaginaAnexaId.ShouldBe(pagina.Id);
    }

    [Fact]
    public void Pagina_sem_texto_mantem_a_regra_atual()
    {
        // Páginas imagem (sem datas lidas nem escritas): cada período pega a primeira página livre, na ordem.
        var dia3 = Ausencia(3);
        var dia24 = Ausencia(24);
        var primeira = ComDatasLidas(300, lidas: []);
        var segunda = ComDatasLidas(301, lidas: []);

        VinculadorAnexos.Ligar([dia24, dia3], [segunda, primeira]);

        dia3.PaginaAnexaId.ShouldBe(primeira.Id);
        dia24.PaginaAnexaId.ShouldBe(segunda.Id);
    }

    [Fact]
    public void Candidato_da_pagina_leva_as_datas_lidas_e_o_preenchimento_fica_so_com_o_mes()
    {
        var item = new MedicaoSollo.Domain.Importacao.PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 300, 301);
        item.Sugerir(Titular, OrigemSugestao.Nome);
        var lidas = new Dictionary<int, PaginaNaoCartao>
        {
            [300] = new(300, true, [], " ", DatasCompletas: [Nov(23), new DateOnly(2026, 10, 23)]), // outubro fica fora
            [301] = new(301, true, [], " ", DatasCompletas: [Nov(5), Nov(23), new DateOnly(2025, 11, 5)]), // outro ano também
        };

        DatasLidasPaginas.Preencher([item], lidas, 2026, 11);
        var candidato = AnexoCandidato.De(item, lidas)!;

        item.DatasLidas.ToArray().ShouldBe(new[] { Nov(5), Nov(23) });
        candidato.DatasLidasNaPagina.ShouldBe(new[] { Nov(5), Nov(23) }, ignoreOrder: true);
    }

    // ---------- 3c-C, B3: o tipo detectado desempata ----------

    [Fact]
    public void Tipo_detectado_igual_ao_exigido_desempata_entre_paginas_iguais()
    {
        var atestado = Ausencia(3); // exige atestado médico
        var comparecimento = Pagina(300) with { TipoDetectado = TipoAnexo.DeclaracaoComparecimento };
        var medico = Pagina(301) with { TipoDetectado = TipoAnexo.AtestadoMedico };

        VinculadorAnexos.Ligar([atestado], [comparecimento, medico]);

        atestado.PaginaAnexaId.ShouldBe(medico.Id); // sem o tipo detectado, seria a 300 (a primeira)
    }

    [Fact]
    public void Tipo_detectado_nao_passa_na_frente_da_confirmada_nem_da_data_lida()
    {
        var atestado = Ausencia(3);
        var detectada = Pagina(300) with { TipoDetectado = TipoAnexo.AtestadoMedico };
        var confirmada = Pagina(301, confirmada: true);
        VinculadorAnexos.Ligar([atestado], [detectada, confirmada]);
        atestado.PaginaAnexaId.ShouldBe(confirmada.Id);

        var outro = Ausencia(10);
        var detectada2 = Pagina(310) with { TipoDetectado = TipoAnexo.AtestadoMedico };
        var comDataLida = ComDatasLidas(311, [10]);
        VinculadorAnexos.Ligar([outro], [detectada2, comDataLida]);
        outro.PaginaAnexaId.ShouldBe(comDataLida.Id);
    }

    [Fact]
    public void Candidato_da_pagina_leva_o_tipo_detectado()
    {
        var item = new MedicaoSollo.Domain.Importacao.PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 300, 300);
        item.Sugerir(Titular, OrigemSugestao.Nome);
        item.DefinirDeteccao("Atestado médico", TipoAnexo.AtestadoMedico);

        AnexoCandidato.De(item, new Dictionary<int, PaginaNaoCartao>())!.TipoDetectado.ShouldBe(TipoAnexo.AtestadoMedico);
    }

    [Theory]
    [InlineData(2, 5, 1)] // 3 dias de diferença: mesmo período
    [InlineData(2, 6, 2)] // 4 dias: períodos separados
    public void Periodo_continuo_aceita_ate_3_dias_entre_ocorrencias(int a, int b, int periodos) =>
        VinculadorAnexos.Periodos([Ausencia(a), Ausencia(b)]).Count.ShouldBe(periodos);
}
