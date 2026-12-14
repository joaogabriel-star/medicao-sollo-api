using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.PontoExcel;

/// <summary>
/// docs/04 4-D: uma linha da tabela de traduções de ocorrência do contrato. O texto é comparado pela
/// <see cref="Chave"/> (sem acento, maiúsculas, espaços colapsados), única por contrato. O <c>PUT</c> substitui a lista
/// inteira (apaga e grava de novo). Seed único: "Folga Escala" → <see cref="TipoTraducaoPonto.Folga"/>.
/// </summary>
public sealed class TraducaoOcorrenciaPonto : EntidadeBase
{
    /// <summary>Limite do texto (validado no PUT; a coluna tem o mesmo tamanho).</summary>
    public const int TamanhoMaximoTexto = 200;

    public const string TextoSeed = "Folga Escala";

    private TraducaoOcorrenciaPonto()
    {
        // Usado pelo EF Core.
    }

    public TraducaoOcorrenciaPonto(Guid contratoId, string texto, TipoTraducaoPonto tipo)
    {
        ContratoId = contratoId;
        Texto = TextoNormalizado.LimparEspacos(texto);
        Chave = ClassificacaoDiaPonto.ChaveTexto(texto);
        Tipo = tipo;
    }

    public Guid ContratoId { get; private set; }

    /// <summary>Como o Admin escreveu (só sem espaços sobrando).</summary>
    public string Texto { get; private set; } = string.Empty;

    /// <summary>A forma de comparação do <see cref="Texto"/>.</summary>
    public string Chave { get; private set; } = string.Empty;

    public TipoTraducaoPonto Tipo { get; private set; }
}
