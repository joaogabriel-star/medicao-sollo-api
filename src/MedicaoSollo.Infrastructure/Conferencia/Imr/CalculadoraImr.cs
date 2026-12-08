using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia.Imr;

/// <summary>O que o IMR precisa de cada pendência (sem texto nem dados pessoais).</summary>
public sealed record PendenciaImr(Guid Id, RegraId Regra, Severidade Severidade, StatusPendencia Status, Guid? ColaboradorId);

/// <summary>Um indicador do IMR já contado (vira <see cref="ItemImr"/> e o item do ImrDto).</summary>
/// <param name="OcorrenciasPossiveis">
/// Q30 (08/12): pendências ainda não decididas de um indicador que só conta com a pendência <c>Mantida</c> (hoje só
/// GestaoJornada). Não entram em <see cref="Ocorrencias"/>, no subtotal nem na faixa.
/// </param>
public sealed record ItemImrCalculado(
    IndicadorImr Indicador, int PontosPorOcorrencia, int Ocorrencias, OrigemItemImr Origem,
    IReadOnlyList<Guid> PendenciaIds, string? Observacao = null, int OcorrenciasPossiveis = 0)
{
    public int Subtotal => PontosPorOcorrencia * Ocorrencias;
    public int SubtotalPossivel => PontosPorOcorrencia * OcorrenciasPossiveis;
}

/// <param name="Faixa">0 = tolerância; 1 a 8 = "Ajuste 1" a "Ajuste 8" do modelo oficial (ordem das faixas por <c>de</c>).</param>
/// <param name="PontosPossiveis">Soma das ocorrências possíveis × peso (Q30), mostrada à parte; fora da faixa.</param>
/// <param name="BaseDesconto">Valor sobre o qual o percentual incide (Q18-bis).</param>
public sealed record ResultadoImr(
    IReadOnlyList<ItemImrCalculado> Itens, int PontosTotal, int PontosPossiveis, int Faixa, decimal DescontoPercentual,
    decimal BaseDesconto, decimal ValorDesconto);

/// <summary>
/// IMR automático e C06 (docs/01 seção 6, D29). Cada ocorrência vale o peso do indicador (<c>imrPontos</c>); a soma cai
/// numa faixa (<c>imrFaixas</c>) que dá o percentual de desconto sobre a fatura. O IMR é separado da glosa.
/// <list type="bullet">
/// <item>Cobertura: R01, uma ocorrência por dia sem cobertura (a R01 já é uma pendência por dia; dispensa e férias
/// isentas pela R17 não geram R01).</item>
/// <item>GestaoJornada: R11, por colaborador, SÓ com a pendência <c>Mantida</c> (Q30, resolvida pela Mayra: mantida depois da resposta da Sollo). Aberta e Respondida
/// viram "ocorrências possíveis", à parte.</item>
/// <item>ControlePonto: R13 e R14, por funcionário (quem tem as duas conta uma vez).</item>
/// <item>QualificacaoTecnica: R07, por funcionário.</item>
/// </list>
/// Contam só pendências (não avisos) ainda de pé: Aberta, Respondida ou Mantida. Sanada, AceitaPelaFiscalizacao e
/// ResolvidaPorReprocessamento saem do IMR. Os demais indicadores são manuais (PUT da etapa 4) ou da etapa 3b (D28).
/// </summary>
public static class CalculadoraImr
{
    /// <summary>Indicadores calculados pelo sistema nesta etapa, na ordem do modelo oficial.</summary>
    public static readonly IReadOnlyList<IndicadorImr> Automaticos =
    [
        IndicadorImr.Cobertura, IndicadorImr.GestaoJornada, IndicadorImr.ControlePonto, IndicadorImr.QualificacaoTecnica,
    ];

    public static IndicadorImr? Indicador(RegraId regra) => regra switch
    {
        RegraId.R01 => IndicadorImr.Cobertura,
        RegraId.R11 => IndicadorImr.GestaoJornada,
        RegraId.R13 or RegraId.R14 => IndicadorImr.ControlePonto,
        RegraId.R07 => IndicadorImr.QualificacaoTecnica,
        _ => null,
    };

