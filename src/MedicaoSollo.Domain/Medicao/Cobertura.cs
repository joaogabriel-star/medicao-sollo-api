using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>
/// Cobertura de um dia, conciliada entre as duas pontas do ponto (Cob.: no titular × Sub.: no substituto).
/// Recriada a cada processamento (docs/02 seção 3.6, passo 5).
/// </summary>
public sealed class Cobertura : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public DateOnly Data { get; set; }
    public Guid TitularId { get; set; }

    /// <summary>Nulo quando o substituto não foi identificado (ex.: sem cartão no PDF).</summary>
    public Guid? SubstitutoId { get; set; }

    /// <summary>Nome do substituto como lido (pode vir truncado no "Cob.:"). Fica no banco, nunca em log.</summary>
    public string SubstitutoNomeLido { get; set; } = string.Empty;

    public TipoOcorrencia? Motivo { get; set; }
    public string? Posto { get; set; }
    public OrigemOcorrencia Origem { get; set; }
    public StatusConciliacaoCobertura Status { get; set; }

    /// <summary>Era usado pela R18 (removida em 07/12). Continua no CoberturaDto por compatibilidade.</summary>
    public TimeOnly? PrimeiraBatidaSubstituto { get; set; }

    /// <summary>Conta em O (cobertura efetiva). Dispensa nunca conta (D5).</summary>
    public bool Efetiva { get; set; }

    /// <summary>O cartão do substituto tem batidas nesse dia.</summary>
    public bool SubstitutoComBatida { get; set; }

    public Guid? TitularDiaPontoId { get; set; }
    public Guid? SubstitutoDiaPontoId { get; set; }
}
