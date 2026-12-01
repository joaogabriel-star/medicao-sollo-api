namespace MedicaoSollo.Domain.Enums;

public enum StatusPendencia
{
    /// <summary>Gerada, aguardando a Sollo.</summary>
    Aberta,
    /// <summary>A Sollo respondeu, aguardando a fiscalização.</summary>
    Respondida,
    /// <summary>A fiscalização aceitou a resposta.</summary>
    Sanada,
    /// <summary>A fiscalização não aceitou; a glosa ou o IMR se aplicam.</summary>
    Mantida,
    /// <summary>Dispensada com justificativa (docs/01 seção 6.1).</summary>
    AceitaPelaFiscalizacao,
    /// <summary>Sumiu depois de a Sollo reenviar os arquivos corrigidos.</summary>
    ResolvidaPorReprocessamento,
}
