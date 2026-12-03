using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace MedicaoSollo.Inspecao;

/// <summary>
/// Lê o xlsx direto do zip (sem pacote extra): abas, linha de cabeçalho, títulos das colunas com a letra,
/// linhas que parecem de colaborador, de total ou de separação, e tipos e fórmulas por coluna.
/// Textos de célula impressos: os títulos do cabeçalho e os valores das colunas de DOMÍNIO
/// (CARGO e OPTANTE DE VT: nomes de cargo e grafias de SIM/NÃO, autorizados pela coordenação em 03/12;
/// na VT, os dígitos saem trocados por 9).
/// Nomes, matrículas, datas e observações nunca.
/// </summary>
internal static partial class InspecaoPlanilha
{
    private const int LinhasProcuraCabecalho = 40;
    private const int MaximoValoresDominio = 20;

    /// <summary>
    /// Nomes da coluna NOME, limpos (<see cref="Texto.Limpar"/>), SÓ em memória: a inspeção do PDF usa para
    /// contar quantas páginas anexas citam o nome de um colaborador. Nunca são impressos.
    /// </summary>
    public static List<string> NomesEmMemoria { get; } = [];

    private static readonly XNamespace Ns = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private static readonly XNamespace NsRel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace NsPacote = "http://schemas.openxmlformats.org/package/2006/relationships";

    private enum TipoCelula { Vazia, Texto, Numero, Data, Booleano, Erro }

    /// <param name="TextoFormula">Texto da fórmula (sem o "="). Só referências e funções; literais entre aspas são ocultados ao imprimir.</param>
    private sealed record Celula(int Linha, string Coluna, TipoCelula Tipo, bool Formula, string? Texto, string? TextoFormula = null);

    public static void Executar(string caminho)
    {
        using var zip = ZipFile.OpenRead(caminho);
        var compartilhadas = LerStringsCompartilhadas(zip);
        var estilosData = LerEstilosDeData(zip);
        var abas = LerAbas(zip);

        Console.WriteLine($"Abas: {abas.Count}");
        foreach (var (nome, estado, _) in abas)
        {
            Console.WriteLine($"  - \"{nome}\"{(estado is null ? string.Empty : $" ({estado})")}");
        }

        var encontrouCabecalho = false;
        foreach (var (nome, _, parte) in abas)
        {
            var entrada = zip.GetEntry(parte);
            if (entrada is null)
            {
                Console.WriteLine($"\n[Aba \"{nome}\"] parte {parte} não encontrada no arquivo.");
                continue;
            }

            XDocument xml;
            using (var fluxo = entrada.Open())
            {
                xml = XDocument.Load(fluxo);
            }

            encontrouCabecalho |= InspecionarAba(nome, xml, compartilhadas, estilosData);
        }

        if (!encontrouCabecalho)
        {
            Console.WriteLine("\nNENHUMA aba tem uma linha com 'NOME' e 'FALTA' nas primeiras 40 linhas.");
        }
    }

