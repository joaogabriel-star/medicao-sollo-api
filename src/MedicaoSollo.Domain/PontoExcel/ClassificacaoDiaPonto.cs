using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.PontoExcel;

/// <summary>docs/04 4-D e 4-D bis: a classificação de um dia do Excel do ponto. Nenhuma delas vira falta sozinha.</summary>
public enum SituacaoDiaPonto
{
    Trabalhado,
    BatidaIncompleta,
    Folga,
    Ocorrencia,
    OcorrenciaNaoReconhecida,
    SemBatida,
    Futuro,

    /// <summary>4-D bis: sem batida e com a <c>Carga</c> vazia (o arquivo real tem 25 linhas assim, de 2 pessoas).</summary>
    SemJornada,
}

/// <summary>docs/04 4-D bis, regra 4: como a tabela de traduções classifica o texto da <c>Carga</c> ou das <c>Observações</c>.</summary>
public enum TipoTraducaoPonto
{
    Folga,
    Falta,
    Atestado,
    Comparecimento,
    Abono,
    Feriado,
    Compensacao,
    Outro,

    /// <summary>O texto não conta: o dia é classificado como se a célula (<c>Carga</c> ou <c>Observações</c>) fosse vazia.</summary>
    Ignorar,
}

/// <summary>A situação do dia e o tipo da ocorrência (só com <see cref="SituacaoDiaPonto.Ocorrencia"/>; 4-E).</summary>
public sealed record ClassificacaoDia(SituacaoDiaPonto Situacao, TipoTraducaoPonto? OcorrenciaTipo);

/// <summary>
/// docs/04 4-D bis, regras 3, 6 e 7 (regra pura). A tabela de traduções vale para a <c>Carga</c> em texto e para as
/// <c>Observações</c> (texto normalizado, igualdade exata). Na ordem:
/// <list type="number">
/// <item>(a) <c>Observações</c> traduzida (fora <c>Ignorar</c>) → <see cref="SituacaoDiaPonto.Ocorrencia"/>, mesmo com
/// batidas (comparecimento parcial) e qualquer que seja o tipo.</item>
/// <item>(b) <c>Observações</c> sem tradução, ou <c>Carga</c> em texto sem tradução →
/// <see cref="SituacaoDiaPonto.OcorrenciaNaoReconhecida"/>.</item>
/// <item><c>Carga</c> em texto traduzida para um tipo de ocorrência (nem <c>Folga</c> nem <c>Ignorar</c>) →
/// <see cref="SituacaoDiaPonto.Ocorrencia"/> (o arquivo real não tem; mantém a 4-D).</item>
/// <item>(c) Com batida → <see cref="SituacaoDiaPonto.Trabalhado"/>, também com "Folga Escala" (compensação trabalhada) e
/// com batidas parciais; <see cref="SituacaoDiaPonto.BatidaIncompleta"/> só com uma entrada sem a saída (ímpar, ou o
/// último par aberto) até a <c>dataCorte</c>.</item>
/// <item>(d) Sem batida: <c>Carga</c> traduzida como <c>Folga</c> → <see cref="SituacaoDiaPonto.Folga"/>; <c>Carga</c> em
/// horas igual a 0:00 → <see cref="SituacaoDiaPonto.Folga"/>; <c>Carga</c> vazia (ou texto <c>Ignorar</c>) →
/// <see cref="SituacaoDiaPonto.SemJornada"/>; <c>Carga</c> em horas → <see cref="SituacaoDiaPonto.SemBatida"/> até a
/// <c>dataCorte</c>, depois (ou sem <c>dataCorte</c>) <see cref="SituacaoDiaPonto.Futuro"/>.</item>
/// </list>
/// </summary>
public static class ClassificacaoDiaPonto
{
    public static SituacaoDiaPonto Classificar(
        DadosDiaPontoExcel dia, DateOnly? dataCorte, IReadOnlyDictionary<string, TipoTraducaoPonto> traducoes) =>
        ClassificarComTipo(dia, dataCorte, traducoes).Situacao;

