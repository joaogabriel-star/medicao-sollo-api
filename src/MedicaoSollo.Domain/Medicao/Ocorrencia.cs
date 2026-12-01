using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>Ocorrência de um colaborador (aba Ocorrências, ponto ou manual). Etapas 2 e 3.</summary>
public sealed class Ocorrencia : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public Guid ColaboradorId { get; set; }
    public DateOnly DataInicio { get; set; }
    public DateOnly DataFim { get; set; }
    public TipoOcorrencia Tipo { get; set; }

    /// <summary>1 = dia inteiro; 0,5 = meio período.</summary>
    public decimal Fracao { get; set; } = 1m;

    public int Horas { get; set; }
    public int Minutos { get; set; }
    public Tratamento Tratamento { get; set; }
    public Guid? SubstitutoId { get; set; }
    public Guid? AnexoId { get; set; }
    public OrigemOcorrencia Origem { get; set; }

    /// <summary>Local na fonte (ex.: "Ocorrências!E12" ou "Ponto pág. 42").</summary>
    public string? LocalOrigem { get; set; }
}