    private static bool InspecionarAba(string nome, XDocument xml, IReadOnlyList<string> compartilhadas, HashSet<int> estilosData)
    {
        var celulas = xml.Descendants(Ns + "c")
            .Select(c => (Celula: LerCelula(c, compartilhadas, estilosData), Formula: c.Element(Ns + "f")))
            .Where(x => x.Celula is not null)
            .Select(x => x.Celula! with { TextoFormula = DescreverFormula(x.Formula) })
            .ToList();

        var porLinha = celulas.GroupBy(c => c.Linha).ToDictionary(g => g.Key, g => g.ToList());
        var ultimaLinha = porLinha.Count == 0 ? 0 : porLinha.Keys.Max();
        var ultimaColuna = celulas.Count == 0 ? "-" : celulas.MaxBy(c => IndiceColuna(c.Coluna))!.Coluna;

        Console.WriteLine($"\n[Aba \"{nome}\"] última linha com célula: {ultimaLinha}; última coluna: {ultimaColuna}; células: {celulas.Count}");

        var linhaCabecalho = Enumerable.Range(1, LinhasProcuraCabecalho)
            .FirstOrDefault(l => porLinha.TryGetValue(l, out var linha) && PareceCabecalho(linha));

        if (linhaCabecalho == 0)
        {
            Console.WriteLine("  Cabeçalho (NOME + FALTA) não encontrado. Células de texto por linha (só contagem), linhas 1-15:");
            for (var l = 1; l <= 15; l++)
            {
                var textos = porLinha.TryGetValue(l, out var linha) ? linha.Count(c => c.Tipo == TipoCelula.Texto) : 0;
                Console.WriteLine($"    linha {l}: {textos}");
            }

            return false;
        }

        var cabecalho = porLinha[linhaCabecalho]
            .Where(c => c.Tipo == TipoCelula.Texto && !string.IsNullOrWhiteSpace(c.Texto))
            .OrderBy(c => IndiceColuna(c.Coluna))
            .ToList();
        var titulos = cabecalho.ToDictionary(c => c.Coluna, c => Texto.Normalizar(c.Texto));

        Console.WriteLine($"  Linha de cabeçalho: {linhaCabecalho}");
        var textosAcima = porLinha.TryGetValue(linhaCabecalho - 1, out var acima) ? acima.Count(c => c.Tipo == TipoCelula.Texto) : 0;
        Console.WriteLine($"  Células de texto na linha {linhaCabecalho - 1} (acima do cabeçalho, só contagem): {textosAcima}");
        ImprimirMesclagens(xml, linhaCabecalho);

        Console.WriteLine("  Títulos (letra: título):");
        foreach (var c in cabecalho)
        {
            Console.WriteLine($"    {c.Coluna,-3} {titulos[c.Coluna]}");
        }

        var colunaNome = titulos.FirstOrDefault(t => t.Value == "NOME" || t.Value.StartsWith("NOME ", StringComparison.Ordinal)).Key;
        ClassificarLinhas(porLinha, linhaCabecalho, ultimaLinha, colunaNome, titulos);
        return true;
    }

    private static void ClassificarLinhas(
        Dictionary<int, List<Celula>> porLinha, int linhaCabecalho, int ultimaLinha, string? colunaNome, Dictionary<string, string> titulos)
    {
        var colaboradores = new List<int>();
        var totais = new List<int>();
        var outras = new List<(int Linha, List<Celula> Preenchidas)>();
        var vazias = new List<int>();

        for (var l = linhaCabecalho + 1; l <= ultimaLinha; l++)
        {
            var linha = porLinha.GetValueOrDefault(l) ?? [];
            var preenchidas = linha.Where(c => c.Tipo != TipoCelula.Vazia).ToList();
            if (preenchidas.Count == 0)
            {
                vazias.Add(l);
                continue;
            }

            if (preenchidas.Any(c => c.Tipo == TipoCelula.Texto && Texto.Normalizar(c.Texto).Contains("TOTAL", StringComparison.Ordinal)))
            {
                totais.Add(l);
                continue;
            }

            var nome = colunaNome is null ? null : preenchidas.FirstOrDefault(c => c.Coluna == colunaNome);
            if (nome is { Tipo: TipoCelula.Texto } && preenchidas.Count >= 4)
            {
                colaboradores.Add(l);
            }
            else
            {
                outras.Add((l, preenchidas));
            }
        }

        Console.WriteLine($"  Coluna do nome: {colunaNome ?? "(não identificada)"}");
        Console.WriteLine($"  Linhas que parecem de colaborador: {colaboradores.Count}" +
                          (colaboradores.Count > 0 ? $" (da {colaboradores.Min()} à {colaboradores.Max()})" : string.Empty));
        Console.WriteLine($"  Linhas com 'TOTAL': {Texto.Intervalos(totais)}");
        Console.WriteLine($"  Outras linhas preenchidas (separação, subtítulo...): {outras.Count}");
        foreach (var (linha, preenchidas) in outras.Take(60))
        {
            // Só letras de coluna e tipos; nunca o valor.
            var descricao = string.Join(", ", preenchidas.OrderBy(c => IndiceColuna(c.Coluna)).Select(c => $"{c.Coluna}:{c.Tipo}{(c.Formula ? "+fórmula" : string.Empty)}"));
            Console.WriteLine($"    linha {linha}: {preenchidas.Count} célula(s) [{descricao}]");
        }

        if (colaboradores.Count > 0)
        {
            var vaziasNoMeio = vazias.Where(v => v > colaboradores.Min() && v < colaboradores.Max()).ToList();
            Console.WriteLine($"  Linhas vazias entre a primeira e a última de colaborador: {Texto.Intervalos(vaziasNoMeio)}");
        }

        ImprimirColunas(porLinha, colaboradores, titulos);
        ImprimirValoresDeDominio(porLinha, colaboradores, titulos);
        if (colaboradores.Count > 0)
        {
            ImprimirFormulas(porLinha[colaboradores.Min()], titulos);
        }

        if (colunaNome is not null)
        {
            NomesEmMemoria.AddRange(colaboradores
                .Select(l => porLinha[l].FirstOrDefault(c => c.Coluna == colunaNome)?.Texto)
                .Select(Texto.Limpar)
                .Where(n => n.Contains(' ', StringComparison.Ordinal)));
        }
    }

