namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// Página do cartão de ponto de cada colaborador, para as evidências (docs/02 seção 3.8, v0.8). Com mais de um cartão do
/// mesmo colaborador, a data escolhe o cartão que tem aquele dia; sem data (ou dia que nenhum cartão traz), vale o primeiro.
/// As descrições nunca têm nome: "Cartão de ponto, dia 14/11", "Cartão de ponto de quem cobriu, dias 03/11 e 05/11".
/// </summary>
public sealed class IndiceCartoes
{
    public const string Cartao = "Cartão de ponto";
    public const string CartaoTitular = "Cartão de ponto do titular";
    public const string CartaoQuemCobriu = "Cartão de ponto de quem cobriu";

    public static readonly IndiceCartoes Vazio = new([]);

    private readonly Dictionary<Guid, List<(int Pagina, HashSet<DateOnly> Dias)>> porColaborador;

    public IndiceCartoes(IEnumerable<CartaoRegras> cartoes)
    {
        porColaborador = cartoes
            .GroupBy(c => c.ColaboradorId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(c => c.Cartao.Pagina)
                    .Select(c => (Pagina: c.Cartao.Pagina, Dias: c.Cartao.Dias.Select(d => d.Data).ToHashSet()))
                    .ToList());
    }

    /// <summary>Página do cartão do colaborador que tem o dia; sem esse cartão, a do primeiro; sem cartão, nula.</summary>
    public int? Pagina(Guid? colaboradorId, DateOnly? data = null)
    {
        if (colaboradorId is not { } id || !porColaborador.TryGetValue(id, out var cartoes))
        {
            return null;
        }

        if (data is { } dia)
        {
            foreach (var (pagina, dias) in cartoes)
            {
                if (dias.Contains(dia))
                {
                    return pagina;
                }
            }
        }

        return cartoes[0].Pagina;
    }

    /// <summary>Uma evidência por página do cartão, com os dias daquela página. Sem cartão, nenhuma.</summary>
    public IReadOnlyList<PaginaEvidencia> Evidencias(Guid? colaboradorId, IEnumerable<DateOnly> datas, string rotulo = Cartao)
    {
        var dias = datas.Distinct().Order().ToList();
        if (dias.Count == 0)
        {
            return Pagina(colaboradorId) is { } unica ? [new PaginaEvidencia(unica, rotulo)] : [];
        }

        return dias
            .Select(d => (Pagina: Pagina(colaboradorId, d), Dia: d))
            .Where(x => x.Pagina is not null)
            .GroupBy(x => x.Pagina!.Value)
            .OrderBy(g => g.Key)
            .Select(g => new PaginaEvidencia(g.Key, Descrever(rotulo, g.Select(x => x.Dia).ToList())))
            .ToList();
    }

    /// <summary>"Cartão de ponto, dia 14/11" ou "Cartão de ponto, dias 03/11, 04/11 e 05/11".</summary>
    public static string Descrever(string rotulo, IReadOnlyList<DateOnly> dias)
    {
        if (dias.Count == 0)
        {
            return rotulo;
        }

        var texto = dias.Count == 1
            ? TextoPendencia.DiaMes(dias[0])
            : $"{string.Join(", ", dias.Take(dias.Count - 1).Select(TextoPendencia.DiaMes))} e {TextoPendencia.DiaMes(dias[^1])}";
        return $"{rotulo}, {(dias.Count == 1 ? "dia" : "dias")} {texto}";
    }
}
