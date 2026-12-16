using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Pendencias;
using MedicaoSollo.Infrastructure.Saidas;

namespace MedicaoSollo.Tests.Saidas;

/// <summary>docs/04 4-G, Etapa 5: conteúdo do ofício e do relatório (regra pura). Nomes fictícios.</summary>
public sealed class MontagemOficioTests
{
    private static readonly MesCompetencia Mes = MesCompetencia.De(2083, 11);
    private static readonly ColaboradorSaida Bruna = new(Guid.NewGuid(), "Bruna Ficticia B.", "B-01", "Recepcionista");
    private static readonly ColaboradorSaida Alvaro = new(Guid.NewGuid(), "Álvaro Ficticio A.", "A-01", "Copeiro");
    private static readonly Dictionary<Guid, ColaboradorSaida> Colaboradores = new() { [Bruna.Id] = Bruna, [Alvaro.Id] = Alvaro };

    private static DateOnly N(int dia) => new(2083, 11, dia);

    private static PendenciaSaida P(
        RegraId regra, ColaboradorSaida? c, int secao, int? dia = null, StatusPendencia status = StatusPendencia.Aberta, int? linha = null) =>
        new(Guid.NewGuid(), regra, status, secao, c?.Id, dia is { } d ? [N(d)] : [], $"Título {regra}", $"Texto {regra}", linha);

    [Fact]
    public void Oficio_leva_so_as_secoes_com_item_com_os_titulos_da_docs_02()
    {
        var conteudo = MontagemOficio.Oficio(Mes, "22/2025",
        [
            P(RegraId.FaltaSemJustificativa, Bruna, 3, 6),
            P(RegraId.RegistroDevolvido, Alvaro, 2, 7),
        ], Colaboradores);

        conteudo.Secoes.Select(s => (s.Numero, s.Titulo)).ShouldBe(
        [
            (2, "Complementação de documentação comprobatória"),
            (3, "Ausência de cobertura nos postos"),
        ]);
        conteudo.TotalItens.ShouldBe(2);
    }

    [Fact]
    public void Oficio_leva_so_as_abertas()
    {
        var conteudo = MontagemOficio.Oficio(Mes, "22/2025",
        [
            P(RegraId.FaltaSemJustificativa, Bruna, 3, 6, StatusPendencia.Respondida),
            P(RegraId.FaltaSemJustificativa, Bruna, 3, 7, StatusPendencia.Sanada),
            P(RegraId.FaltaSemJustificativa, Bruna, 3, 8, StatusPendencia.ResolvidaPorReprocessamento),
        ], Colaboradores);

        conteudo.Secoes.ShouldBeEmpty();
    }

    [Fact]
    public void Oficio_deixa_fora_o_fluxo_antigo_e_as_observacoes_da_planilha()
    {
        var conteudo = MontagemOficio.Oficio(Mes, "22/2025",
        [
            P(RegraId.R01, Bruna, 3, 6),
            P(RegraId.Manual, null, 2, linha: 12),
            P(RegraId.Manual, Alvaro, 1),
        ], Colaboradores);

        var item = conteudo.Secoes.ShouldHaveSingleItem().Itens.ShouldHaveSingleItem();
        item.Regra.ShouldBe(RegraId.Manual);
        item.Colaborador.ShouldBe(Alvaro);
        conteudo.Secoes[0].Numero.ShouldBe(1);
    }

    [Fact]
    public void Dias_do_mesmo_colaborador_e_da_mesma_origem_viram_um_item_com_o_texto_refeito()
    {
        var a = P(RegraId.FaltaSemJustificativa, Bruna, 3, 10);
        var b = P(RegraId.FaltaSemJustificativa, Bruna, 3, 6);

        var item = MontagemOficio.Oficio(Mes, "22/2025", [a, b], Colaboradores).Secoes.Single().Itens.ShouldHaveSingleItem();

        item.PendenciaIds.ShouldBe([a.Id, b.Id], ignoreOrder: true);
        item.Datas.ShouldBe([N(6), N(10)]);
        item.Texto.ShouldBe(TextosPendenciaMes.Texto(RegraId.FaltaSemJustificativa, [N(6), N(10)]));
    }

    [Fact]
    public void Registros_devolvidos_nao_se_juntam()
    {
        var conteudo = MontagemOficio.Oficio(Mes, "22/2025",
        [
            P(RegraId.RegistroDevolvido, Bruna, 2, 6),
            P(RegraId.RegistroDevolvido, Bruna, 2, 9),
        ], Colaboradores);

        conteudo.TotalItens.ShouldBe(2);
    }

    [Fact]
    public void Itens_por_nome_sem_acento_depois_data_e_sem_colaborador_no_fim()
    {
        var conteudo = MontagemOficio.Oficio(Mes, "22/2025",
        [
            P(RegraId.Manual, null, 2, 1),
            P(RegraId.OcorrenciaSemRegistro, Bruna, 2, 3),
            P(RegraId.RegistroDevolvido, Alvaro, 2, 9),
            P(RegraId.PontoCoberturaPendente, Alvaro, 2, 4),
        ], Colaboradores);

        conteudo.Secoes.Single().Itens.Select(i => (i.Colaborador?.Nome, i.Datas.FirstOrDefault())).ShouldBe(
        [
            ("Álvaro Ficticio A.", N(4)),
            ("Álvaro Ficticio A.", N(9)),
            ("Bruna Ficticia B.", N(3)),
            ((string?)null, N(1)),
        ]);
    }

    [Fact]
    public void Relatorio_agrupa_por_colaborador_com_a_situacao_e_sem_as_resolvidas_por_reprocessamento()
    {
        var conteudo = MontagemOficio.Relatorio(Mes, "22/2025",
        [
            P(RegraId.FaltaSemJustificativa, Bruna, 3, 6, StatusPendencia.Mantida),
            P(RegraId.OcorrenciaSemRegistro, Bruna, 2, 3),
            P(RegraId.RegistroDevolvido, Alvaro, 2, 5, StatusPendencia.ResolvidaPorReprocessamento),
            P(RegraId.R01, Alvaro, 3, 5),
        ], Colaboradores);

        var grupo = conteudo.Grupos.ShouldHaveSingleItem();
        grupo.Colaborador.ShouldBe(Bruna);
        grupo.Linhas.Select(l => (l.Datas[0], l.Status)).ShouldBe([(N(3), StatusPendencia.Aberta), (N(6), StatusPendencia.Mantida)]);
        MontagemOficio.Situacao(StatusPendencia.AceitaPelaFiscalizacao).ShouldBe("Aceita pela fiscalização");
    }

    [Fact]
    public void Mes_por_extenso_em_portugues()
    {
        MontagemOficio.MesPorExtenso(Mes).ShouldBe("novembro de 2083");
    }
}
