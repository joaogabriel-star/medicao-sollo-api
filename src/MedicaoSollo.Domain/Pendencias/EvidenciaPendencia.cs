namespace MedicaoSollo.Domain.Pendencias;

/// <summary>
/// Onde ver o problema (docs/02 seção 3.8, v0.8): arquivo, página e uma descrição curta, como "Cartão de ponto, dia 14/11".
/// A descrição nunca traz nome nem CPF. Guardada em jsonb dentro da pendência.
/// </summary>
public sealed class EvidenciaPendencia
{
    public Guid ArquivoId { get; set; }
    public int Pagina { get; set; }
    public string Descricao { get; set; } = string.Empty;
}