    /// <summary>
    /// Valores distintos (como vieram, entre aspas) das colunas de domínio, com a quantidade de linhas.
    /// Proteção: coluna com mais de 20 valores distintos só mostra a contagem. Valor com dígito: na CARGO não é impresso;
    /// na OPTANTE DE VT sai só o FORMATO, com cada dígito trocado por 9 ("OPTANTE R$ 99,99"), a pedido da coordenação (Q23).
    /// Na VT, os valores são agrupados pelo formato.
    /// </summary>
    private static void ImprimirValoresDeDominio(Dictionary<int, List<Celula>> porLinha, List<int> colaboradores, Dictionary<string, string> titulos)
    {
        var colunas = titulos.Where(t => t.Value == "CARGO" || t.Value.StartsWith("OPTANTE DE VT", StringComparison.Ordinal));
        foreach (var (coluna, titulo) in colunas)
        {
            var mascararDigitos = titulo.StartsWith("OPTANTE DE VT", StringComparison.Ordinal);
            var valores = colaboradores
                .Select(l => porLinha[l].FirstOrDefault(c => c.Coluna == coluna))
                .Select(c => c is { Tipo: TipoCelula.Texto } ? c.Texto! : c is null || c.Tipo == TipoCelula.Vazia ? "(vazia)" : $"({c.Tipo})")
                .Select(v => mascararDigitos ? RegexTemDigito().Replace(v, "9") : v)
                .GroupBy(v => v, StringComparer.Ordinal)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal)
                .ToList();

            Console.WriteLine($"  Valores distintos da coluna {coluna} ({titulo}): {valores.Count}");
            if (valores.Count > MaximoValoresDominio)
            {
                Console.WriteLine($"    (mais de {MaximoValoresDominio}: omitidos por segurança)");
                continue;
            }

            foreach (var g in valores)
            {
                var exibido = !mascararDigitos && RegexTemDigito().IsMatch(g.Key) ? "(valor com dígito, omitido)" : $"\"{g.Key}\"";
                Console.WriteLine($"    {g.Count(),4}  {exibido}  → normalizado: {(exibido.StartsWith('"') ? Texto.Normalizar(g.Key) : "-")}");
            }
        }
    }

    /// <summary>
    /// Fórmulas da primeira linha de colaborador (P, T e Y a AD em agosto), a pedido da coordenação, para saber
    /// como a Sollo calcula (ex.: se o VT é por dia ou por mês). Fórmula só tem referências e funções; um literal
    /// de texto entre aspas, se houver, sai como "…".
    /// </summary>
    private static void ImprimirFormulas(List<Celula> linha, Dictionary<string, string> titulos)
    {
        var comFormula = linha.Where(c => c.TextoFormula is not null).OrderBy(c => IndiceColuna(c.Coluna)).ToList();
        Console.WriteLine($"  Fórmulas da linha {linha[0].Linha} (primeira de colaborador): {comFormula.Count}");
        foreach (var c in comFormula)
        {
            Console.WriteLine($"    {c.Coluna,-3} ={c.TextoFormula}   [{titulos.GetValueOrDefault(c.Coluna, "(sem título)")}]");
        }
    }

    private static string? DescreverFormula(XElement? formula)
    {
        if (formula is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(formula.Value))
        {
            return RegexLiteralTexto().Replace(formula.Value, "\"…\"");
        }

        // Fórmula compartilhada: só a célula "mestre" tem o texto; as outras apontam para ela pelo índice si.
        return $"(fórmula compartilhada, si={(string?)formula.Attribute("si") ?? "?"})";
    }

