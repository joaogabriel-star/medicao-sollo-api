using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Pendencias;

/// <summary>Mensagem da "conversa" de uma pendência. Etapa 4.</summary>
public sealed class PendenciaInteracao : EntidadeBase
{
    /// <summary>Tamanho máximo da origem da resposta da Sollo (ex.: "Ofício 12/2026", "E-mail").</summary>
    public const int TamanhoMaximoOrigem = 100;

    /// <summary>Tamanho máximo do texto (a coluna tem 4.000).</summary>
    public const int TamanhoMaximoTexto = 4000;

    public Guid PendenciaId { get; set; }
    public Guid AutorId { get; set; }
    public Perfil Perfil { get; set; }
    public string Texto { get; set; } = string.Empty;
    public List<Guid> AnexoIds { get; set; } = new();
    public DateTimeOffset Em { get; set; }

    /// <summary>docs/04 4-G: o que a interação registra. As antigas são <see cref="TipoInteracaoPendencia.Mensagem"/>.</summary>
    public TipoInteracaoPendencia Tipo { get; set; } = TipoInteracaoPendencia.Mensagem;

    /// <summary>Só na <see cref="TipoInteracaoPendencia.RespostaSollo"/>: a data em que a resposta chegou.</summary>
    public DateOnly? RecebidaEm { get; set; }

    /// <summary>Só na <see cref="TipoInteracaoPendencia.RespostaSollo"/>: por onde chegou (texto curto, opcional).</summary>
    public string? Origem { get; set; }
}

/// <summary>
/// docs/04 4-G: a Sollo não tem acesso no fluxo novo; a fiscalização registra a resposta dela. Decisões e reaberturas
/// também ficam na conversa, com a justificativa no texto.
/// </summary>
public enum TipoInteracaoPendencia
{
    Mensagem,
    RespostaSollo,
    Decisao,
    Reabertura,
}
