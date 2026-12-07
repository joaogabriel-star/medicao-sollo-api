using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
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
                           "Há página sugerida (pág. 301) aguardando a confirmação da fiscalização.");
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
