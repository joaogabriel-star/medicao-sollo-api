using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Importacao;

/// <summary>Um dia do cartão de ponto. Horas guardadas em minutos inteiros. Etapa 2.</summary>
public sealed class DiaPonto : EntidadeBase
{
    public Guid CartaoPontoId { get; set; }
    public DateOnly Data { get; set; }
    public string DiaSemana { get; set; } = string.Empty;

    /// <summary>Posto do dia. Para o ferista que cobre alguém, é o posto do titular.</summary>
    public string? Posto { get; set; }

    public int? CargaMinutos { get; set; }

    /// <summary>Até 4 batidas, com a flag "*" de ajuste.</summary>
    public List<BatidaPonto> Batidas { get; set; } = new();

    // Colunas do layout estendido: Carga, (-), (+), H.E., B.H. e B.Saldo.
    public int? SaldoNegativoMinutos { get; set; }
    public int? SaldoPositivoMinutos { get; set; }
    public int? HoraExtraMinutos { get; set; }
    public int? BancoHorasMinutos { get; set; }
    public int? BancoSaldoMinutos { get; set; }

    /// <summary>Texto exatamente como no PDF.</summary>
    public string? ObservacaoBruta { get; set; }

    public TipoDiaPonto TipoDia { get; set; }

    /// <summary>Preenchido quando <see cref="TipoDia"/> é Ocorrencia.</summary>
    public TipoOcorrencia? TipoOcorrencia { get; set; }

    /// <summary>"Cob.:" (no titular, nome truncado) ou "Sub.:" (no ferista, nome completo).</summary>
    public TipoCoberturaPonto? CoberturaTipo { get; set; }
    public string? CoberturaNomeLido { get; set; }
    public Guid? CoberturaColaboradorId { get; set; }
}

/// <summary>Batida de ponto. Value object guardado em jsonb dentro do DiaPonto.</summary>
public sealed class BatidaPonto
{
    public TimeOnly Hora { get; set; }

    /// <summary>A batida tem a marca "*" de ajuste.</summary>
    public bool Ajustada { get; set; }
}
