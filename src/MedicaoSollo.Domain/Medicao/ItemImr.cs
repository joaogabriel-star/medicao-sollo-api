using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>Item do IMR de uma competência (Anexo IV). Etapa 5.</summary>
public sealed class ItemImr : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public IndicadorImr Indicador { get; set; }
    public int PontosPorOcorrencia { get; set; }
    public int Ocorrencias { get; set; }

    /// <summary>Q30 (08/12): pendências ainda não decididas que só contam se mantidas. Fora do subtotal e da faixa.</summary>
    public int OcorrenciasPossiveis { get; set; }
    public OrigemItemImr Origem { get; set; }
    public string? Observacao { get; set; }
    public List<Guid> PendenciaIds { get; set; } = new();

    public int Subtotal => PontosPorOcorrencia * Ocorrencias;
}