    private static void ImprimirColunas(Dictionary<int, List<Celula>> porLinha, List<int> colaboradores, Dictionary<string, string> titulos)
    {
        var celulas = colaboradores.SelectMany(l => porLinha[l]).ToList();
        var colunas = celulas.Select(c => c.Coluna).Concat(titulos.Keys).Distinct().OrderBy(IndiceColuna).ToList();

        Console.WriteLine($"  Colunas nas linhas de colaborador ({colaboradores.Count} linhas):");
        Console.WriteLine("    col  preench  texto  número  data  fórmula  distintos  título");
        foreach (var coluna in colunas)
        {
            var daColuna = celulas.Where(c => c.Coluna == coluna && c.Tipo != TipoCelula.Vazia).ToList();
            if (daColuna.Count == 0 && !titulos.ContainsKey(coluna))
            {
                continue; // coluna só com formatação, sem título e sem dado
            }

            var distintos = daColuna.Select(c => c.Texto ?? $"#{c.Tipo}").Distinct().Count();
            Console.WriteLine(
                $"    {coluna,-4} {daColuna.Count,7}  {daColuna.Count(c => c.Tipo == TipoCelula.Texto),5}  " +
                $"{daColuna.Count(c => c.Tipo == TipoCelula.Numero),6}  {daColuna.Count(c => c.Tipo == TipoCelula.Data),4}  " +
                $"{celulas.Count(c => c.Coluna == coluna && c.Formula),7}  {distintos,9}  {titulos.GetValueOrDefault(coluna, "(sem título)")}");
        }

        Console.WriteLine("    (\"distintos\" conta valores diferentes de TEXTO; números e datas entram como uma categoria só)");
    }

    private static bool PareceCabecalho(List<Celula> linha)
    {
        var textos = linha.Where(c => c.Tipo == TipoCelula.Texto).Select(c => Texto.Normalizar(c.Texto)).ToList();
        return textos.Any(t => t == "NOME" || t.StartsWith("NOME ", StringComparison.Ordinal))
            && textos.Any(t => t.Contains("FALTA", StringComparison.Ordinal));
    }

    private static void ImprimirMesclagens(XDocument xml, int linhaCabecalho)
    {
        var refs = xml.Descendants(Ns + "mergeCell")
            .Select(m => (string?)m.Attribute("ref"))
            .Where(r => r is not null)
            .Select(r => r!)
            .Where(r =>
            {
                var partes = r.Split(':');
                var l1 = LinhaDaReferencia(partes[0]);
                var l2 = LinhaDaReferencia(partes[^1]);
                return l1 <= linhaCabecalho && l2 >= linhaCabecalho - 1;
            })
            .ToList();

        Console.WriteLine($"  Células mescladas que tocam o cabeçalho ou a linha acima: {(refs.Count == 0 ? "(nenhuma)" : string.Join(", ", refs))}");
    }

    private static Celula? LerCelula(XElement c, IReadOnlyList<string> compartilhadas, HashSet<int> estilosData)
    {
        var referencia = (string?)c.Attribute("r");
        if (referencia is null)
        {
            return null;
        }

        var coluna = ColunaDaReferencia(referencia);
        var linha = LinhaDaReferencia(referencia);
        var formula = c.Element(Ns + "f") is not null;
        var tipo = (string?)c.Attribute("t");
        var valor = (string?)c.Element(Ns + "v");
        var estilo = int.TryParse((string?)c.Attribute("s"), out var s) ? s : 0;

        switch (tipo)
        {
            case "s":
                var indice = int.TryParse(valor, out var i) ? i : -1;
                var texto = indice >= 0 && indice < compartilhadas.Count ? compartilhadas[indice] : null;
                return new Celula(linha, coluna, string.IsNullOrWhiteSpace(texto) ? TipoCelula.Vazia : TipoCelula.Texto, formula, texto);
            case "inlineStr":
                var inline = string.Concat(c.Descendants(Ns + "t").Select(t => t.Value));
                return new Celula(linha, coluna, string.IsNullOrWhiteSpace(inline) ? TipoCelula.Vazia : TipoCelula.Texto, formula, inline);
            case "str":
                return new Celula(linha, coluna, string.IsNullOrWhiteSpace(valor) ? TipoCelula.Vazia : TipoCelula.Texto, formula, valor);
            case "b":
                return new Celula(linha, coluna, TipoCelula.Booleano, formula, null);
            case "e":
                return new Celula(linha, coluna, TipoCelula.Erro, formula, null);
            default:
                if (string.IsNullOrEmpty(valor))
                {
                    return new Celula(linha, coluna, TipoCelula.Vazia, formula, null);
                }

                return new Celula(linha, coluna, estilosData.Contains(estilo) ? TipoCelula.Data : TipoCelula.Numero, formula, null);
        }
    }

