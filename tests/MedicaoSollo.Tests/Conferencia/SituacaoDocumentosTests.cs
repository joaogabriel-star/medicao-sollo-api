using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// Etapa 3c, passo 4 (docs/02 3.5-A, v0.8): situação de cada dia que exige documento, calculada na LEITURA a partir do
/// vínculo do processamento e do estado atual das páginas; <c>PaginaAnexaDto.datas</c>; resumo sem nome. Dados fictícios.
/// </summary>
public sealed class SituacaoDocumentosTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();
    private static readonly Guid Competencia = Guid.NewGuid();
    private static readonly Guid Pdf = Guid.NewGuid();
    private static readonly Guid Fiscal = Guid.NewGuid();
    private static readonly DateTimeOffset Agora = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    private static Ocorrencia Ausencia(
        int dia, TipoOcorrencia tipo = TipoOcorrencia.AtestadoMedico, Guid? colaborador = null, PaginaAnexa? ligada = null,
        Tratamento tratamento = Tratamento.SemCobertura)
    {
        var (_, documento) = OcorrenciasPonto.DoTipo(tipo);
        return new Ocorrencia
        {
            CompetenciaId = Competencia, ColaboradorId = colaborador ?? Ana, DataInicio = Nov(dia), DataFim = Nov(dia), Tipo = tipo,
            Tratamento = tratamento, Origem = OrigemOcorrencia.Ponto, DocumentoExigido = documento, ContaComoAusencia = true,
            PaginaAnexaId = ligada?.Id,
        };
    }

    private static PaginaAnexa Sugerida(int pagina, Guid? dono = null)
    {
        var p = new PaginaAnexa(Competencia, Pdf, pagina, pagina);
        p.Sugerir(dono ?? Ana, OrigemSugestao.Nome);
        return p;
    }

    private static PaginaAnexa Confirmada(int pagina, Guid? dono = null, TipoAnexo? tipo = null, int[]? dias = null)
    {
        var p = new PaginaAnexa(Competencia, Pdf, pagina, pagina);
        p.Confirmar(dono ?? Ana, tipo, Fiscal, Agora, (dias ?? Array.Empty<int>()).Select(Nov));
        return p;
    }

    private static SituacaoDocumento[] Situacoes(IReadOnlyList<DiaDocumento> dias) => dias.Select(d => d.Situacao).ToArray();

    [Fact]
    public void Pagina_ligada_so_sugerida_e_Sugerido_e_confirmada_e_Comprovado()
    {
        var pagina = Sugerida(300);
        var ocorrencias = new[] { Ausencia(4, ligada: pagina), Ausencia(5, ligada: pagina), Ausencia(6) };

        var antes = SituacaoDocumentos.Calcular(ocorrencias, [pagina]);
        Situacoes(antes).ShouldBe(new[] { SituacaoDocumento.Sugerido, SituacaoDocumento.Sugerido, SituacaoDocumento.SemDocumento });
        antes[0].PaginaAnexaIds.ToArray().ShouldBe(new[] { pagina.Id });
        antes[2].PaginaAnexaIds.ShouldBeEmpty();

        // A fiscalização confirma a página na T03: a leitura já mostra Comprovado, sem reprocessar.
        pagina.Confirmar(Ana, TipoAnexo.AtestadoMedico, Fiscal, Agora);
        Situacoes(SituacaoDocumentos.Calcular(ocorrencias, [pagina]))
            .ShouldBe(new[] { SituacaoDocumento.Comprovado, SituacaoDocumento.Comprovado, SituacaoDocumento.SemDocumento });
    }

    [Fact]
    public void Pagina_descartada_ou_trocada_de_dono_deixa_de_comprovar()
    {
        var descartada = Sugerida(300);
        var trocada = Sugerida(301);
        var ocorrencias = new[] { Ausencia(4, ligada: descartada), Ausencia(10, ligada: trocada) };
        descartada.Descartar(Fiscal, Agora);
        trocada.Confirmar(Bruno, null, Fiscal, Agora);

        var dias = SituacaoDocumentos.Calcular(ocorrencias, [descartada, trocada]);

        Situacoes(dias).ShouldBe(new[] { SituacaoDocumento.SemDocumento, SituacaoDocumento.SemDocumento });
        dias.ShouldAllBe(d => d.PaginaAnexaIds.Count == 0);
    }

    [Fact]
    public void Datas_escolhidas_comprovam_exatamente_esses_dias()
    {
        // A página ligada aos dias 4 e 5 no processamento foi confirmada só para o dia 4; outra página, para o dia 6.
        var ligada = Sugerida(300);
        var ocorrencias = new[] { Ausencia(4, ligada: ligada), Ausencia(5, ligada: ligada), Ausencia(6) };
        ligada.Confirmar(Ana, TipoAnexo.AtestadoMedico, Fiscal, Agora, [Nov(4)]);
        var outra = Confirmada(301, dias: [6]);

        var dias = SituacaoDocumentos.Calcular(ocorrencias, [ligada, outra]);

        Situacoes(dias).ShouldBe(new[] { SituacaoDocumento.Comprovado, SituacaoDocumento.SemDocumento, SituacaoDocumento.Comprovado });
        dias[2].PaginaAnexaIds.ToArray().ShouldBe(new[] { outra.Id });

        var datas = SituacaoDocumentos.DatasComprovadas(ocorrencias, [ligada, outra]);
        datas[ligada.Id].ToArray().ShouldBe(new[] { Nov(4) });
        datas[outra.Id].ToArray().ShouldBe(new[] { Nov(6) });
    }

    [Fact]
    public void Datas_da_pagina_confirmada_sem_escolha_sao_as_do_vinculo_automatico_e_sugerida_fica_vazia()
    {
        var confirmada = Confirmada(300);
        var sugerida = Sugerida(301);
        var ocorrencias = new[] { Ausencia(5, ligada: confirmada), Ausencia(4, ligada: confirmada), Ausencia(10, ligada: sugerida) };

        var datas = SituacaoDocumentos.DatasComprovadas(ocorrencias, [confirmada, sugerida]);

        datas[confirmada.Id].ToArray().ShouldBe(new[] { Nov(4), Nov(5) });
        datas.ContainsKey(sugerida.Id).ShouldBeFalse(); // o DTO devolve lista vazia
    }

    [Fact]
    public void Compensacao_e_comprovada_por_qualquer_acordo_confirmado_do_colaborador()
    {
        var ocorrencias = new[] { Ausencia(4, TipoOcorrencia.Compensacao), Ausencia(18, TipoOcorrencia.Compensacao) };
        var acordo = Confirmada(300, tipo: TipoAnexo.AcordoCompensacao);

        var dias = SituacaoDocumentos.Calcular(ocorrencias, [acordo]);

        Situacoes(dias).ShouldBe(new[] { SituacaoDocumento.Comprovado, SituacaoDocumento.Comprovado });
    }

    [Fact]
    public void Anexo_avulso_com_a_data_comprova_o_dia()
    {
        var anexoId = Guid.NewGuid();
        var dias = SituacaoDocumentos.Calcular([Ausencia(4), Ausencia(5)], [], [new AnexoAvulso(anexoId, Ana, Nov(5))]);

        Situacoes(dias).ShouldBe(new[] { SituacaoDocumento.SemDocumento, SituacaoDocumento.Comprovado });
        dias[1].AnexoIds.ToArray().ShouldBe(new[] { anexoId });
    }

    [Fact]
    public void Abono_coberto_nao_exige_documento_e_falta_sem_documento_exigido_fica_fora()
    {
        var abonoCoberto = Ausencia(4, TipoOcorrencia.Abono, tratamento: Tratamento.Cobertura);
        var abonoSemCobertura = Ausencia(5, TipoOcorrencia.Abono);
        var falta = Ausencia(6, TipoOcorrencia.FaltaInjustificada);

        var dias = SituacaoDocumentos.Calcular([abonoCoberto, abonoSemCobertura, falta], []);

        dias.Select(d => d.Data).ToArray().ShouldBe(new[] { Nov(5) });
        dias.ShouldAllBe(d => d.Situacao != SituacaoDocumento.NaoExige);
    }

    [Fact]
    public void Q33_abono_de_horas_num_dia_com_batidas_nao_exige_o_email()
    {
        // O mesmo filtro da R02: o dia com batidas não entra nos quadradinhos; o atestado com batidas continua.
        var abonoDeHoras = Ausencia(4, TipoOcorrencia.Abono);
        abonoDeHoras.ContaComoAusencia = false;
        var comparecimento = Ausencia(5, TipoOcorrencia.AtestadoComparecimento);
        comparecimento.ContaComoAusencia = false;

        SituacaoDocumentos.Calcular([abonoDeHoras, comparecimento, Ausencia(6, TipoOcorrencia.Abono)], [])
            .Select(d => d.Data).ToArray().ShouldBe(new[] { Nov(5), Nov(6) });
    }

    [Fact]
    public void Dois_colaboradores_ficam_separados_e_em_ordem()
    {
        var dias = SituacaoDocumentos.Calcular([Ausencia(9, colaborador: Bruno), Ausencia(5), Ausencia(3)], []);

        dias.Where(d => d.ColaboradorId == Ana).Select(d => d.Data).ToArray().ShouldBe(new[] { Nov(3), Nov(5) });
        dias.Single(d => d.ColaboradorId == Bruno).Data.ShouldBe(Nov(9));
    }

    // ---------- Resumo (sem nome) ----------

    [Fact]
    public void Resumo_do_exemplo_do_contrato()
    {
        var pagina = Sugerida(300);
        var comprovante = Confirmada(301, dias: [4]);
        var dias = SituacaoDocumentos.Calcular([Ausencia(4), Ausencia(5, ligada: pagina), Ausencia(6)], [pagina, comprovante]);

        SituacaoDocumentos.Resumo(dias, 2)
            .ShouldBe("3 dias de atestado no ponto (04, 05 e 06/11): 1 comprovado, 1 com página sugerida, 1 sem documento");
    }

    [Fact]
    public void Resumo_omite_as_situacoes_zeradas_e_flexiona()
    {
        var dias = SituacaoDocumentos.Calcular([Ausencia(4), Ausencia(5)], [Confirmada(300, dias: [4, 5])]);
        SituacaoDocumentos.Resumo(dias, 1).ShouldBe("2 dias de atestado no ponto (04 e 05/11): 2 comprovados");

        var um = SituacaoDocumentos.Calcular([Ausencia(4, TipoOcorrencia.Abono)], []);
        SituacaoDocumentos.Resumo(um, 0).ShouldBe("1 dia de abono no ponto (04/11): 1 sem documento");
    }

    [Fact]
    public void Resumo_com_documentos_diferentes_e_sem_dias()
    {
        var dias = SituacaoDocumentos.Calcular([Ausencia(4), Ausencia(18, TipoOcorrencia.Abono)], []);
        SituacaoDocumentos.Resumo(dias, 0).ShouldBe("2 dias que exigem documento no ponto (04 e 18/11): 2 sem documento");

        SituacaoDocumentos.Resumo([], 1).ShouldBe("Nenhum dia do ponto exige documento; 1 página anexa.");
        SituacaoDocumentos.Resumo([], 3).ShouldBe("Nenhum dia do ponto exige documento; 3 páginas anexas.");
    }

    [Fact]
    public void Lista_de_dias_de_meses_diferentes_mostra_o_mes_em_cada_um()
    {
        SituacaoDocumentos.ListaDias([new DateOnly(2026, 10, 30), Nov(2)]).ShouldBe("30/10 e 02/11");
        SituacaoDocumentos.ListaDias([Nov(6), Nov(4), Nov(4)]).ShouldBe("04 e 06/11");
    }

    // ---------------------------------------------------- PUT sem datas: ligação na hora (coordenação, 09/12)

    private static readonly IReadOnlySet<DiaMes> SemDatas = new HashSet<DiaMes>();

    [Fact]
    public void Confirmar_sem_datas_liga_o_periodo_livre_e_o_dia_vira_Comprovado_na_hora()
    {
        var pagina = new PaginaAnexa(Competencia, Pdf, 300, 300); // o processamento não ligou a nenhum dia
        var ocorrencias = new[] { Ausencia(4), Ausencia(5) };
        Situacoes(SituacaoDocumentos.Calcular(ocorrencias, [pagina])).ShouldAllBe(s => s == SituacaoDocumento.SemDocumento);

        pagina.Confirmar(Ana, TipoAnexo.AtestadoMedico, Fiscal, Agora);
        var ligadas = SituacaoDocumentos.LigarAoConfirmar(pagina, SemDatas, ocorrencias, []);

        ligadas.Select(o => o.DataInicio).ToArray().ShouldBe(new[] { Nov(4), Nov(5) });
        Situacoes(SituacaoDocumentos.Calcular(ocorrencias, [pagina])).ShouldAllBe(s => s == SituacaoDocumento.Comprovado);
    }

    [Fact]
    public void Confirmar_sem_datas_prefere_o_periodo_com_a_data_escrita_na_pagina()
    {
        var pagina = Confirmada(300, tipo: TipoAnexo.AtestadoMedico);
        var ocorrencias = new[] { Ausencia(4), Ausencia(18) };

        SituacaoDocumentos.LigarAoConfirmar(pagina, new HashSet<DiaMes> { new(18, 11) }, ocorrencias, [])
            .ShouldHaveSingleItem().DataInicio.ShouldBe(Nov(18));
        ocorrencias[0].PaginaAnexaId.ShouldBeNull();
    }

    [Fact]
    public void Confirmar_sem_datas_nao_mexe_em_dia_ja_comprovado_nem_em_tipo_incompativel()
    {
        var outra = Confirmada(280, tipo: TipoAnexo.AtestadoMedico);
        var comprovado = Ausencia(4, ligada: outra);
        var declaracao = Ausencia(18, TipoOcorrencia.DeclaracaoComparecimento);
        var pagina = Confirmada(300, tipo: TipoAnexo.AtestadoMedico);

        SituacaoDocumentos.LigarAoConfirmar(pagina, SemDatas, [comprovado, declaracao], [outra]).ShouldBeEmpty();
        comprovado.PaginaAnexaId.ShouldBe(outra.Id);
        declaracao.PaginaAnexaId.ShouldBeNull();
    }

    [Fact]
    public void Confirmar_sem_datas_toma_o_dia_cuja_pagina_ligada_mudou_de_dono()
    {
        var antiga = Confirmada(280, dono: Bruno); // ligada à Ana no processamento, depois trocada para o Bruno
        var dia = Ausencia(4, ligada: antiga);
        var pagina = Confirmada(300);

        SituacaoDocumentos.LigarAoConfirmar(pagina, SemDatas, [dia], [antiga]).ShouldHaveSingleItem();
        dia.PaginaAnexaId.ShouldBe(pagina.Id);
    }

    [Fact]
    public void Pagina_ja_ligada_pelo_processamento_nao_e_reaproveitada_em_outro_periodo()
    {
        var pagina = Sugerida(300);
        var ocorrencias = new[] { Ausencia(4, ligada: pagina), Ausencia(18) };
        pagina.Confirmar(Ana, null, Fiscal, Agora);

        SituacaoDocumentos.LigarAoConfirmar(pagina, SemDatas, ocorrencias, [pagina]).ShouldBeEmpty();
        ocorrencias[1].PaginaAnexaId.ShouldBeNull();
    }

    [Fact]
    public void Confirmar_sem_datas_nao_aplica_a_dispensa()
    {
        // A dispensa muda o tratamento e a glosa: só o processamento a aplica.
        var abono = Ausencia(4, TipoOcorrencia.Abono);
        var email = Confirmada(300, tipo: TipoAnexo.EmailDispensa);

        SituacaoDocumentos.LigarAoConfirmar(email, new HashSet<DiaMes> { new(4, 11) }, [abono], []).ShouldHaveSingleItem();
        abono.Tratamento.ShouldBe(Tratamento.SemCobertura);
    }

    [Fact]
    public void Pagina_com_datas_ou_descartada_nao_passa_pela_ligacao_automatica()
    {
        var comDatas = Confirmada(300, dias: [4]);
        var descartada = new PaginaAnexa(Competencia, Pdf, 301, 301);
        descartada.Descartar(Fiscal, Agora);
        var dia = Ausencia(4);

        SituacaoDocumentos.LigarAoConfirmar(comDatas, SemDatas, [dia], []).ShouldBeEmpty();
        SituacaoDocumentos.LigarAoConfirmar(descartada, SemDatas, [dia], []).ShouldBeEmpty();
        dia.PaginaAnexaId.ShouldBeNull();
    }

    // ---------------------------------------------------- anexo avulso: tipo compatível (coordenação, 09/12)

    [Fact]
    public void Anexo_avulso_de_outro_tipo_nao_comprova_o_dia()
    {
        var dias = SituacaoDocumentos.Calcular([Ausencia(4)], [],
            [new AnexoAvulso(Guid.NewGuid(), Ana, Nov(4), TipoAnexo.DeclaracaoComparecimento)]);

        dias.ShouldHaveSingleItem().Situacao.ShouldBe(SituacaoDocumento.SemDocumento);
    }
}
