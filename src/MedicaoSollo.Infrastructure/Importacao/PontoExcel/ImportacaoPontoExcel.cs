using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>Códigos de <c>rejeitadas[].motivo</c> da importação do ponto (docs/04 4-D).</summary>
public static class MotivosRejeicaoPonto
{
    /// <summary>Do contrato: data fora do <c>mes</c> informado.</summary>
    public const string DataForaDoMes = "DATA_FORA_DO_MES";

    /// <summary>Do contrato: o mesmo colaborador e a mesma data de novo (vale a primeira linha).</summary>
    public const string DiaRepetido = "DIA_REPETIDO";

    /// <summary>Proposto no passo 0: <c>Competência</c> vazia ou que não é data.</summary>
    public const string DataInvalida = "DATA_INVALIDA";

    /// <summary>Proposto no passo 0: coluna de hora (fora a <c>Carga</c>) que não é hora. Nunca vira "sem batida" (D2).</summary>
    public const string HoraInvalida = "HORA_INVALIDA";
}

public sealed record NaoVinculadoPonto(string? Matricula, string? Nome);

public sealed record LinhaRejeitadaPonto(int Linha, string Motivo);

/// <param name="OcorrenciaTipo">4-E: o tipo da tradução, só com <see cref="SituacaoDiaPonto.Ocorrencia"/>.</param>
public sealed record DiaImportadoPonto(
    Guid ColaboradorId, DadosDiaPontoExcel Dados, SituacaoDiaPonto Situacao, TipoTraducaoPonto? OcorrenciaTipo = null);

/// <summary>Texto da <c>Carga</c> ou das <c>Observações</c> (o primeiro visto, bruto) e quantas vezes ele aparece.</summary>
public sealed record TextoCargaContado(string Texto, int Quantidade);

/// <param name="NaoReconhecidas">Textos da <c>Carga</c> e das <c>Observações</c> sem tradução nos dias aceitos
/// (<see cref="ClassificacaoDiaPonto.TextosSemTraducao"/>, 4-D bis).</param>
public sealed record ResultadoImportacaoPonto(
    IReadOnlyList<DiaImportadoPonto> Dias,
    IReadOnlyList<Guid> Colaboradores,
    DateOnly? DataCorte,
    IReadOnlyList<NaoVinculadoPonto> NaoVinculados,
    IReadOnlyList<LinhaRejeitadaPonto> Rejeitadas,
    IReadOnlyList<TextoCargaContado> NaoReconhecidas);

