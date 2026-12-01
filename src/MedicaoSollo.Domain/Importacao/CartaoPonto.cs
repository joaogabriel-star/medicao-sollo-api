using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Importacao;

/// <summary>Cartão de ponto lido do PDF (docs/01 seção 5.2). Etapa 2.</summary>
public sealed class CartaoPonto : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public Guid ArquivoId { get; set; }

    /// <summary>Nulo se o CPF do cartão não casou com nenhum colaborador (vira R14).</summary>
    public Guid? ColaboradorId { get; set; }

    public int PaginaPdf { get; set; }
    public LayoutCartao Layout { get; set; }

    // Cabeçalho, como lido (usado na R16, divergência cadastral).
    public string? NomeLido { get; set; }
    public string? MatriculaLida { get; set; }
    public string? CargoLido { get; set; }
    public string? CpfLido { get; set; }
    public DateOnly? AdmissaoLida { get; set; }
    public string? Lotacao { get; set; }
    public string? Jornada { get; set; }

    /// <summary>Tem a linha "Arquivo assinado digitalmente por …" (D1, R13).</summary>
    public bool Assinado { get; set; }

    // Rodapé.
    public int? DiasTrabalhados { get; set; }
    public int? SaldoMesMinutos { get; set; }
    public int? Faltas { get; set; }
    public int? FaltasInjustificadas { get; set; }
    public int? FaltasJustificadas { get; set; }

    public List<DiaPonto> Dias { get; set; } = new();
}
