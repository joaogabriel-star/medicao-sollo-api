using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace MedicaoSollo.Inspecao;

/// <summary>
/// Passo 4: a FORMA das linhas dos cartões (cabeçalho, grade e rodapé), para desenhar o interpretador sem ver o PDF.
/// Cada palavra sai mascarada:
/// <list type="bullet">
/// <item>palavra do vocabulário seguro (ver <see cref="VocabularioSeguro"/>) ou só de pontuação sai como está:
/// "FOLGA", "SEG", "OBSERVACOES", "(-)";</item>
/// <item>com dígito: cada dígito vira 9 e cada letra vira "a" ("08:00" → "99:99", CPF → "999.999.999-99");</item>
/// <item>qualquer outra palavra vira "▒" (nomes, lotações, textos livres).</item>
/// </list>
/// </summary>
internal static partial class InspecaoPdf
{
    private const int MaximoFormasPorColuna = 12;
    private const int MaximoFormasObservacoes = 45;

    /// <summary>Rótulos e conectivos com menos de 3 letras que podem sair sem máscara (não identificam ninguém).</summary>
    private static readonly HashSet<string> TokensCurtosSeguros =
        ["H.E.", "B.H.", "HE.", "COB.", "COB.:", "SUB.", "SUB.:", "DE", "DA", "DO", "DAS", "DOS", "EM", "AS"];
    private const int MaximoFormasPorBloco = 25;
    private const int MaximoLinhasDoExemplo = 90;
    private const double ToleranciaColuna = 3.0;

    /// <summary>Conectivos de nome que também são rótulos ("DATA DE ADMISSAO"); os demais pedaços de nome ficam proibidos.</summary>
    private static readonly HashSet<string> Conectivos = ["DE", "DA", "DO", "DAS", "DOS", "E"];