    /// <summary>Q30: indicadores que só pontuam com a pendência <c>Mantida</c>.</summary>
    public static bool SoComMantida(IndicadorImr indicador) => indicador == IndicadorImr.GestaoJornada;

    public static bool Conta(StatusPendencia status) =>
        status is StatusPendencia.Aberta or StatusPendencia.Respondida or StatusPendencia.Mantida;

    /// <summary>Pontos por ocorrência de uma regra (vai em <c>Pendencia.PontosImr</c>); null se a regra não gera IMR.</summary>
    public static int? PontosDaRegra(RegraId regra, IReadOnlyDictionary<IndicadorImr, int> pontos) =>
        Indicador(regra) is { } indicador ? pontos.GetValueOrDefault(indicador) : null;

    /// <summary>Um item por indicador automático, mesmo com zero ocorrências (a T08 mostra a tabela inteira).</summary>
    public static IReadOnlyList<ItemImrCalculado> ItensAutomaticos(
        IEnumerable<PendenciaImr> pendencias, IReadOnlyDictionary<IndicadorImr, int> pontos)
    {
        var validas = pendencias
            .Where(p => p.Severidade == Severidade.Pendencia && Conta(p.Status) && Indicador(p.Regra) is not null)
            .ToList();

        return Automaticos.Select(indicador =>
        {
            var doIndicador = validas.Where(p => Indicador(p.Regra) == indicador).OrderBy(p => p.Id).ToList();
            var contam = SoComMantida(indicador) ? doIndicador.Where(p => p.Status == StatusPendencia.Mantida).ToList() : doIndicador;
            var possiveis = SoComMantida(indicador) ? doIndicador.Where(p => p.Status != StatusPendencia.Mantida).ToList() : new List<PendenciaImr>();
            return new ItemImrCalculado(
                indicador, pontos.GetValueOrDefault(indicador), Contar(indicador, contam), OrigemItemImr.Automatico,
                doIndicador.Select(p => p.Id).ToList(), OcorrenciasPossiveis: Contar(indicador, possiveis));
        }).ToList();
    }

    /// <summary>Cobertura conta por dia (uma R01 por dia); os demais, por colaborador.</summary>
    private static int Contar(IndicadorImr indicador, List<PendenciaImr> pendencias) =>
        indicador == IndicadorImr.Cobertura ? pendencias.Count : pendencias.Select(p => p.ColaboradorId ?? p.Id).Distinct().Count();

    /// <summary>C06: soma, faixa, percentual e valor do desconto (arredondado a 2 casas, AwayFromZero).</summary>
    public static ResultadoImr Calcular(IReadOnlyList<ItemImrCalculado> itens, IReadOnlyList<FaixaImr> faixas, decimal baseDesconto)
    {
        var total = itens.Sum(i => i.Subtotal);
        var ordenadas = faixas.OrderBy(f => f.De).ToList();
        var indice = ordenadas.FindIndex(f => total >= f.De && (f.Ate is null || total <= f.Ate));
        var percentual = indice >= 0 ? ordenadas[indice].DescontoPercentual : 0m;
        return new ResultadoImr(
            itens, total, itens.Sum(i => i.SubtotalPossivel), Math.Max(indice, 0), percentual, baseDesconto,
            CalculadoraMedicao.Arredondar(baseDesconto * percentual / 100m));
    }

    /// <summary>
    /// Base do desconto (Q18-bis, padrão provisório): com <c>imrSobreFaturaPosGlosa</c>, a fatura depois da glosa
    /// (total dos postos + VA); sem ele, o valor cheio dos postos + VA.
    /// </summary>
    public static decimal Base(IEnumerable<LinhaMedicao> linhas, bool sobreFaturaPosGlosa) =>
        linhas.Sum(l => (sobreFaturaPosGlosa ? l.TotalPosto : l.ValorPosto) + l.VaTotal);
}
