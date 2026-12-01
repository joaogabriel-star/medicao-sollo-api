using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>
/// Linha da medição de um colaborador na competência (docs/01 seções 7 e 10).
/// Todos os campos são calculados pelo sistema (C01–C05) na etapa 3. Dinheiro sempre decimal.
/// </summary>
public sealed class LinhaMedicao : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public Guid ColaboradorId { get; set; }
    public Guid CargoId { get; set; }

    /// <summary>E: valor do posto vigente.</summary>
    public decimal ValorPosto { get; set; }

    /// <summary>F: remuneração do cargo.</summary>
    public decimal Remuneracao { get; set; }

    /// <summary>K: dias faturados (proporcional a admissão e demissão).</summary>
    public decimal DiasFaturados { get; set; }

    /// <summary>L: faltas em dias.</summary>
    public decimal FaltaDias { get; set; }

    /// <summary>M: faltas em horas.</summary>
    public int FaltaHoras { get; set; }

    /// <summary>N: faltas em minutos.</summary>
    public int FaltaMinutos { get; set; }

    /// <summary>O: dias de cobertura efetiva (dispensa não conta, D5).</summary>
    public decimal CoberturaDias { get; set; }

    /// <summary>P: total do posto (C01).</summary>
    public decimal TotalPosto { get; set; }

    /// <summary>E − P (C02).</summary>
    public decimal Glosa { get; set; }

    public bool OptanteVt { get; set; }

    /// <summary>V: VT.</summary>
    public decimal VtValor { get; set; }

    public decimal VaDia { get; set; }
    public int VaDias { get; set; }

    /// <summary>C03.</summary>
    public decimal VaTotal { get; set; }

    /// <summary>Y: salário bruto proporcional (C04).</summary>
    public decimal SalarioBruto { get; set; }

    // Provisões (C05), colunas seguintes da planilha (até AD).
    public decimal ProvisaoDecimoTerceiro { get; set; }
    public decimal ProvisaoFerias { get; set; }
    public decimal ProvisaoFgtsRescisao { get; set; }
    public decimal ProvisaoGrupoA { get; set; }
    public decimal ProvisaoTotal { get; set; }

    public DateTimeOffset CalculadaEm { get; set; }
}
