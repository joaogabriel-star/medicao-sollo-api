using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>
/// Linha da medição de um colaborador na competência (docs/01 seções 7 e 10).
/// Todos os campos são calculados pelo sistema (C01–C05) na etapa 3. Dinheiro sempre decimal.
/// Atualizada no lugar a cada processamento, pela chave (competência, colaborador): o id fica estável para o
/// AjusteManual da etapa 4.
/// </summary>
public sealed class LinhaMedicao : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public Guid ColaboradorId { get; set; }
    public Guid CargoId { get; set; }

    /// <summary>Número da linha no Excel da Sollo (comparador do passo 8 e ofício). Sem nome.</summary>
    public int LinhaPlanilha { get; set; }

    /// <summary>Dias pagos pela conta do ponto: vínculo com o posto ocupado ou coberto (Conferidor, verificação 2).</summary>
    public decimal DiasPagosPonto { get; set; }

    /// <summary>Dias pagos pela conta da medição da Sollo: K − L + O como vieram.</summary>
    public decimal DiasPagosMedicao { get; set; }

    /// <summary>L e O como vieram na planilha (R09, R19 e a proposta de correção).</summary>
    public decimal? FaltaDiasSollo { get; set; }
    public decimal? CoberturaDiasSollo { get; set; }

    /// <summary>Q27.3: dias de licença no mês. Só registro na 3a; o efeito (folha e VA) é da 3b.</summary>
    public int LicencaDias { get; set; }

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
