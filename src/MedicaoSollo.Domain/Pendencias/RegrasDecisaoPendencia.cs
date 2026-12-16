using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Pendencias;

/// <summary>
/// docs/02 3.8 e docs/04 4-G: o fluxo da pendência pela fiscalização. <c>Aberta</c> → (resposta da Sollo registrada pela
/// fiscalização) <c>Respondida</c> → decisão <c>Sanada</c>, <c>Mantida</c> ou <c>AceitaPelaFiscalizacao</c>
/// (justificativa obrigatória nas duas últimas); <c>reabrir</c> volta a <c>Aberta</c>, com justificativa. A decisão vale
/// também direto da <c>Aberta</c>. <c>ResolvidaPorReprocessamento</c> é do sistema: não se decide nem reabre.
/// </summary>
public static class RegrasDecisaoPendencia
{
    public const int TamanhoMaximoJustificativa = 2000;
    public const int TamanhoMaximoTitulo = 200;

    public static bool PodeResponder(StatusPendencia status) => status is StatusPendencia.Aberta or StatusPendencia.Respondida;

    public static bool PodeDecidir(StatusPendencia status) => status is StatusPendencia.Aberta or StatusPendencia.Respondida;

    public static bool PodeReabrir(StatusPendencia status) =>
        status is StatusPendencia.Sanada or StatusPendencia.Mantida or StatusPendencia.AceitaPelaFiscalizacao;

    /// <summary>"Sanada", "Mantida" ou "AceitaPelaFiscalizacao" (exatamente); outro texto = null.</summary>
    public static StatusPendencia? Decisao(string? texto) => texto?.Trim() switch
    {
        nameof(StatusPendencia.Sanada) => StatusPendencia.Sanada,
        nameof(StatusPendencia.Mantida) => StatusPendencia.Mantida,
        nameof(StatusPendencia.AceitaPelaFiscalizacao) => StatusPendencia.AceitaPelaFiscalizacao,
        _ => null,
    };

    public static bool ExigeJustificativa(StatusPendencia decisao) =>
        decisao is StatusPendencia.Mantida or StatusPendencia.AceitaPelaFiscalizacao;
}
