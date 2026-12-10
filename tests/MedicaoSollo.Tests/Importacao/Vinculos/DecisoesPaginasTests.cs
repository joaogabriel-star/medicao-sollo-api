using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;

namespace MedicaoSollo.Tests.Importacao.Vinculos;

/// <summary>Reaplicar decisões de páginas no reprocessamento, partindo o item quando elas divergem (regra de 04/12).</summary>
public sealed class DecisoesPaginasTests
{
    private static readonly Guid Contrato = Guid.NewGuid();
    private static readonly Guid Alfa = Guid.NewGuid();
    private static readonly Guid Beta = Guid.NewGuid();
    private static readonly Guid Fiscal = Guid.NewGuid();
    private static readonly string Sha = new('a', 64);

    private static DecisaoPaginaAnexa Decisao(
        int pagina, Guid? colaborador, TipoAnexo? tipo = TipoAnexo.AtestadoMedico, DateOnly[]? datas = null)
    {
        var item = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), pagina, pagina);
        if (colaborador is { } id)
        {
            item.Confirmar(id, tipo, Fiscal, DateTimeOffset.UtcNow, datas);
        }
        else
        {
            item.Descartar(Fiscal, DateTimeOffset.UtcNow);
        }

        var decisao = new DecisaoPaginaAnexa(Contrato, Sha, pagina);
        decisao.Registrar(item);
        return decisao;
    }

    private static string Faixas(IReadOnlyList<ItemComDecisao> itens) =>
        string.Join(" ", itens.Select(i => $"{i.Item.PaginaInicial}-{i.Item.PaginaFinal}"));

    [Fact]
    public void Sem_decisoes_os_itens_ficam_como_vieram()
    {
        var itens = new[] { new ItemPaginaAnexa(274, 276, Alfa, OrigemSugestao.Nome), new ItemPaginaAnexa(277, 277, null, null) };

        var r = DecisoesPaginas.Aplicar(itens, new Dictionary<int, DecisaoPaginaAnexa>());

        Faixas(r).ShouldBe("274-276 277-277");
        r.ShouldAllBe(i => i.Decisao == null);
        r.Select(DecisoesPaginas.StatusFinal).ToArray().ShouldBe(new[] { StatusVinculo.Sugerido, StatusVinculo.SemSugestao });
        r.Count(DecisoesPaginas.PrecisaDeDono).ShouldBe(1);
    }

    [Fact]
    public void Mesma_decisao_em_todas_as_paginas_mantem_o_item_inteiro()
    {
        var itens = new[] { new ItemPaginaAnexa(274, 276, Alfa, OrigemSugestao.Nome) };
        var decisoes = new[] { 274, 275, 276 }.ToDictionary(p => p, p => Decisao(p, Beta));

        var r = DecisoesPaginas.Aplicar(itens, decisoes).Single();

        Faixas([r]).ShouldBe("274-276");
        DecisoesPaginas.StatusFinal(r).ShouldBe(StatusVinculo.Confirmado);
        var pagina = r.Criar(Guid.NewGuid(), Guid.NewGuid());
        pagina.ColaboradorId.ShouldBe(Beta);
        pagina.ColaboradorSugeridoId.ShouldBe(Alfa); // a sugestão nova continua visível
    }

    [Fact]
    public void Decisoes_diferentes_partem_o_item()
    {
        // 274 e 275 confirmadas em Beta; 276 descartada; 277 e 278 sem decisão.
        var itens = new[] { new ItemPaginaAnexa(274, 278, Alfa, OrigemSugestao.NomeParcial) };
        var decisoes = new Dictionary<int, DecisaoPaginaAnexa>
        {
            [274] = Decisao(274, Beta),
            [275] = Decisao(275, Beta),
            [276] = Decisao(276, null),
        };

        var r = DecisoesPaginas.Aplicar(itens, decisoes);

        Faixas(r).ShouldBe("274-275 276-276 277-278");
        r.Select(DecisoesPaginas.StatusFinal).ToArray()
            .ShouldBe(new[] { StatusVinculo.Confirmado, StatusVinculo.Descartado, StatusVinculo.Sugerido });
        r.ShouldAllBe(i => i.Item.ColaboradorSugeridoId == Alfa && i.Item.Origem == OrigemSugestao.NomeParcial);
        r.Count(DecisoesPaginas.PrecisaDeDono).ShouldBe(0); // a parte sem decisão ainda tem sugestão
    }

    [Fact]
    public void Mesmo_colaborador_com_tipo_de_anexo_diferente_tambem_parte()
    {
        var itens = new[] { new ItemPaginaAnexa(300, 301, null, null) };
        var decisoes = new Dictionary<int, DecisaoPaginaAnexa>
        {
            [300] = Decisao(300, Alfa, TipoAnexo.AtestadoMedico),
            [301] = Decisao(301, Alfa, TipoAnexo.AtestadoComparecimento),
        };

        Faixas(DecisoesPaginas.Aplicar(itens, decisoes)).ShouldBe("300-300 301-301");
    }

    // ---------- v0.8: datas escolhidas na T03 ----------

    [Fact]
    public void Datas_escolhidas_sobrevivem_ao_reprocessamento()
    {
        var dias = new[] { new DateOnly(2026, 11, 5), new DateOnly(2026, 11, 4) };
        var itens = new[] { new ItemPaginaAnexa(300, 300, Alfa, OrigemSugestao.Nome) };
        var decisoes = new Dictionary<int, DecisaoPaginaAnexa> { [300] = Decisao(300, Alfa, datas: dias) };

        var pagina = DecisoesPaginas.Aplicar(itens, decisoes).Single().Criar(Guid.NewGuid(), Guid.NewGuid());

        decisoes[300].Datas.ToArray().ShouldBe(new[] { new DateOnly(2026, 11, 4), new DateOnly(2026, 11, 5) }); // em ordem
        pagina.Status.ShouldBe(StatusVinculo.Confirmado);
        pagina.Datas.ToArray().ShouldBe(new[] { new DateOnly(2026, 11, 4), new DateOnly(2026, 11, 5) });
    }

    [Fact]
    public void Mesmo_colaborador_com_datas_diferentes_tambem_parte()
    {
        var itens = new[] { new ItemPaginaAnexa(300, 302, Alfa, OrigemSugestao.Nome) };
        var decisoes = new Dictionary<int, DecisaoPaginaAnexa>
        {
            [300] = Decisao(300, Alfa, datas: [new DateOnly(2026, 11, 4)]),
            [301] = Decisao(301, Alfa, datas: [new DateOnly(2026, 11, 4)]),
            [302] = Decisao(302, Alfa, datas: [new DateOnly(2026, 11, 18)]),
        };

        Faixas(DecisoesPaginas.Aplicar(itens, decisoes)).ShouldBe("300-301 302-302");
    }

    [Fact]
    public void Descartar_limpa_as_datas()
    {
        var pagina = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 300, 300);
        pagina.Confirmar(Alfa, null, Fiscal, DateTimeOffset.UtcNow, [new DateOnly(2026, 11, 4)]);

        pagina.Descartar(Fiscal, DateTimeOffset.UtcNow);

        pagina.Datas.ShouldBeEmpty();
    }
}