    private static List<string> LerStringsCompartilhadas(ZipArchive zip)
    {
        var entrada = zip.GetEntry("xl/sharedStrings.xml");
        if (entrada is null)
        {
            return [];
        }

        using var fluxo = entrada.Open();
        return XDocument.Load(fluxo).Root!
            .Elements(Ns + "si")
            .Select(si => string.Concat(si.Descendants(Ns + "t").Select(t => t.Value)))
            .ToList();
    }

    /// <summary>Índices de estilo (cellXfs) cujo formato é de data.</summary>
    private static HashSet<int> LerEstilosDeData(ZipArchive zip)
    {
        var entrada = zip.GetEntry("xl/styles.xml");
        if (entrada is null)
        {
            return [];
        }

        using var fluxo = entrada.Open();
        var xml = XDocument.Load(fluxo);
        var formatosData = xml.Descendants(Ns + "numFmt")
            .Where(f => FormatoEhData((string?)f.Attribute("formatCode")))
            .Select(f => (int)f.Attribute("numFmtId")!)
            .ToHashSet();

        var xfs = xml.Root!.Element(Ns + "cellXfs")?.Elements(Ns + "xf").ToList() ?? [];
        var resultado = new HashSet<int>();
        for (var i = 0; i < xfs.Count; i++)
        {
            var id = int.TryParse((string?)xfs[i].Attribute("numFmtId"), out var n) ? n : 0;
            if (id is >= 14 and <= 17 or 22 or >= 45 and <= 47 || formatosData.Contains(id))
            {
                resultado.Add(i);
            }
        }

        return resultado;
    }

    private static bool FormatoEhData(string? formato)
    {
        if (string.IsNullOrEmpty(formato))
        {
            return false;
        }

        var semLiterais = RegexLiterais().Replace(formato, string.Empty);
        return semLiterais.Contains('d', StringComparison.OrdinalIgnoreCase) || semLiterais.Contains('y', StringComparison.OrdinalIgnoreCase);
    }

    private static List<(string Nome, string? Estado, string Parte)> LerAbas(ZipArchive zip)
    {
        XDocument LerXml(string parte)
        {
            using var fluxo = zip.GetEntry(parte)!.Open();
            return XDocument.Load(fluxo);
        }

        var relacoes = LerXml("xl/_rels/workbook.xml.rels").Root!
            .Elements(NsPacote + "Relationship")
            .ToDictionary(r => (string)r.Attribute("Id")!, r => (string)r.Attribute("Target")!);

        return LerXml("xl/workbook.xml").Descendants(Ns + "sheet")
            .Select(s =>
            {
                var alvo = relacoes[(string)s.Attribute(NsRel + "id")!];
                var parte = alvo.StartsWith('/') ? alvo.TrimStart('/') : $"xl/{alvo}";
                return ((string)s.Attribute("name")!, (string?)s.Attribute("state"), parte);
            })
            .ToList();
    }

    private static string ColunaDaReferencia(string referencia) => new(referencia.TakeWhile(char.IsLetter).ToArray());

    private static int LinhaDaReferencia(string referencia) =>
        int.Parse(new string(referencia.SkipWhile(char.IsLetter).ToArray()), CultureInfo.InvariantCulture);

    private static int IndiceColuna(string coluna) => coluna.Aggregate(0, (acc, c) => (acc * 26) + (char.ToUpperInvariant(c) - 'A' + 1));

    [GeneratedRegex("\"[^\"]*\"|\\[[^\\]]*\\]")]
    private static partial Regex RegexLiterais();

    [GeneratedRegex(@"\d")]
    private static partial Regex RegexTemDigito();

    [GeneratedRegex("\"[^\"]*\"")]
    private static partial Regex RegexLiteralTexto();
}
