namespace MedicaoSollo.Domain.Enums;

/// <summary>Ciclo de vida da competência (docs/01 seção 4; docs/02 seção 3.4).</summary>
public enum StatusCompetencia
{
    Rascunho,
    Enviada,
    EmConferencia,
    EmSaneamento,
    Respondida,
    Fechada,
    NfAutorizada,
    NfRecebida,
    EncaminhadaSei,
}
