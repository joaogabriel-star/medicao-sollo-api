using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Tests.Dominio;

public sealed class CompetenciaTests
{
    private static readonly DateTimeOffset Agora = new(2026, 10, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Usuario = Guid.CreateVersion7();

    private static Competencia Nova(string mes = "2026-09") =>
        Competencia.Criar(Guid.CreateVersion7(), MesCompetencia.Parse(mes), Usuario, Agora);

    [Fact]
    public void Criar_comeca_em_rascunho_com_historico_inicial()
    {
        var c = Nova();

        c.Status.ShouldBe(StatusCompetencia.Rascunho);
        c.Mes.ShouldBe("2026-09");
        c.DiasNoMes.ShouldBe(30);
        c.Historico.Count.ShouldBe(1);
        var h = c.Historico.Single();
        h.De.ShouldBeNull();
        h.Para.ShouldBe(StatusCompetencia.Rascunho);
        h.UsuarioId.ShouldBe(Usuario);
    }

    [Fact]
    public void Executar_transicao_valida_muda_status_e_registra_historico()
    {
        var c = Nova();

        c.Executar(AcaoCompetencia.Enviar, Perfil.Fiscal, solloOperaEnvio: false, Usuario, Agora.AddHours(1));

        c.Status.ShouldBe(StatusCompetencia.Enviada);
        c.AtualizadaEm.ShouldBe(Agora.AddHours(1));
        c.Historico.Count.ShouldBe(2);
        var ultimo = c.Historico.Last();
        ultimo.De.ShouldBe(StatusCompetencia.Rascunho);
        ultimo.Para.ShouldBe(StatusCompetencia.Enviada);
    }

    [Fact]
    public void Executar_transicao_invalida_lanca_e_nao_altera_nada()
    {
        var c = Nova();

        // Leitura nunca transiciona (desde a v0.7, o Gestor pode enviar).
        Should.Throw<TransicaoInvalidaException>(() => c.Executar(AcaoCompetencia.Enviar, Perfil.Leitura, solloOperaEnvio: true, Usuario, Agora));

        c.Status.ShouldBe(StatusCompetencia.Rascunho);
        c.Historico.Count.ShouldBe(1);
        c.AtualizadaEm.ShouldBe(Agora);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sollo_so_envia_o_rascunho_com_o_parametro_ligado(bool solloOperaEnvio)
    {
        var c = Nova();

        if (solloOperaEnvio)
        {
            c.Executar(AcaoCompetencia.Enviar, Perfil.Sollo, solloOperaEnvio, Usuario, Agora.AddHours(1));
            c.Status.ShouldBe(StatusCompetencia.Enviada);
        }
        else
        {
            Should.Throw<TransicaoInvalidaException>(() => c.Executar(AcaoCompetencia.Enviar, Perfil.Sollo, solloOperaEnvio, Usuario, Agora));
            c.Status.ShouldBe(StatusCompetencia.Rascunho);
        }

        c.AcoesPermitidas(Perfil.Sollo, solloOperaEnvio).ShouldBeEmpty(); // depois de enviada, ou na Fase 1
    }

    [Fact]
    public void Processar_nao_muda_status_nem_gera_historico()
    {
        var c = Nova();

        c.Executar(AcaoCompetencia.Processar, Perfil.Operador, solloOperaEnvio: false, Usuario, Agora.AddMinutes(5));

        c.Status.ShouldBe(StatusCompetencia.Rascunho);
        c.Historico.Count.ShouldBe(1);
    }

    [Fact]
    public void Ciclo_completo_com_duas_rodadas_de_saneamento()
    {
        var c = Nova();
        var t = Agora;

        // Fase 1 (solloOperaEnvio = false): a fiscalização envia; a Sollo responde e registra a NF.
        const bool fase1 = false;
        c.Executar(AcaoCompetencia.Enviar, Perfil.Operador, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.IniciarConferencia, Perfil.Operador, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.EnviarSaneamento, Perfil.Fiscal, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.Responder, Perfil.Sollo, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.ReabrirSaneamento, Perfil.Operador, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.Responder, Perfil.Sollo, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.Fechar, Perfil.Gestor, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.AutorizarNf, Perfil.Gestor, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.RegistrarNotaFiscal, Perfil.Sollo, fase1, Usuario, t = t.AddHours(1));
        c.Executar(AcaoCompetencia.EncaminharSei, Perfil.Fiscal, fase1, Usuario, t.AddHours(1));

        c.Status.ShouldBe(StatusCompetencia.EncaminhadaSei);
        c.Historico.Select(h => h.Para).ShouldBe(new[]
        {
            StatusCompetencia.Rascunho, StatusCompetencia.Enviada, StatusCompetencia.EmConferencia,
            StatusCompetencia.EmSaneamento, StatusCompetencia.Respondida, StatusCompetencia.EmSaneamento,
            StatusCompetencia.Respondida, StatusCompetencia.Fechada, StatusCompetencia.NfAutorizada,
            StatusCompetencia.NfRecebida, StatusCompetencia.EncaminhadaSei,
        });
    }

    [Theory]
    [InlineData(StatusCompetencia.Rascunho, false)]
    [InlineData(StatusCompetencia.EmConferencia, false)]
    [InlineData(StatusCompetencia.Respondida, false)]
    [InlineData(StatusCompetencia.Fechada, true)]
    [InlineData(StatusCompetencia.NfAutorizada, true)]
    [InlineData(StatusCompetencia.EncaminhadaSei, true)]
    public void Sollo_so_ve_valores_a_partir_de_fechada(StatusCompetencia status, bool esperado)
    {
        Competencia.EstaFechadaOuAlem(status).ShouldBe(esperado);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Fiscalizacao_e_leitura_sempre_veem_valores(bool restringirValoresSollo)
    {
        var c = Nova();
        foreach (var perfil in new[] { Perfil.Operador, Perfil.Fiscal, Perfil.Gestor, Perfil.Leitura })
        {
            c.ValoresVisiveisPara(perfil, restringirValoresSollo).ShouldBeTrue(perfil.ToString());
        }
    }

    [Fact]
    public void Sollo_ve_valores_por_padrao_quando_o_contrato_nao_restringe()
    {
        // Rascunho: o caso em que a restrição antiga escondia os valores.
        Nova().ValoresVisiveisPara(Perfil.Sollo, restringirValoresSollo: false).ShouldBeTrue();
    }

    [Fact]
    public void Sollo_nao_ve_valores_antes_de_fechada_quando_o_contrato_restringe()
    {
        Nova().ValoresVisiveisPara(Perfil.Sollo, restringirValoresSollo: true).ShouldBeFalse();
    }

    [Fact]
    public void Parametros_novos_nao_restringem_a_sollo()
    {
        new MedicaoSollo.Domain.Contratos.ParametrosContrato().RestringirValoresSollo.ShouldBeFalse();
    }

    [Fact]
    public void Parametros_novos_comecam_na_fase_1_sem_a_sollo_operar_o_envio()
    {
        new MedicaoSollo.Domain.Contratos.ParametrosContrato().SolloOperaEnvio.ShouldBeFalse();
    }
}
