namespace MedicaoSollo.Domain.Enums;

/// <summary>
/// Indicadores do IMR, na ordem do modelo oficial do CA 22/2025 (D29; docs/02 seção 2).
/// Gravados como texto: a ordem aqui não afeta o banco.
/// </summary>
public enum IndicadorImr
{
    Cobertura,
    Cracha,
    GestaoJornada,
    DocumentacaoTrabalhista,
    AtrasoVerbas,
    ExposicaoInformacao,
    DocumentacaoNaoApresentada,
    ControlePonto,
    PoliticaAssedio,
    ReservaVagas,
    QualificacaoTecnica,
    Lgpd,
}
