namespace MedicaoSollo.Domain.Enums;

/// <summary>Vínculo de uma linha da planilha ou de uma página anexa com um colaborador (docs/02 v0.7, seção 2).</summary>
public enum StatusVinculo
{
    /// <summary>Automático (nome ou nome alternativo idêntico) ou confirmado pela fiscalização.</summary>
    Confirmado,

    /// <summary>Há um candidato provável; aguarda confirmação.</summary>
    Sugerido,

    /// <summary>Nenhum candidato; a fiscalização escolhe.</summary>
    SemSugestao,

    /// <summary>Só páginas anexas: a página não é documento de colaborador (capa, folha em branco).</summary>
    Descartado,
}
