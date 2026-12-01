using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>
/// Ajuste manual justificado de um valor calculado (docs/01 seção 6.1). Etapa 4.
/// Nunca é apagado: a reversão é um novo registro.
/// </summary>
public sealed class AjusteManual : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public Guid LinhaMedicaoId { get; set; }
    public CampoAjustavel Campo { get; set; }
    public decimal ValorCalculado { get; set; }
    public decimal ValorAjustado { get; set; }

    /// <summary>Obrigatória.</summary>
    public string Justificativa { get; set; } = string.Empty;

    public Guid AutorId { get; set; }
    public DateTimeOffset Em { get; set; }
    public bool Revertido { get; set; }

    /// <summary>Preenchido no registro de reversão: aponta para o ajuste revertido.</summary>
    public Guid? ReverteAjusteId { get; set; }

    /// <summary>O valor calculado mudou depois de um reprocessamento.</summary>
    public bool RequerRevisao { get; set; }
}
