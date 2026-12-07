namespace MedicaoSollo.Domain.Pendencias;

/// <summary>
/// Dados estruturados de uma pendência automática, guardados em jsonb e fora do PendenciaDto.
/// Servem às saídas (etapa 5), ao comparador do passo 8 e a quem decide (etapa 4). Nunca têm nome nem CPF.
/// </summary>
public sealed class DadosPendencia
{
    /// <summary>R09: conta da medição (K − L + O da Sollo) e conta do ponto.</summary>
    public decimal? DiasPagosMedicao { get; set; }
    public decimal? DiasPagosPonto { get; set; }

    /// <summary>R09: correção proposta (primeiro tira a cobertura não comprovada, depois aumenta a falta).</summary>
    public PropostaCorrecao? Proposta { get; set; }

    /// <summary>R19: colunas em que o cálculo da Sollo difere do nosso.</summary>
    public List<DivergenciaValor> Divergencias { get; set; } = new();
}

/// <summary>Valores propostos para a linha da medição. Nulo = sem mudança nesse campo.</summary>
public sealed class PropostaCorrecao
{
    public decimal? CoberturaDias { get; set; }
    public decimal? FaltaDias { get; set; }
}

/// <summary>Uma coluna divergente (R19): campo, valor da planilha e valor recalculado.</summary>
public sealed class DivergenciaValor
{
    public string Campo { get; set; } = string.Empty;
    public decimal? ValorSollo { get; set; }
    public decimal ValorSistema { get; set; }
}
