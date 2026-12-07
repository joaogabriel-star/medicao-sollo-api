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

    [Theory]
    [InlineData(2, 5, 1)] // 3 dias de diferença: mesmo período
    [InlineData(2, 6, 2)] // 4 dias: períodos separados
    public void Periodo_continuo_aceita_ate_3_dias_entre_ocorrencias(int a, int b, int periodos) =>
        VinculadorAnexos.Periodos([Ausencia(a), Ausencia(b)]).Count.ShouldBe(periodos);
}
