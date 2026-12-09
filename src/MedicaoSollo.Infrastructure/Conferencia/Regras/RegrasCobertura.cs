using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R05, R06 e R21 (P, seção 2), uma pendência por dia (Q4), a partir dos achados do <see cref="ConciliadorCoberturas"/>.
/// R05 e R06 ficam com o TITULAR (quem foi coberto); R21, com quem cobriu em dobro.
/// Evidências (v0.8): R05 e R06, o cartão do titular e o de quem cobriu (se houver); R21, os dois cartões.
/// </summary>
public static class RegrasCobertura
{
    public const string TituloR05 = "Cobertura sem registro no ponto";
    public const string TituloR06 = "Divergência de cobertura";
    public const string TituloR21 = "Cobertura em dobro";
    public const string CartaoCoberto = "Cartão de ponto do colaborador coberto";

    public static IEnumerable<PendenciaGerada> Gerar(IEnumerable<AchadoCobertura> achados, IndiceCartoes? cartoes = null) =>
        achados.OrderBy(a => a.Data).Select(a => Converter(a, cartoes ?? IndiceCartoes.Vazio));

    private static PendenciaGerada Converter(AchadoCobertura a, IndiceCartoes cartoes)
    {
        var dia = TextoPendencia.Data(a.Data);
        return a.Motivo switch
        {
            MotivoAchadoCobertura.SubstitutoSemCartao => R05(a, cartoes,
                $"Cobertura registrada no ponto do titular em {dia}, sem o cartão de ponto de quem cobriu."),
            MotivoAchadoCobertura.SubstitutoSemBatida => R05(a, cartoes,
                $"Cobertura registrada no ponto do titular em {dia}, sem marcação de ponto de quem cobriu no dia."),
            MotivoAchadoCobertura.SemSubNoSubstituto => R05(a, cartoes,
                $"Cobertura registrada no ponto do titular em {dia}, sem o registro \"Sub.:\" correspondente no cartão de quem cobriu."),
            MotivoAchadoCobertura.PessoaDiferente => new PendenciaGerada(
                RegraId.R06, null, Severidade.Pendencia, a.TitularId, [a.Data], TituloR06,
                $"Em {dia}, o \"Cob.:\" do titular e o \"Sub.:\" de quem cobriu apontam pessoas diferentes.",
                Paginas: TitularESubstituto(a, cartoes)),
            MotivoAchadoCobertura.CoberturaEmDobro => new PendenciaGerada(
                RegraId.R21, null, Severidade.Pendencia, a.SubstitutoId, [a.Data], TituloR21,
                $"Em {dia}, o colaborador aparece cobrindo outro posto e também trabalhou no próprio posto.",
                Paginas: [
                    .. Cartao(cartoes, a.SubstitutoId, a.Data, IndiceCartoes.Cartao, a.Pagina), // no R21, a página do achado é a de quem cobriu
                    .. Cartao(cartoes, a.TitularId, a.Data, CartaoCoberto, null),
                ]),
            _ => throw new ArgumentOutOfRangeException(nameof(a), a.Motivo, "Motivo de achado sem regra."),
        };
    }

    private static PendenciaGerada R05(AchadoCobertura a, IndiceCartoes cartoes, string texto) =>
        new(RegraId.R05, null, Severidade.Pendencia, a.TitularId, [a.Data], TituloR05, texto,
            Paginas: TitularESubstituto(a, cartoes));

    private static List<PaginaEvidencia> TitularESubstituto(AchadoCobertura a, IndiceCartoes cartoes) =>
    [
        .. Cartao(cartoes, a.TitularId, a.Data, IndiceCartoes.CartaoTitular, a.Pagina), // no R05/R06, a do titular
        .. Cartao(cartoes, a.SubstitutoId, a.Data, IndiceCartoes.CartaoQuemCobriu, null),
    ];

    /// <summary>Cartão pelo índice; fora dele, a página que o conciliador guardou no achado (quando é desse colaborador).</summary>
    private static IReadOnlyList<PaginaEvidencia> Cartao(IndiceCartoes cartoes, Guid? colaboradorId, DateOnly data, string rotulo, int? paginaDoAchado)
    {
        var doIndice = cartoes.Evidencias(colaboradorId, [data], rotulo);
        return doIndice.Count > 0 || paginaDoAchado is null
            ? doIndice
            : [new PaginaEvidencia(paginaDoAchado.Value, IndiceCartoes.Descrever(rotulo, [data]))];
    }
}