    private static void ImprimirFormaDosCartoes(PdfDocument documento, List<InfoPagina> paginas)
    {
        var cartoes = paginas.Where(p => p.Tipo == TipoPagina.C && p.Layout is not null).ToList();
        Console.WriteLine();
        if (cartoes.Count < 10)
        {
            Console.WriteLine("Forma dos cartões: menos de 10 cartões; omitida para não arriscar imprimir dados.");
            return;
        }

        ImprimirTextoNaoHorizontal(documento, cartoes);

        var vocabulario = VocabularioSeguro(cartoes);
        string Mascarar(string token) =>
            vocabulario.Contains(token) || TokensCurtosSeguros.Contains(token) || !token.Any(char.IsLetterOrDigit) ? token
            : RegexTemDigito().IsMatch(token) ? new string(token.Select(c => char.IsDigit(c) ? '9' : char.IsLetter(c) ? 'a' : c).ToArray())
            : "▒";

        var porColuna = new Dictionary<(string Layout, string Coluna), Dictionary<string, int>>();
        var cabecalhos = new Dictionary<string, Dictionary<string, int>>();
        var rodapes = new Dictionary<string, Dictionary<string, int>>();
        var continuacoes = new Dictionary<string, Dictionary<string, int>>();
        var diasPorCartao = new List<int>();
        var exemplos = new Dictionary<string, List<string>>();
        var pedacosDeNome = PedacosDeNome(cartoes);
        // Palavra → páginas onde apareceu (uma entrada por ocorrência). Só palavras fora dos nomes são impressas.
        var motivos = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        var rotulosRodape = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        foreach (var info in cartoes)
        {
            var linhas = AgruparEmLinhas(Horizontais(documento.GetPage(info.Numero).GetWords()))
                .Select(l => l.OrderBy(p => p.BoundingBox.Left).ToList())
                .ToList();
            var iCabecalho = linhas.FindIndex(l => l.Any(p => Norm(p) == "DATA") && l.Any(p => Norm(p) == "DIA"));
            if (iCabecalho < 0)
            {
                continue;
            }

            var datas = Enumerable.Range(0, linhas.Count)
                .Where(i => i > iCabecalho && RegexInicioData().IsMatch(Norm(linhas[i][0])))
                .ToHashSet();
            var ultimaData = datas.Count == 0 ? iCabecalho : datas.Max();
            diasPorCartao.Add(datas.Count);
            var layout = info.Layout!;

            for (var i = 0; i < linhas.Count; i++)
            {
                var forma = string.Join(' ', linhas[i].Select(p => Mascarar(Norm(p))));
                if (i < iCabecalho)
                {
                    Contar(cabecalhos, layout, forma);
                }
                else if (i > ultimaData)
                {
                    Contar(rodapes, layout, forma);
                    ColetarRotulosDoRodape(linhas[i].Select(Norm).ToList(), info.Numero, rotulosRodape);
                }
                else if (i > iCabecalho && !datas.Contains(i))
                {
                    Contar(continuacoes, layout, FormaPorColuna(linhas[i], info.CabecalhoGrade, Mascarar));
                }
                else if (datas.Contains(i))
                {
                    foreach (var (rotulo, _) in info.CabecalhoGrade)
                    {
                        var conteudo = linhas[i].Where(p => Coluna(p, info.CabecalhoGrade) == rotulo).Select(p => Mascarar(Norm(p))).ToList();
                        var chave = (layout, rotulo);
                        if (!porColuna.TryGetValue(chave, out var formas))
                        {
                            porColuna[chave] = formas = new Dictionary<string, int>(StringComparer.Ordinal);
                        }

                        var texto = conteudo.Count == 0 ? "(vazio)" : string.Join(' ', conteudo);
                        formas[texto] = formas.GetValueOrDefault(texto) + 1;
                    }

                    // Motivo da observação: as palavras antes de ">>", "COB.:" ou "SUB.:" (depois vem um nome).
                    var observacao = linhas[i].Where(p => Coluna(p, info.CabecalhoGrade) == "OBSERVACOES").Select(Norm);
                    foreach (var t in observacao.TakeWhile(t => t != ">>" && !t.StartsWith("COB.", StringComparison.Ordinal) && !t.StartsWith("SUB.", StringComparison.Ordinal)))
                    {
                        if (!RegexTemDigito().IsMatch(t) && t.Count(char.IsLetter) >= 2)
                        {
                            Registrar(motivos, t, info.Numero);
                        }
                    }
                }
            }

            if (!exemplos.ContainsKey(layout))
            {
                exemplos[layout] = linhas.Take(MaximoLinhasDoExemplo)
                    .Select(l => $"y={l[0].BoundingBox.Bottom,5:0} | " + string.Join("  ", l.Select(p => $"{p.BoundingBox.Left:0}:{Mascarar(Norm(p))}")))
                    .ToList();
            }
        }

        Console.WriteLine("==================== FORMA DOS CARTÕES (passo 4) ====================");
        Console.WriteLine($"Vocabulário sem máscara (>= {FracaoVocabulario:P0} dos cartões, ou termo de ponto da lista fixa; " +
                          $"3+ letras, sem dígito, fora dos nomes): {vocabulario.Count} palavras. Demais palavras: ▒; dígitos: 9; letras junto de dígitos: a.");
        var termos = TermosDePonto.Where(vocabulario.Contains)
            .Select(t => (Termo: t, Cartoes: cartoes.Count(c => c.Vocabulario.Contains(t))))
            .OrderByDescending(x => x.Cartoes);
        Console.WriteLine($"Termos de ponto achados (cartões): {string.Join(" | ", termos.Select(x => $"{x.Termo} {x.Cartoes}"))}");
        Console.WriteLine($"Linhas de grade (começam com dd/mm):{diasPorCartao.Sum()} em {diasPorCartao.Count} cartões; " +
                          $"por cartão: {string.Join("; ", diasPorCartao.GroupBy(d => d).OrderBy(g => g.Key).Select(g => $"{g.Key} linhas: {g.Count()}"))}");

        ImprimirPalavras("Palavras de MOTIVO nas observações (antes de >> / COB.: / SUB.:)", motivos, pedacosDeNome);
        ImprimirPalavras("Palavras de RÓTULO no rodapé (fora das linhas de assinatura e do bloco ICP); (X) = letra entre parênteses", rotulosRodape, pedacosDeNome);

        foreach (var layout in exemplos.Keys.Order())
        {
            Console.WriteLine();
            Console.WriteLine($"--- Layout {layout} ---");
            Console.WriteLine("Exemplo (primeiro cartão do layout), linha a linha, com o x de cada palavra:");
            foreach (var linha in exemplos[layout])
            {
                Console.WriteLine($"  {linha}");
            }

            ImprimirBloco("Formas das linhas ACIMA do cabeçalho da grade", cabecalhos.GetValueOrDefault(layout));
            ImprimirBloco("Formas das linhas ENTRE linhas de data (continuação), por coluna", continuacoes.GetValueOrDefault(layout));
            ImprimirBloco("Formas das linhas ABAIXO da última data (rodapé)", rodapes.GetValueOrDefault(layout));

            Console.WriteLine($"Formas por coluna nas linhas de data (até {MaximoFormasPorColuna} por coluna; OBSERVACOES até {MaximoFormasObservacoes}):");
            foreach (var ((l, coluna), formas) in porColuna.Where(kv => kv.Key.Layout == layout))
            {
                Console.WriteLine($"  [{coluna}] {formas.Count} forma(s) distinta(s)");
                var limite = coluna == "OBSERVACOES" ? MaximoFormasObservacoes : MaximoFormasPorColuna;
                foreach (var (forma, quantidade) in formas.OrderByDescending(kv => kv.Value).Take(limite))
                {
                    Console.WriteLine($"    {quantidade,6}  {forma}");
                }
            }
        }
    }

