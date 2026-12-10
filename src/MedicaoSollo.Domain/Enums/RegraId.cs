namespace MedicaoSollo.Domain.Enums;

/// <summary>
/// Regras do motor (docs/01 seção 6; enum da docs/02 seção 2). "Manual" = pendência criada à mão.
/// R18 foi removida, mas continua no enum para não quebrar dados. R19: cálculo da planilha divergente;
/// R20: possível desvio de função; R21: cobertura em dobro (Conferidor, D27); R30 (v0.8): registro de ponto
/// inconsistente (aviso). R22 a R29 ficam reservadas para a etapa 3b.
/// </summary>
public enum RegraId
{
    R01, R02, R03, R04, R05, R06, R07, R08, R09,
    R10, R11, R12, R13, R14, R15, R16, R17, R18,
    R19, R20, R21,
    R30,
    Manual,
}
