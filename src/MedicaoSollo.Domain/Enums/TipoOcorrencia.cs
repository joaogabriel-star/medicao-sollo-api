namespace MedicaoSollo.Domain.Enums;

/// <summary>Tipos de ocorrência (docs/01 seção 5.1), tirados dos valores reais do ponto.</summary>
public enum TipoOcorrencia
{
    AtestadoMedico,
    AtestadoComparecimento,
    AtestadoAcompanhamento,
    DeclaracaoComparecimento,
    AtestadoObito,
    FaltaJustificada,
    FaltaInjustificada,
    AfastamentoInss,
    LicencaMaternidade,
    LicencaCasamento,
    Ferias,
    Suspensao,
    Abono,
    AbonoSemCompensacao,
    Compensacao,
    TrabalhoExterno,
    Desligamento,
    RessalvaJudicial,

    /// <summary>Comparecimento ao Departamento Pessoal: meio período, sem documento exigido (D27, Conferidor).</summary>
    ComparecimentoDp,

    /// <summary>Doação de sangue: ausência justificada com declaração (07/12, Conferidor).</summary>
    DoacaoSangue,

    /// <summary>Justiça Eleitoral (TSE), júri, audiência ou intimação: ausência justificada com declaração (07/12).</summary>
    ConvocacaoOficial,
}
