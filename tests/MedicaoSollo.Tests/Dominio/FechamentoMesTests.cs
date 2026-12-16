using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>docs/04 4-G, Etapa 5: condições do fechamento e decisões das pendências (regras puras).</summary>
public sealed class FechamentoMesTests
{
    [Theory]
    [InlineData(StatusCompetencia.Rascunho, true)]
    [InlineData(StatusCompetencia.EmConferencia, true)]
    [InlineData(StatusCompetencia.Respondida, true)]
    [InlineData(StatusCompetencia.Fechada, false)]
    [InlineData(StatusCompetencia.NfAutorizada, false)]
    public void Status_que_permitem_fechar(StatusCompetencia status, bool permite)
    {
        FechamentoMes.StatusPermite(status).ShouldBe(permite);
    }

    [Theory]
    [InlineData(Perfil.Gestor, true)]
    [InlineData(Perfil.Fiscal, false)]
    [InlineData(Perfil.Operador, false)]
    [InlineData(Perfil.Preposta, false)]
    [InlineData(Perfil.Leitura, false)]
    [InlineData(Perfil.Sollo, false)]
    public void So_o_admin_fecha(Perfil perfil, bool fecha)
    {
        FechamentoMes.AcoesPermitidas(StatusCompetencia.Rascunho, perfil).Count.ShouldBe(fecha ? 1 : 0);
    }

    [Fact]
    public void Competencia_fechada_nao_oferece_fechar()
    {
        FechamentoMes.AcoesPermitidas(StatusCompetencia.Fechada, Perfil.Gestor).ShouldBeEmpty();
    }

    [Fact]
    public void Bloqueios_na_ordem_do_contrato()
    {
        FechamentoMes.Bloqueios(semPonto: true, diasPendentes: 3, medicaoGerada: false)
            .ShouldBe(["SEM_PONTO", "CONFERENCIA_PENDENTE", "MEDICAO_NAO_GERADA"]);
        FechamentoMes.Bloqueios(semPonto: false, diasPendentes: 0, medicaoGerada: true).ShouldBeEmpty();
    }

    [Fact]
    public void Fechar_do_rascunho_grava_o_historico_com_o_motivo_so_quando_forcado()
    {
        var agora = DateTimeOffset.UtcNow;
        var competencia = Competencia.Criar(Guid.NewGuid(), MesCompetencia.De(2083, 11), Guid.NewGuid(), agora);

        competencia.FecharMes(Perfil.Gestor, Guid.NewGuid(), agora, forcado: true, motivo: "Motivo de teste longo");

        competencia.Status.ShouldBe(StatusCompetencia.Fechada);
        var ultimo = competencia.Historico.OrderBy(h => h.Em).Last();
        (ultimo.De, ultimo.Para, ultimo.Forcado, ultimo.Motivo).ShouldBe(
            (StatusCompetencia.Rascunho, StatusCompetencia.Fechada, true, "Motivo de teste longo"));
    }

    [Fact]
    public void Fechar_sem_forcar_nao_guarda_motivo()
    {
        var agora = DateTimeOffset.UtcNow;
        var competencia = Competencia.Criar(Guid.NewGuid(), MesCompetencia.De(2083, 11), Guid.NewGuid(), agora);

        competencia.FecharMes(Perfil.Gestor, Guid.NewGuid(), agora, forcado: false, motivo: "ignorado");

        competencia.Historico.OrderBy(h => h.Em).Last().Motivo.ShouldBeNull();
    }

    [Fact]
    public void Fiscal_nao_fecha_e_fechada_nao_fecha_de_novo()
    {
        var agora = DateTimeOffset.UtcNow;
        var competencia = Competencia.Criar(Guid.NewGuid(), MesCompetencia.De(2083, 11), Guid.NewGuid(), agora);

        Should.Throw<TransicaoInvalidaException>(() => competencia.FecharMes(Perfil.Fiscal, Guid.NewGuid(), agora, false, null));
        competencia.FecharMes(Perfil.Gestor, Guid.NewGuid(), agora, false, null);
        Should.Throw<TransicaoInvalidaException>(() => competencia.FecharMes(Perfil.Gestor, Guid.NewGuid(), agora, false, null));
    }

    [Theory]
    [InlineData("Sanada", StatusPendencia.Sanada)]
    [InlineData("Mantida", StatusPendencia.Mantida)]
    [InlineData("AceitaPelaFiscalizacao", StatusPendencia.AceitaPelaFiscalizacao)]
    public void Decisoes_aceitas(string texto, StatusPendencia status)
    {
        RegrasDecisaoPendencia.Decisao(texto).ShouldBe(status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sanada")]
    [InlineData("Aberta")]
    [InlineData("ResolvidaPorReprocessamento")]
    [InlineData("2")]
    public void Decisoes_recusadas(string? texto)
    {
        RegrasDecisaoPendencia.Decisao(texto).ShouldBeNull();
    }

    [Fact]
    public void Justificativa_obrigatoria_em_mantida_e_aceita()
    {
        RegrasDecisaoPendencia.ExigeJustificativa(StatusPendencia.Sanada).ShouldBeFalse();
        RegrasDecisaoPendencia.ExigeJustificativa(StatusPendencia.Mantida).ShouldBeTrue();
        RegrasDecisaoPendencia.ExigeJustificativa(StatusPendencia.AceitaPelaFiscalizacao).ShouldBeTrue();
    }

    [Fact]
    public void Fluxo_da_pendencia()
    {
        RegrasDecisaoPendencia.PodeResponder(StatusPendencia.Aberta).ShouldBeTrue();
        RegrasDecisaoPendencia.PodeResponder(StatusPendencia.Sanada).ShouldBeFalse();
        RegrasDecisaoPendencia.PodeDecidir(StatusPendencia.Respondida).ShouldBeTrue();
        RegrasDecisaoPendencia.PodeDecidir(StatusPendencia.Mantida).ShouldBeFalse();
        RegrasDecisaoPendencia.PodeReabrir(StatusPendencia.Mantida).ShouldBeTrue();
        RegrasDecisaoPendencia.PodeReabrir(StatusPendencia.Aberta).ShouldBeFalse();
        RegrasDecisaoPendencia.PodeReabrir(StatusPendencia.ResolvidaPorReprocessamento).ShouldBeFalse();
    }
}