    /// <summary>
    /// Termos de cartão de ponto que podem aparecer em poucos cartões (ocorrências). Fora desta lista, só sai
    /// sem máscara a palavra que está em pelo menos metade dos cartões (o mesmo critério do vocabulário já impresso).
    /// </summary>
    private static readonly HashSet<string> TermosDePonto =
    [
        "FOLGA", "FERIAS", "FERIADO", "FACULTATIVO", "RECESSO", "ATESTADO", "MEDICO", "MEDICA", "DECLARACAO",
        "FALTA", "FALTAS", "FALTOU", "ABONO", "ABONADO", "ABONADA", "JUSTIFICADA", "JUSTIFICADO", "INJUSTIFICADA",
        "DSR", "DESCANSO", "SEMANAL", "REMUNERADO", "LICENCA", "MATERNIDADE", "PATERNIDADE", "AFASTAMENTO", "AFASTADO",
        "AFASTADA", "COMPENSACAO", "COMPENSADO", "COMPENSADA", "BANCO", "HORAS", "HORA", "EXTRA", "EXTRAS",
        "COBERTURA", "COB", "COB.", "SUBSTITUICAO", "SUB", "SUB.", "TREINAMENTO", "CURSO", "VIAGEM", "SERVICO", "EXTERNO",
        "TELETRABALHO", "HOME", "OFFICE", "AJUSTE", "MANUAL", "INCLUSAO", "MARCACAO", "BATIDA", "ESQUECIMENTO",
        "ENTRADA", "SAIDA", "INTERVALO", "ALMOCO", "NOJO", "GALA", "CASAMENTO", "OBITO", "DOACAO", "SANGUE",
        "ELEITORAL", "JURI", "SUSPENSAO", "ADVERTENCIA", "ADMISSAO", "DEMISSAO", "DESLIGAMENTO", "RESCISAO",
        "AUSENCIA", "ATRASO", "ATRASOS", "PONTO", "JORNADA", "ESCALA", "PLANTAO", "SOBREAVISO", "NOTURNO",
        "SEG", "TER", "QUA", "QUI", "SEX", "SAB", "DOM", "COB.:", "SUB.:",
    ];

