using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>Cobertura conciliada entre as duas pontas do ponto (Cob.: × Sub.:). Etapa 2.</summary>
public sealed class Cobertura : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public DateOnly Data { get; set; }
    public Guid TitularId { get; set; }
    public Guid? SubstitutoId { get; set; }

    /// <summary>Nome do substituto como lido (pode vir truncado no "Cob.:").</summary>
    public string SubstitutoNomeLido { get; set; } = string.Empty;

    public TipoOcorrencia? Motivo { get; set; }
    public string? Posto { get; set; }
    public OrigemOcorrencia Origem { get; set; }
    public StatusConciliacaoCobertura Status { get; set; }

    /// <summary>Usado pela R18 (cobertura fora do prazo).</summary>
    public TimeOnly? PrimeiraBatidaSubstituto { get; set; }
}