    /// <summary>
    /// A situação e, quando ela é <see cref="SituacaoDiaPonto.Ocorrencia"/>, o tipo da tradução que a definiu (4-E, M3-b:
    /// o da observação ou, sem ela, o da <c>Carga</c>). Nas outras situações o tipo é null.
    /// </summary>
    public static ClassificacaoDia ClassificarComTipo(
        DadosDiaPontoExcel dia, DateOnly? dataCorte, IReadOnlyDictionary<string, TipoTraducaoPonto> traducoes)
    {
        var observacao = Traduzir(dia.Observacao, traducoes);
        var carga = Traduzir(dia.CargaTexto, traducoes);

        // (a) A ocorrência vem da observação traduzida.
        if (observacao is { Traduzido: true, Tipo: not TipoTraducaoPonto.Ignorar } doTexto)
        {
            return new ClassificacaoDia(SituacaoDiaPonto.Ocorrencia, doTexto.Tipo);
        }

        // (b) Texto sem tradução.
        if (observacao is { Traduzido: false } || carga is { Traduzido: false })
        {
            return new ClassificacaoDia(SituacaoDiaPonto.OcorrenciaNaoReconhecida, null);
        }

        if (carga is { Tipo: not (TipoTraducaoPonto.Folga or TipoTraducaoPonto.Ignorar) } daCarga)
        {
            return new ClassificacaoDia(SituacaoDiaPonto.Ocorrencia, daCarga.Tipo);
        }

        return new ClassificacaoDia(SemOcorrencia(dia, dataCorte, carga), null);
    }

    /// <summary>Os passos (c) e (d): o dia não tem ocorrência traduzida nem texto sem tradução.</summary>
    private static SituacaoDiaPonto SemOcorrencia(
        DadosDiaPontoExcel dia, DateOnly? dataCorte, (bool Traduzido, TipoTraducaoPonto? Tipo)? carga)
    {
        // (c) Com batida.
        if (dia.TemBatida)
        {
            return EntradaAberta(dia) && dataCorte is { } corte && dia.Data <= corte
                ? SituacaoDiaPonto.BatidaIncompleta
                : SituacaoDiaPonto.Trabalhado;
        }

        // (d) Sem batida.
        if (carga is { Tipo: TipoTraducaoPonto.Folga } || dia.CargaMinutos == 0)
        {
            return SituacaoDiaPonto.Folga;
        }

        if (dia.CargaMinutos is null)
        {
            return SituacaoDiaPonto.SemJornada;
        }

        return dataCorte is { } limite && dia.Data <= limite ? SituacaoDiaPonto.SemBatida : SituacaoDiaPonto.Futuro;
    }

    /// <summary>
    /// 4-D bis, regra 7: há uma entrada sem a saída correspondente. Olha só as batidas preenchidas, na ordem
    /// (entrada1, saída1, entrada2, saída2, entrada3, saída3): número ímpar, ou a última é uma entrada. "Só entrada1 e
    /// saída2" (sem intervalo) não é aberta.
    /// </summary>
    public static bool EntradaAberta(DadosDiaPontoExcel dia)
    {
        var preenchidas = dia.Batidas.Select((b, i) => (b, i)).Where(x => x.b is not null).Select(x => x.i).ToList();
        return preenchidas.Count % 2 == 1 || (preenchidas.Count > 0 && preenchidas[^1] % 2 == 0);
    }

    /// <summary>
    /// Os textos brutos do dia (<c>Carga</c> em texto e <c>Observações</c>) que a tabela não traduz: são as
    /// "ocorrências não reconhecidas" que o Admin precisa classificar, qualquer que seja a situação do dia.
    /// </summary>
    public static IEnumerable<string> TextosSemTraducao(DadosDiaPontoExcel dia, IReadOnlyDictionary<string, TipoTraducaoPonto> traducoes) =>
        TextosSemTraducao(dia.CargaTexto, dia.Observacao, traducoes);

    /// <inheritdoc cref="TextosSemTraducao(DadosDiaPontoExcel, IReadOnlyDictionary{string, TipoTraducaoPonto})"/>
    public static IEnumerable<string> TextosSemTraducao(
        string? cargaTexto, string? observacao, IReadOnlyDictionary<string, TipoTraducaoPonto> traducoes)
    {
        if (Traduzir(cargaTexto, traducoes) is { Traduzido: false })
        {
            yield return cargaTexto!;
        }

        if (Traduzir(observacao, traducoes) is { Traduzido: false })
        {
            yield return observacao!;
        }
    }

    /// <summary>A chave de comparação do texto: sem acento, maiúsculas, espaços colapsados.</summary>
    public static string ChaveTexto(string? texto) => TextoNormalizado.Normalizar(texto);

    /// <summary>O índice das traduções pela chave do texto.</summary>
    public static IReadOnlyDictionary<string, TipoTraducaoPonto> Indice(IEnumerable<TraducaoOcorrenciaPonto> traducoes) =>
        traducoes.ToDictionary(t => t.Chave, t => t.Tipo);

    /// <summary>null = célula sem texto; senão, se a tabela traduz e o tipo.</summary>
    private static (bool Traduzido, TipoTraducaoPonto? Tipo)? Traduzir(
        string? texto, IReadOnlyDictionary<string, TipoTraducaoPonto> traducoes)
    {
        var chave = ChaveTexto(texto);
        if (chave.Length == 0)
        {
            return null;
        }

        return traducoes.TryGetValue(chave, out var tipo) ? (true, tipo) : (false, null);
    }
}