/// <summary>
/// docs/04 4-D: regra pura da importação. Por linha, na ordem do arquivo:
/// <list type="number">
/// <item>Vínculo: pela matrícula (atual ou antiga; só dígitos comparam sem os zeros à esquerda, porque a célula numérica
/// os perde; com menos de <see cref="TamanhoMinimoMatricula"/> caracteres, como "0" e "1", não vale); sem resultado
/// único, pelo nome normalizado (<see cref="Colaborador.TemNome"/>). Sem ninguém, ou com mais
/// de um candidato: <c>naoVinculados</c> (uma vez por matrícula + nome), e a linha não é gravada. Nunca cria colaborador.</item>
/// <item><c>DATA_INVALIDA</c> → <c>DATA_FORA_DO_MES</c> → <c>HORA_INVALIDA</c> → <c>DIA_REPETIDO</c> (vale a primeira).</item>
/// </list>
/// <c>dataCorte</c> = a maior data aceita com alguma batida (null sem nenhuma). <see cref="ResultadoImportacaoPonto.Colaboradores"/>
/// = vinculados com pelo menos um dia aceito: só os dias deles são substituídos na reimportação. Cada dia aceito sai
/// com a <c>situacao</c> (<see cref="ClassificacaoDiaPonto"/>, com essa <c>dataCorte</c> e as <paramref name="traducoes"/>;
/// sem traduções, todo texto da <c>Carga</c> e das <c>Observações</c> é não reconhecido).
/// </summary>
public static class ImportacaoPontoExcel
{
    public static ResultadoImportacaoPonto Aplicar(
        IReadOnlyList<LinhaPontoExcel> linhas,
        IReadOnlyCollection<Colaborador> colaboradores,
        MesCompetencia mes,
        IReadOnlyDictionary<string, TipoTraducaoPonto>? traducoes = null)
    {
        traducoes ??= new Dictionary<string, TipoTraducaoPonto>();
        var porMatricula = colaboradores
            .SelectMany(c => c.Matriculas.Select(m => (Chave: ChaveMatricula(m), Colaborador: c)))
            .Where(x => VinculaPelaMatricula(x.Chave))
            .GroupBy(x => x.Chave)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Colaborador).Distinct().ToList());
        var cache = new Dictionary<(string?, string?), Colaborador?>();

        Colaborador? Vincular(LinhaPontoExcel linha)
        {
            var chave = (linha.Matricula, linha.Nome);
            if (cache.TryGetValue(chave, out var achado))
            {
                return achado;
            }

            achado = null;
            if (linha.Matricula is { } matricula
                && ChaveMatricula(matricula) is var chaveMatricula && VinculaPelaMatricula(chaveMatricula)
                && porMatricula.TryGetValue(chaveMatricula, out var candidatos) && candidatos.Count == 1)
            {
                achado = candidatos[0];
            }
            else if (linha.Nome is { } nome)
            {
                var pelosNomes = colaboradores.Where(c => c.TemNome(nome)).Take(2).ToList();
                achado = pelosNomes.Count == 1 ? pelosNomes[0] : null;
            }

            cache[chave] = achado;
            return achado;
        }

        var aceitos = new List<(Guid ColaboradorId, DadosDiaPontoExcel Dados)>();
        var naoVinculados = new List<NaoVinculadoPonto>();
        var rejeitadas = new List<LinhaRejeitadaPonto>();
        var vistos = new HashSet<(Guid, DateOnly)>();

        foreach (var linha in linhas)
        {
            var colaborador = Vincular(linha);
            if (colaborador is null)
            {
                var nv = new NaoVinculadoPonto(linha.Matricula, linha.Nome);
                if (!naoVinculados.Contains(nv))
                {
                    naoVinculados.Add(nv);
                }

                continue;
            }

            string? motivo = null;
            if (linha.Data is not { } data)
            {
                motivo = MotivosRejeicaoPonto.DataInvalida;
                data = default;
            }
            else if (data < mes.PrimeiroDia || data > mes.UltimoDia)
            {
                motivo = MotivosRejeicaoPonto.DataForaDoMes;
            }
            else if (linha.HoraIlegivel)
            {
                motivo = MotivosRejeicaoPonto.HoraInvalida;
            }
            else if (!vistos.Add((colaborador.Id, data)))
            {
                motivo = MotivosRejeicaoPonto.DiaRepetido;
            }

            if (motivo is not null)
            {
                rejeitadas.Add(new LinhaRejeitadaPonto(linha.Linha, motivo));
                continue;
            }

            aceitos.Add((colaborador.Id, linha.Dados(data)));
        }

        var dataCorte = aceitos.Where(d => d.Dados.TemBatida).Select(d => (DateOnly?)d.Dados.Data).DefaultIfEmpty(null).Max();
        var dias = aceitos
            .Select(d => (d.ColaboradorId, d.Dados, Classificacao: ClassificacaoDiaPonto.ClassificarComTipo(d.Dados, dataCorte, traducoes)))
            .Select(d => new DiaImportadoPonto(d.ColaboradorId, d.Dados, d.Classificacao.Situacao, d.Classificacao.OcorrenciaTipo))
            .ToList();

        return new ResultadoImportacaoPonto(
            dias,
            dias.Select(d => d.ColaboradorId).Distinct().ToList(),
            dataCorte,
            naoVinculados,
            rejeitadas,
            ContarTextos(dias.SelectMany(d => ClassificacaoDiaPonto.TextosSemTraducao(d.Dados, traducoes))));
    }

    /// <summary>
    /// Agrupa os textos pela chave normalizada (vale o primeiro texto bruto visto), dos mais frequentes para os menos;
    /// empate pelo texto. Usado na importação e no <c>GET /ponto/traducoes</c>.
    /// </summary>
    public static List<TextoCargaContado> ContarTextos(IEnumerable<string?> textos) => textos
        .Where(t => !string.IsNullOrWhiteSpace(t))
        .GroupBy(t => ClassificacaoDiaPonto.ChaveTexto(t))
        .Select(g => new TextoCargaContado(g.First()!, g.Count()))
        .OrderByDescending(t => t.Quantidade)
        .ThenBy(t => t.Texto, StringComparer.Ordinal)
        .ToList();

    /// <summary>Matrícula mais curta que isto não vincula (4-D bis, regra 8: o arquivo real tem "0" e "1").</summary>
    public const int TamanhoMinimoMatricula = 3;

    /// <summary>A chave da matrícula serve para vincular: tem pelo menos <see cref="TamanhoMinimoMatricula"/> caracteres.</summary>
    public static bool VinculaPelaMatricula(string chave) => chave.Length >= TamanhoMinimoMatricula;

    /// <summary>"0123" e "123" são a mesma matrícula (a célula numérica perde o zero); texto compara sem caixa nem espaços.</summary>
    public static string ChaveMatricula(string? matricula)
    {
        var limpa = TextoNormalizado.Normalizar(matricula).Replace(" ", string.Empty);
        if (limpa.Length > 0 && limpa.All(char.IsAsciiDigit))
        {
            var semZeros = limpa.TrimStart('0');
            return semZeros.Length == 0 ? "0" : semZeros;
        }

        return limpa;
    }
}
