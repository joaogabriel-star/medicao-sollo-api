using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Pendencias;

/// <summary>Pendência ou aviso gerado por uma regra, ou criado à mão. Etapas 3 e 4.</summary>
public sealed class Pendencia : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public RegraId Regra { get; set; }
    public Severidade Severidade { get; set; }
    public StatusPendencia Status { get; set; } = StatusPendencia.Aberta;
    public Guid? ColaboradorId { get; set; }

    /// <summary>Dias afetados, ordenados.</summary>
    public List<DateOnly> Datas { get; set; } = new();

    public string Titulo { get; set; } = string.Empty;
    public string Texto { get; set; } = string.Empty;

    /// <summary>Seção do ofício (1 a 4), na estrutura do Ofício 33.</summary>
    public int SecaoOficio { get; set; }

    public int? PontosImr { get; set; }
    public IndicadorImr? IndicadorImr { get; set; }
    public decimal? GlosaSugerida { get; set; }

    /// <summary>"Ciente" do fiscal (D13).</summary>
    public Guid? CienteFiscalPorId { get; set; }
    public DateTimeOffset? CienteFiscalEm { get; set; }

    /// <summary>
    /// Identidade da pendência automática: (regra, colaborador, datas ordenadas), dentro da competência.
    /// Nula nas pendências manuais, que o reprocessamento nunca altera.
    /// </summary>
    public string? ChaveIdentidade { get; set; }

    public DateTimeOffset CriadaEm { get; set; }
    public DateTimeOffset AtualizadaEm { get; set; }

    public List<PendenciaInteracao> Interacoes { get; set; } = new();
}
