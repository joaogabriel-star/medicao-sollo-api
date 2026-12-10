using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;

namespace MedicaoSollo.Infrastructure.Importacao.Vinculos;

/// <summary>Item de página anexa pronto para gravar, com a decisão já tomada para as suas páginas (se houver).</summary>
public sealed record ItemComDecisao(ItemPaginaAnexa Item, DecisaoPaginaAnexa? Decisao)
{
    /// <summary>Cria a entidade com a sugestão e, se houver, reaplica a decisão guardada.</summary>
    public PaginaAnexa Criar(Guid competenciaId, Guid arquivoId)
    {
        var pagina = Item.Criar(competenciaId, arquivoId);
        if (Decisao is not null)
        {
            pagina.Reaplicar(Decisao);
        }

        return pagina;
    }
}

/// <summary>
/// Reaplica as decisões da fiscalização num reprocessamento do MESMO PDF (chave contrato + SHA-256 + página, seção 3.5-A).
/// O agrupamento pode mudar entre processamentos (um nome alternativo novo muda a sugestão), então um item pode juntar
/// páginas com decisões diferentes. Regra de 04/12 (docs/01, PaginaAnexa): o item é PARTIDO para que cada parte tenha
/// páginas consecutivas com a mesma decisão, ou todas sem decisão. A sugestão e a origem continuam as do item original.
/// </summary>
public static class DecisoesPaginas
{
    public static IReadOnlyList<ItemComDecisao> Aplicar(
        IReadOnlyList<ItemPaginaAnexa> itens, IReadOnlyDictionary<int, DecisaoPaginaAnexa> decisoesPorPagina)
    {
        var resultado = new List<ItemComDecisao>();
        foreach (var item in itens)
        {
            var inicio = item.PaginaInicial;
            var decisaoAtual = decisoesPorPagina.GetValueOrDefault(inicio);

            for (var pagina = item.PaginaInicial + 1; pagina <= item.PaginaFinal + 1; pagina++)
            {
                var fim = pagina > item.PaginaFinal;
                var decisao = fim ? null : decisoesPorPagina.GetValueOrDefault(pagina);
                if (!fim && MesmaDecisao(decisaoAtual, decisao))
                {
                    continue;
                }

                resultado.Add(new ItemComDecisao(item with { PaginaInicial = inicio, PaginaFinal = pagina - 1 }, decisaoAtual));
                inicio = pagina;
                decisaoAtual = decisao;
            }
        }

        return resultado;
    }

    /// <summary>Mesma decisão = mesmo conteúdo (descartada, colaborador, tipo e, v0.8, datas), não o mesmo registro.</summary>
    private static bool MesmaDecisao(DecisaoPaginaAnexa? a, DecisaoPaginaAnexa? b) =>
        (a, b) switch
        {
            (null, null) => true,
            ({ } x, { } y) => x.Descartada == y.Descartada && x.Devolvida == y.Devolvida && x.ColaboradorId == y.ColaboradorId
                              && x.TipoAnexo == y.TipoAnexo && x.Datas.SequenceEqual(y.Datas),
            _ => false,
        };

    /// <summary>
    /// Status do item depois de reaplicar: contam para o aviso de página sem dono os ainda sem decisão e sem sugestão, e
    /// os devolvidos (3c-C, B6), que voltaram a precisar de dono.
    /// </summary>
    public static bool PrecisaDeDono(ItemComDecisao item) =>
        item.Decisao is { Devolvida: true } || (item.Decisao is null && item.Item.ColaboradorSugeridoId is null);

    public static StatusVinculo StatusFinal(ItemComDecisao item) => item.Decisao switch
    {
        { Devolvida: true } => StatusVinculo.SemSugestao,
        { Descartada: true } => StatusVinculo.Descartado,
        { } => StatusVinculo.Confirmado,
        null => item.Item.ColaboradorSugeridoId is null ? StatusVinculo.SemSugestao : StatusVinculo.Sugerido,
    };
}