    /// <summary>
    /// O texto fora do corpo (girado ou na margem direita, onde fica o carimbo): quantos cartões têm, onde fica, se contém os
    /// marcadores de assinatura e a forma dele com cada sequência de letras trocada por ▒. Nunca o texto.
    /// </summary>
    private static void ImprimirTextoNaoHorizontal(PdfDocument documento, List<InfoPagina> cartoes)
    {
        string[] marcadores = ["ASSINADO", "DIGITALMENTE", "ICP", "BRASIL", "HASH", "TIRVU", "SOLLO", "CPF", "VALIDA", "HTTP"];
        var comTexto = new List<int>();
        var orientacoes = new Dictionary<string, int>(StringComparer.Ordinal);
        var formas = new Dictionary<string, int>(StringComparer.Ordinal);
        var porMarcador = marcadores.ToDictionary(m => m, _ => 0, StringComparer.Ordinal);
        double xMin = double.MaxValue, xMax = double.MinValue;
        var palavrasPorCartao = new List<int>();
        int cpfIgual = 0, cpfOutro = 0, cpfSem = 0;

        foreach (var info in cartoes)
        {
            var naoHorizontais = documento.GetPage(info.Numero).GetWords()
                .Where(p => !DoCorpo(p))
                .ToList();
            if (naoHorizontais.Count == 0)
            {
                continue;
            }

            comTexto.Add(info.Numero);
            palavrasPorCartao.Add(naoHorizontais.Count);
            foreach (var p in naoHorizontais)
            {
                orientacoes[p.TextOrientation.ToString()] = orientacoes.GetValueOrDefault(p.TextOrientation.ToString()) + 1;
                xMin = Math.Min(xMin, p.BoundingBox.Left);
                xMax = Math.Max(xMax, p.BoundingBox.Right);
            }

            // Em memória só: as duas ordens de leitura possíveis do texto girado.
            var deCimaParaBaixo = string.Concat(naoHorizontais.OrderByDescending(p => p.BoundingBox.Bottom).Select(Norm));
            var deBaixoParaCima = string.Concat(naoHorizontais.OrderBy(p => p.BoundingBox.Bottom).Select(Norm));
            foreach (var m in marcadores)
            {
                if (deCimaParaBaixo.Contains(m, StringComparison.Ordinal) || deBaixoParaCima.Contains(m, StringComparison.Ordinal))
                {
                    porMarcador[m]++;
                }
            }

            var forma = RegexSequenciaDeLetras().Replace(RegexDigito().Replace(deBaixoParaCima, "9"), "▒");
            formas[forma] = formas.GetValueOrDefault(forma) + 1;

            // O CPF do carimbo é o do dono do cartão? Comparação só em memória.
            var cpfCarimbo = RegexCpfColado().Matches(deBaixoParaCima).Concat(RegexCpfColado().Matches(deCimaParaBaixo))
                .Select(m => SoDigitos(m.Value)).Distinct().ToList();
            if (cpfCarimbo.Count == 0) cpfSem++;
            else if (info.CpfDoCartao is not null && cpfCarimbo.Contains(info.CpfDoCartao)) cpfIgual++;
            else cpfOutro++;
        }

        Console.WriteLine($"==================== TEXTO FORA DO CORPO NOS CARTÕES (girado ou com x >= {MargemDireita}) ====================");
        var sem = cartoes.Select(c => c.Numero).Except(comTexto).ToList();
        Console.WriteLine($"Cartões com texto fora do corpo: {comTexto.Count}; sem: {sem.Count} (págs. {Texto.Intervalos(sem)})");
        if (comTexto.Count == 0)
        {
            return;
        }

        Console.WriteLine($"  Orientação das palavras: {string.Join("; ", orientacoes.Select(kv => $"{kv.Key} {kv.Value}"))}");
        Console.WriteLine($"  x de {xMin:0} a {xMax:0}; palavras por cartão: mín {palavrasPorCartao.Min()}, máx {palavrasPorCartao.Max()}");
        Console.WriteLine($"  Cartões cujo texto girado contém (em alguma ordem de leitura): {string.Join(" | ", porMarcador.Select(kv => $"{kv.Key} {kv.Value}"))}");
        Console.WriteLine($"  CPF do carimbo: igual ao do cartão {cpfIgual}; outro CPF {cpfOutro}; sem CPF {cpfSem}");
        Console.WriteLine($"  Formas (letras seguidas → ▒, dígitos → 9, de baixo para cima), até 8:");
        foreach (var (forma, quantidade) in formas.OrderByDescending(kv => kv.Value).Take(8))
        {
            Console.WriteLine($"    {quantidade,6}  {forma}");
        }

        Console.WriteLine();
    }

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex RegexSequenciaDeLetras();

    [GeneratedRegex(@"\d")]
    private static partial Regex RegexDigito();

