using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.PontoExcel;

/// <summary>docs/04 4-D: a classificação de um dia do Excel do ponto. Nenhuma delas vira falta sozinha.</summary>
public enum SituacaoDiaPonto
{
    Trabalhado,
    BatidaIncompleta,
    Folga,
    Ocorrencia,
    OcorrenciaNaoReconhecida,
    SemBatida,
    Futuro,
}

/// <summary>docs/04 4-D: como a tabela de traduções classifica o texto da <c>Carga</c>.</summary>
public enum TipoTraducaoPonto
{
    Folga,
    Falta,
    Atestado,
    Abono,
    Feriado,
    Outro,

    /// <summary>O texto não conta: o dia é classificado pelas batidas, como se a <c>Carga</c> fosse vazia.</summary>
    Ignorar,
}

/// <summary>
/// docs/04 4-D, "Classificação do dia" (regra pura), na ordem:
/// <list type="number">
/// <item><c>Carga</c> em texto com tradução: <c>Folga</c> → <see cref="SituacaoDiaPonto.Folga"/>; <c>Ignorar</c> → segue
/// para o passo 3; os outros tipos → <see cref="SituacaoDiaPonto.Ocorrencia"/>.</item>
/// <item><c>Carga</c> em texto sem tradução → <see cref="SituacaoDiaPonto.OcorrenciaNaoReconhecida"/>.</item>
/// <item>Com batida: pares completos → <see cref="SituacaoDiaPonto.Trabalhado"/>; senão
/// <see cref="SituacaoDiaPonto.BatidaIncompleta"/> (inclusive no dia da exportação, que só tem a entrada: é pendente,
/// não falta).</item>
/// <item>Sem batida e com <c>Observações</c> → <see cref="SituacaoDiaPonto.Ocorrencia"/>.</item>
/// <item>Sem batida, depois da <c>dataCorte</c> (ou sem <c>dataCorte</c>: o arquivo não tem batida nenhuma) →
/// <see cref="SituacaoDiaPonto.Futuro"/>; até ela → <see cref="SituacaoDiaPonto.SemBatida"/>.</item>
/// </list>
/// </summary>
public static class ClassificacaoDiaPonto
{
    public static SituacaoDiaPonto Classificar(
        DadosDiaPontoExcel dia, DateOnly? dataCorte, IReadOnlyDictionary<string, TipoTraducaoPonto> traducoes)
    {
        if (dia.CargaTexto is { } texto && TextoNormalizado.Normalizar(texto) is { Length: > 0 } chave)
        {
            if (!traducoes.TryGetValue(chave, out var tipo))
            {
                return SituacaoDiaPonto.OcorrenciaNaoReconhecida;
            }

            if (tipo == TipoTraducaoPonto.Folga)
            {
                return SituacaoDiaPonto.Folga;
            }

            if (tipo != TipoTraducaoPonto.Ignorar)
            {
                return SituacaoDiaPonto.Ocorrencia;
            }
        }

        if (dia.TemBatida)
        {
            return BatidasCompletas(dia) ? SituacaoDiaPonto.Trabalhado : SituacaoDiaPonto.BatidaIncompleta;
        }

        if (!string.IsNullOrWhiteSpace(dia.Observacao))
        {
            return SituacaoDiaPonto.Ocorrencia;
        }

        return dataCorte is { } corte && dia.Data <= corte ? SituacaoDiaPonto.SemBatida : SituacaoDiaPonto.Futuro;
    }

    /// <summary>Cada par (entrada, saída) tem as duas batidas ou nenhuma.</summary>
    public static bool BatidasCompletas(DadosDiaPontoExcel dia) =>
        (dia.Entrada1 is null) == (dia.Saida1 is null) && (dia.Entrada2 is null) == (dia.Saida2 is null)
        && (dia.Entrada3 is null) == (dia.Saida3 is null);

    /// <summary>A chave de comparação do texto: sem acento, maiúsculas, espaços colapsados.</summary>
    public static string ChaveTexto(string? texto) => TextoNormalizado.Normalizar(texto);

    /// <summary>O índice das traduções pela chave do texto.</summary>
    public static IReadOnlyDictionary<string, TipoTraducaoPonto> Indice(IEnumerable<TraducaoOcorrenciaPonto> traducoes) =>
        traducoes.ToDictionary(t => t.Chave, t => t.Tipo);
}
