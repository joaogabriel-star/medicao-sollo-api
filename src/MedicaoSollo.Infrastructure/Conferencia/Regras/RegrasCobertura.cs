using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R05, R06 e R21 (P, seção 2), uma pendência por dia (Q4), a partir dos achados do <see cref="ConciliadorCoberturas"/>.
/// R05 e R06 ficam com o TITULAR (quem foi coberto); R21, com quem cobriu em dobro.
/// </summary>
public static class RegrasCobertura
{
    public const string TituloR05 = "Cobertura sem registro no ponto";
    public const string TituloR06 = "Divergência de cobertura";
    public const string TituloR21 = "Cobertura em dobro";

    public static IEnumerable<PendenciaGerada> Gerar(IEnumerable<AchadoCobertura> achados) =>
        achados.OrderBy(a => a.Data).Select(Converter);

    private static PendenciaGerada Converter(AchadoCobertura a)
    {
        var dia = TextoPendencia.Data(a.Data);
        return a.Motivo switch
        {
            MotivoAchadoCobertura.SubstitutoSemCartao => R05(a,
                $"Cobertura registrada no ponto do titular em {dia}, sem o cartão de ponto de quem cobriu."),
            MotivoAchadoCobertura.SubstitutoSemBatida => R05(a,
                $"Cobertura registrada no ponto do titular em {dia}, sem marcação de ponto de quem cobriu no dia."),
            MotivoAchadoCobertura.SemSubNoSubstituto => R05(a,
                $"Cobertura registrada no ponto do titular em {dia}, sem o registro \"Sub.:\" correspondente no cartão de quem cobriu."),
            MotivoAchadoCobertura.PessoaDiferente => new PendenciaGerada(
                RegraId.R06, null, Severidade.Pendencia, a.TitularId, [a.Data], TituloR06,
                $"Em {dia}, o \"Cob.:\" do titular e o \"Sub.:\" de quem cobriu apontam pessoas diferentes."),
            MotivoAchadoCobertura.CoberturaEmDobro => new PendenciaGerada(
                RegraId.R21, null, Severidade.Pendencia, a.SubstitutoId, [a.Data], TituloR21,
                $"Em {dia}, o colaborador aparece cobrindo outro posto e também trabalhou no próprio posto."),
            _ => throw new ArgumentOutOfRangeException(nameof(a), a.Motivo, "Motivo de achado sem regra."),
        };
    }

    private static PendenciaGerada R05(AchadoCobertura a, string texto) =>
        new(RegraId.R05, null, Severidade.Pendencia, a.TitularId, [a.Data], TituloR05, texto);
}