    /// <summary>
    /// Palavras que podem sair sem máscara: com 3+ letras, sem dígito, em pelo menos metade dos cartões ou na lista
    /// <see cref="TermosDePonto"/>, e que não sejam pedaço de nenhum nome (dos cartões ou da planilha).
    /// Letras soltas ficam de fora de propósito: a linha de assinatura espaça as letras do nome.
    /// </summary>
    private static HashSet<string> PedacosDeNome(List<InfoPagina> cartoes) =>
        cartoes.Select(c => c.NomeDoCartao ?? string.Empty)
            .Concat(InspecaoPlanilha.NomesEmMemoria)
            .SelectMany(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Where(p => !Conectivos.Contains(p))
            .ToHashSet(StringComparer.Ordinal);

    private static bool EhPedacoDeNome(string palavra, HashSet<string> pedacosDeNome) =>
        Texto.Limpar(palavra).Split(' ', StringSplitOptions.RemoveEmptyEntries).Any(pedacosDeNome.Contains);

    /// <summary>
    /// Palavras sem dígito das linhas do rodapé com rótulos. Pula as linhas de assinatura (com SOLLO, o nome vem
    /// junto) e o bloco ICP. Letra solta logo depois de "(" ou "/" sai como "(X)": é o I/J das faltas.
    /// </summary>
    private static void ColetarRotulosDoRodape(List<string> tokens, int pagina, Dictionary<string, List<int>> rotulos)
    {
        if (tokens.Any(t => t is "SOLLO" or "SERVICOS" or "TIRVU" or "ICP-BRASIL" or "HASH:" or "CNPJ:" or "-*-"
                            || t.Contains("TIRVU", StringComparison.Ordinal)))
        {
            return;
        }

        for (var k = 0; k < tokens.Count; k++)
        {
            var t = tokens[k];
            if (RegexTemDigito().IsMatch(t))
            {
                continue;
            }

            var letras = t.Count(char.IsLetter);
            if (letras >= 2)
            {
                Registrar(rotulos, t, pagina);
            }
            else if (letras == 1 && t.Length == 1 && k > 0 && tokens[k - 1] is "(" or "/")
            {
                Registrar(rotulos, $"({t})", pagina);
            }
        }
    }

    private static void Registrar(Dictionary<string, List<int>> palavras, string palavra, int pagina)
    {
        if (!palavras.TryGetValue(palavra, out var paginas))
        {
            palavras[palavra] = paginas = [];
        }

        paginas.Add(pagina);
    }

    /// <summary>
    /// Palavra, ocorrências e cartões. Omite (só conta) pedaço de nome e palavra de um cartão só que não seja
    /// termo de ponto conhecido: texto livre raro pode citar alguém que não está na lista de nomes.
    /// </summary>
    private static void ImprimirPalavras(string titulo, Dictionary<string, List<int>> palavras, HashSet<string> pedacosDeNome)
    {
        var deNome = palavras.Where(kv => EhPedacoDeNome(kv.Key, pedacosDeNome)).ToList();
        var raras = palavras.Where(kv => !EhPedacoDeNome(kv.Key, pedacosDeNome)
                                         && kv.Value.Distinct().Count() < 2 && !TermosDePonto.Contains(kv.Key)).ToList();
        Console.WriteLine($"{titulo}: {palavras.Count} palavra(s) distinta(s); omitidas: {deNome.Count} pedaço(s) de nome " +
                          $"({deNome.Sum(kv => kv.Value.Count)} ocorr.) e {raras.Count} de um cartão só ({raras.Sum(kv => kv.Value.Count)} ocorr.)");
        foreach (var (palavra, paginas) in palavras.Except(deNome).Except(raras).OrderByDescending(kv => kv.Value.Count))
        {
            Console.WriteLine($"  {paginas.Count,6} ocorr. em {paginas.Distinct().Count(),3} cartão(ões)  {palavra}");
        }
    }

    private static HashSet<string> VocabularioSeguro(List<InfoPagina> cartoes)
    {
        var pedacosDeNome = PedacosDeNome(cartoes);

        return cartoes.SelectMany(c => c.Vocabulario)
            .GroupBy(p => p, StringComparer.Ordinal)
            .Where(g => g.Count() >= cartoes.Count * FracaoVocabulario
                        || TermosDePonto.Contains(g.Key))
            .Select(g => g.Key)
            .Where(p => !RegexTemDigito().IsMatch(p) && p.Count(char.IsLetter) >= 3)
            .Where(p => Texto.Limpar(p).Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => !pedacosDeNome.Contains(w)))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static string FormaPorColuna(List<Word> linha, IReadOnlyList<(string Rotulo, double X)> colunas, Func<string, string> mascarar) =>
        string.Join(" | ", linha.GroupBy(p => Coluna(p, colunas)).Select(g => $"{g.Key}: {string.Join(' ', g.Select(p => mascarar(Norm(p))))}"));

    /// <summary>Coluna da grade de uma palavra: o último rótulo do cabeçalho que começa à esquerda dela.</summary>
    private static string Coluna(Word palavra, IReadOnlyList<(string Rotulo, double X)> colunas) =>
        colunas.LastOrDefault(c => c.X <= palavra.BoundingBox.Left + ToleranciaColuna).Rotulo ?? "(antes da 1ª coluna)";

    private static void Contar(Dictionary<string, Dictionary<string, int>> porLayout, string layout, string forma)
    {
        if (!porLayout.TryGetValue(layout, out var formas))
        {
            porLayout[layout] = formas = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        formas[forma] = formas.GetValueOrDefault(forma) + 1;
    }

    private static void ImprimirBloco(string titulo, Dictionary<string, int>? formas)
    {
        Console.WriteLine($"{titulo}: {formas?.Count ?? 0} forma(s) distinta(s)");
        foreach (var (forma, quantidade) in (formas ?? []).OrderByDescending(kv => kv.Value).Take(MaximoFormasPorBloco))
        {
            Console.WriteLine($"  {quantidade,6}  {forma}");
        }
    }

    [GeneratedRegex(@"^\d{2}/\d{2}")]
    private static partial Regex RegexInicioData();
}
