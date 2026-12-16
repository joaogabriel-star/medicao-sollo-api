namespace MedicaoSollo.Domain.Enums;

/// <summary>
/// Regras do motor (docs/01 seção 6; enum da docs/02 seção 2). "Manual" = pendência criada à mão.
/// R18 foi removida, mas continua no enum para não quebrar dados. R19: cálculo da planilha divergente;
/// R20: possível desvio de função; R21: cobertura em dobro (Conferidor, D27); R30 (v0.8): registro de ponto
/// inconsistente (aviso). R22 a R29 ficam reservadas para a etapa 3b.
/// <para>
/// docs/04 4-G (bloco final, 16/12): as origens das pendências do fluxo novo (conferência do ponto × registros de
/// ausência), depois de <see cref="Manual"/>. Ver <see cref="RegrasFluxoMensal"/>.
/// </para>
/// </summary>
public enum RegraId
{
    R01, R02, R03, R04, R05, R06, R07, R08, R09,
    R10, R11, R12, R13, R14, R15, R16, R17, R18,
    R19, R20, R21,
    R30,
    Manual,

    /// <summary>O ponto tem ocorrência (atestado, comparecimento, abono) sem registro de ausência. Seção 2.</summary>
    OcorrenciaSemRegistro,

    /// <summary>Registro de ausência devolvido à preposta e ainda não corrigido. Seção 2.</summary>
    RegistroDevolvido,

    /// <summary>Registro com cobertura sem o ponto de quem cobriu. Seção 2.</summary>
    PontoCoberturaPendente,

    /// <summary>Dia confirmado com a glosa <c>FALTA_SEM_JUSTIFICATIVA</c>. Seção 3.</summary>
    FaltaSemJustificativa,

    /// <summary>Dia confirmado com a glosa <c>ATESTADO_MEDICO</c> (sem cobertura, com ou sem dispensa). Seção 3.</summary>
    AtestadoMedico,

    /// <summary>Dia confirmado com a glosa <c>DOIS_COMPARECIMENTOS</c>. Seção 3.</summary>
    DoisComparecimentos,

    /// <summary>Anotação da fiscalização marcada "para o ofício" na decisão do dia. Seção da origem do dia; sem origem, 2.</summary>
    AnotacaoConferencia,
}

/// <summary>As regras do fluxo novo (docs/04 4-G). O ofício, o relatório e o painel só olham estas e as manuais.</summary>
public static class RegrasFluxoMensal
{
    public static readonly IReadOnlyList<RegraId> Automaticas =
    [
        RegraId.OcorrenciaSemRegistro, RegraId.RegistroDevolvido, RegraId.PontoCoberturaPendente,
        RegraId.FaltaSemJustificativa, RegraId.AtestadoMedico, RegraId.DoisComparecimentos, RegraId.AnotacaoConferencia,
    ];

    public static bool Automatica(RegraId regra) => regra >= RegraId.OcorrenciaSemRegistro;
}
