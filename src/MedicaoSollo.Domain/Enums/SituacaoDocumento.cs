namespace MedicaoSollo.Domain.Enums;

/// <summary>v0.8 (docs/02 seção 2): situação de um dia que exige documento (atestado, declaração, e-mail).</summary>
public enum SituacaoDocumento
{
    /// <summary>Há anexo ou página CONFIRMADA ligada ao dia.</summary>
    Comprovado,

    /// <summary>Há página sugerida, ainda não confirmada.</summary>
    Sugerido,

    /// <summary>Nada encontrado (vira R08, R02 ou R04).</summary>
    SemDocumento,

    /// <summary>O tipo de ocorrência não exige documento.</summary>
    NaoExige,
}
