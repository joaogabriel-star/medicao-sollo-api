using MedicaoSollo.Api.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;

namespace MedicaoSollo.Tests.Importacao;

/// <summary>3c-C: ?tipo= e ?q= das páginas anexas (B4) e a devolução que sobrevive ao reprocessamento (B6). Puros.</summary>
public class FiltroPaginasAnexasTests
{
    private static PaginaAnexa Pagina(int inicial, int final = 0, string? titulo = null, TipoAnexo? detectado = null, params DateOnly[] lidas)
    {
        var p = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), inicial, final == 0 ? inicial : final);
        p.DefinirDeteccao(titulo, detectado);
        p.DefinirDatasLidas(lidas);
        return p;
    }

    [Fact]
    public void Tipo_usa_o_confirmado_e_sem_ele_o_detectado_e_comparecimento_inclui_a_declaracao()
    {
        var declaracao = Pagina(300, detectado: TipoAnexo.DeclaracaoComparecimento);
        var medico = Pagina(301, detectado: TipoAnexo.AtestadoMedico);
        var confirmadaComoComparecimento = Pagina(302, detectado: TipoAnexo.AtestadoMedico);
        confirmadaComoComparecimento.Confirmar(Guid.NewGuid(), TipoAnexo.AtestadoComparecimento, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        var semTipo = Pagina(303);

        FiltroPaginasAnexas.TipoCorresponde(declaracao, TipoAnexo.AtestadoComparecimento).ShouldBeTrue();
        FiltroPaginasAnexas.TipoCorresponde(declaracao, TipoAnexo.DeclaracaoComparecimento).ShouldBeTrue();
        FiltroPaginasAnexas.TipoCorresponde(confirmadaComoComparecimento, TipoAnexo.AtestadoComparecimento).ShouldBeTrue();
        FiltroPaginasAnexas.TipoCorresponde(confirmadaComoComparecimento, TipoAnexo.AtestadoMedico).ShouldBeFalse(); // vale o confirmado
        FiltroPaginasAnexas.TipoCorresponde(medico, TipoAnexo.AtestadoComparecimento).ShouldBeFalse();
        FiltroPaginasAnexas.TipoCorresponde(semTipo, TipoAnexo.AtestadoMedico).ShouldBeFalse();
    }

    [Theory]
    [InlineData("291", true)]          // página no meio do item 290-292
    [InlineData("293", false)]
    [InlineData("23/11", true)]        // data lida
    [InlineData("23/11/2026", true)]
    [InlineData("24/11", false)]
    [InlineData("comparecimento", true)] // título, sem acento e sem maiúsculas
    [InlineData("DECLARAÇÃO", true)]
    [InlineData("médico", false)]
    [InlineData("  ", true)]
    public void Busca_por_pagina_data_lida_titulo_e_tipo(string q, bool acha)
    {
        var p = Pagina(290, 292, "Declaração de comparecimento", TipoAnexo.DeclaracaoComparecimento, new DateOnly(2026, 11, 23));

        FiltroPaginasAnexas.Busca(p, q).ShouldBe(acha);
    }

    [Fact]
    public void Busca_pelo_rotulo_do_tipo_quando_nao_ha_titulo()
    {
        var p = Pagina(300, detectado: TipoAnexo.AtestadoMedico);

        FiltroPaginasAnexas.Busca(p, "medico").ShouldBeTrue();
        FiltroPaginasAnexas.Busca(p, "acompanhamento").ShouldBeFalse();
    }

    [Fact]
    public void Devolvida_volta_sem_dono_sem_sugestao_e_continua_assim_no_reprocessamento()
    {
        var colaborador = Guid.NewGuid();
        var usuario = Guid.NewGuid();
        var pagina = Pagina(300);
        pagina.Sugerir(colaborador, OrigemSugestao.Nome);
        pagina.Confirmar(colaborador, TipoAnexo.AtestadoMedico, usuario, DateTimeOffset.UnixEpoch, [new DateOnly(2026, 11, 3)]);

        pagina.Devolver(usuario, DateTimeOffset.UnixEpoch);

        pagina.Status.ShouldBe(StatusVinculo.SemSugestao);
        pagina.ColaboradorId.ShouldBeNull();
        pagina.ColaboradorSugeridoId.ShouldBeNull();
        pagina.TipoAnexo.ShouldBeNull();
        pagina.Datas.ShouldBeEmpty();

        // Reprocessar o mesmo PDF: a sugestão automática volta a apontar o mesmo colaborador, mas a devolução prevalece.
        var decisao = new DecisaoPaginaAnexa(Guid.NewGuid(), new string('a', 64), 300);
        decisao.RegistrarDevolucao(usuario, DateTimeOffset.UnixEpoch);
        var item = DecisoesPaginas.Aplicar([new ItemPaginaAnexa(300, 300, colaborador, OrigemSugestao.Nome)],
            new Dictionary<int, DecisaoPaginaAnexa> { [300] = decisao }).Single();
        var recriada = item.Criar(Guid.NewGuid(), Guid.NewGuid());

        recriada.Status.ShouldBe(StatusVinculo.SemSugestao);
        recriada.ColaboradorSugeridoId.ShouldBeNull();
        DecisoesPaginas.StatusFinal(item).ShouldBe(StatusVinculo.SemSugestao);
        DecisoesPaginas.PrecisaDeDono(item).ShouldBeTrue(); // volta a gerar PONTO_PAGINA_SEM_DONO
    }

    [Fact]
    public void Descartada_e_depois_confirmada_deixa_de_ser_devolvida()
    {
        var item = Pagina(300);
        item.Confirmar(Guid.NewGuid(), null, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        var decisao = new DecisaoPaginaAnexa(Guid.NewGuid(), new string('b', 64), 300);
        decisao.RegistrarDevolucao(Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        decisao.Registrar(item);

        decisao.Devolvida.ShouldBeFalse();
        decisao.ColaboradorId.ShouldBe(item.ColaboradorId);
    }
}
