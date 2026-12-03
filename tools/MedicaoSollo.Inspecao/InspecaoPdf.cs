using System.Text.RegularExpressions;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace MedicaoSollo.Inspecao;

/// <summary>
/// Classifica cada página do PDF único e imprime só contagens, números de página, rótulos estruturais e coordenadas:
/// <list type="bullet">
/// <item>C = início de cartão (linha de cabeçalho da grade com "Data" e "Dia", e "CPF" na página);</item>
/// <item>K = grade ou ao menos 10 datas, sem "CPF" (continuação de cartão ou documento com datas);</item>
/// <item>V = sem texto (scan); T = com texto, fora do layout; E = erro de leitura.</item>
/// </list>
/// O vocabulário impresso é só o de palavras presentes em pelo menos metade dos cartões (rótulos do layout).
/// CPFs e nomes dos cartões ficam SÓ na memória, para contar quantas páginas anexas citam o dono; nunca são impressos.
/// </summary>
internal static partial class InspecaoPdf
{
    private const double ToleranciaLinha = 2.0;
    private const double FracaoVocabulario = 0.5;
    private const int TamanhoMinimoNome = 10;

    private static readonly HashSet<string> RotulosEstendido = ["CARGA", "(-)", "(+)", "H.E.", "B.H.", "B.SALDO", "BSALDO"];

    private enum TipoPagina { C, K, V, T, E }

    private sealed record InfoPagina(
        int Numero,
        TipoPagina Tipo,
        string? Layout,
        int QuantidadeCpf,
        int Cob,
        int Sub,
        int Palavras,
        IReadOnlyList<(string Rotulo, double X)> CabecalhoGrade,
        HashSet<string> Vocabulario,
        IReadOnlyList<string> MesesDasDatas,
        string TextoJunto,
        string TextoSemEspacos,
        string TextoLimpo,
        IReadOnlyList<string> CpfsNoTexto,
        string? CpfDoCartao,
        string? NomeDoCartao)
    {
        public static InfoPagina Vazia(int numero, TipoPagina tipo) =>
            new(numero, tipo, null, 0, 0, 0, 0, [], [], [], string.Empty, string.Empty, string.Empty, [], null, null);
    }

    public static void Executar(string caminho)
    {
        using var documento = PdfDocument.Open(caminho);
        var paginas = new List<InfoPagina>();
        for (var n = 1; n <= documento.NumberOfPages; n++)
        {
            try
            {
                paginas.Add(Classificar(documento.GetPage(n)));
            }
            catch (Exception)
            {
                paginas.Add(InfoPagina.Vazia(n, TipoPagina.E));
            }
        }

        ImprimirResumo(paginas);
        ImprimirCartoes(paginas);
        ImprimirPaginasNaoCartao(paginas);
        ImprimirDonosDasPaginasAnexas(paginas);
        ImprimirSequencia(paginas);
        ImprimirCabecalhoDaGrade(paginas);
        ImprimirVocabulario(paginas);
        ImprimirFormaDosCartoes(documento, paginas);
    }

    private static InfoPagina Classificar(Page pagina)
    {
        var palavras = pagina.GetWords().ToList();
        if (palavras.Count == 0)
        {
            return InfoPagina.Vazia(pagina.Number, TipoPagina.V);
        }

        // O Tirvu imita negrito escrevendo cada letra 3 vezes ("CCCPPPFFF"): desfaz antes de comparar.
        var textos = palavras.Select(p => Destriplicar(p.Text)).ToList();
        var normalizadas = textos.Select(Texto.Normalizar).ToList();
        var textoJunto = string.Join(' ', normalizadas);
        var textoSemEspacos = string.Concat(normalizadas);
        var linhas = AgruparEmLinhas(palavras);
        // A grade e o cabeçalho só com texto horizontal: há um carimbo vertical na margem direita que, letra a letra,
        // cai nas mesmas linhas y e virava "coluna" falsa.
        var linhasHorizontais = AgruparEmLinhas(Horizontais(palavras));
        var linhaGrade = linhasHorizontais.FirstOrDefault(l =>
            l.Any(p => Norm(p) == "DATA") && l.Any(p => Norm(p) == "DIA"));

        // Texto em ordem de leitura (linha a linha, da esquerda para a direita), só letras e dígitos: para achar nomes.
        var textoLimpo = " " + string.Join(' ', linhas
            .Select(l => string.Join(' ', l.OrderBy(p => p.BoundingBox.Left).Select(p => Texto.Limpar(Destriplicar(p.Text)))))
            .Where(l => l.Length > 0)) + " ";

        var quantidadeCpf = normalizadas.Count(p => p.StartsWith("CPF", StringComparison.Ordinal));
        var datas = textos.Select(t => RegexData().Match(t)).Where(m => m.Success).ToList();
        var cpfs = RegexCpf().Matches(textoJunto).Select(m => SoDigitos(m.Value))
            .Concat(RegexCpfColado().Matches(textoSemEspacos).Select(m => SoDigitos(m.Value)))
            .Concat(RegexOnzeDigitos().Matches(textoJunto).Select(m => m.Value))
            .Distinct()
            .ToList();

        TipoPagina tipo;
        if (linhaGrade is not null && quantidadeCpf > 0)
        {
            tipo = TipoPagina.C;
        }
        else if ((linhaGrade is not null || datas.Count >= 10) && quantidadeCpf == 0)
        {
            tipo = TipoPagina.K;
        }
        else
        {
            tipo = TipoPagina.T;
        }

        string? layout = null;
        IReadOnlyList<(string, double)> cabecalho = [];
        if (linhaGrade is not null)
        {
            layout = linhaGrade.Any(p => RotulosEstendido.Contains(Norm(p))) ? "Estendido" : "Simples";
            cabecalho = linhaGrade.OrderBy(p => p.BoundingBox.Left).Select(p => (Norm(p), Math.Round(p.BoundingBox.Left, 1))).ToList();
        }

        return new InfoPagina(
            pagina.Number,
            tipo,
            layout,
            quantidadeCpf,
            RegexCob().Count(textoJunto),
            RegexSub().Count(textoJunto),
            palavras.Count,
            cabecalho,
            normalizadas.Where(p => p.Length > 0).ToHashSet(),
            datas.Select(m => $"{m.Groups["mes"].Value}/{m.Groups["ano"].Value}").ToList(),
            textoJunto,
            textoSemEspacos,
            textoLimpo,
            cpfs,
            tipo == TipoPagina.C ? cpfs.FirstOrDefault() : null,
            tipo == TipoPagina.C ? ExtrairNome(linhasHorizontais) : null);
    }

    /// <summary>Palavras à direita do rótulo "NOME", na mesma linha, até o próximo rótulo. Só para contagem.</summary>
    private static string? ExtrairNome(List<List<Word>> linhas)
    {
        foreach (var linha in linhas)
        {
            var ordenada = linha.OrderBy(p => p.BoundingBox.Left).ToList();
            var indice = ordenada.FindIndex(p => Norm(p) is "NOME" or "NOME:");
            if (indice < 0)
            {
                continue;
            }

            var partes = ordenada.Skip(indice + 1)
                .Select(Norm)
                .Where(p => p != ":")
                .TakeWhile(p => !p.EndsWith(':') && p is not ("MATRICULA" or "CARGO" or "CPF" or "ADMISSAO" or "CTPS"))
                .ToList();

            var nome = Texto.Limpar(string.Join(' ', partes));
            return nome.Contains(' ', StringComparison.Ordinal) ? nome : null;
        }

        return null;
    }

    private static void ImprimirResumo(List<InfoPagina> paginas)
    {
        Console.WriteLine($"Páginas: {paginas.Count}");
        foreach (var tipo in Enum.GetValues<TipoPagina>())
        {
            Console.WriteLine($"  {tipo} ({Descricao(tipo)}): {paginas.Count(p => p.Tipo == tipo)}");
        }

        var meses = paginas.SelectMany(p => p.MesesDasDatas).GroupBy(m => m).OrderByDescending(g => g.Count()).Take(4);
        Console.WriteLine($"Mês/ano das datas no PDF (mais frequentes): {string.Join("; ", meses.Select(g => $"{g.Key} ({g.Count()})"))}");
    }

    private static void ImprimirCartoes(List<InfoPagina> paginas)
    {
        var cartoes = paginas.Where(p => p.Tipo == TipoPagina.C).ToList();

        Console.WriteLine();
        Console.WriteLine($"Cartões (páginas C): {cartoes.Count}");
        Console.WriteLine($"  Layout Simples: {cartoes.Count(c => c.Layout == "Simples")}; Estendido: {cartoes.Count(c => c.Layout == "Estendido")}");
        Console.WriteLine($"  Cartões com CPF lido no texto: {cartoes.Count(c => c.CpfDoCartao is not null)}; CPFs distintos: {cartoes.Select(c => c.CpfDoCartao).Where(c => c is not null).Distinct().Count()}");
        Console.WriteLine($"  Cartões com nome lido após o rótulo NOME (2+ palavras): {cartoes.Count(c => c.NomeDoCartao is not null)}");

        // Marcadores da assinatura, sem espaços. Além do negrito em trincas (já desfeito), alguns cartões vêm com
        // cada letra DOBRADA ("IICCPP--BBRRAASSIILL"): conta as duas formas.
        foreach (var marcador in new[] { "ASSINADODIGITALMENTE", "ICP-BRASIL", "HASH:" })
        {
            var dobrado = string.Concat(marcador.Select(c => $"{c}{c}"));
            var normal = cartoes.Where(c => c.TextoSemEspacos.Contains(marcador, StringComparison.Ordinal)).ToList();
            var soDobrado = cartoes.Where(c => !c.TextoSemEspacos.Contains(marcador, StringComparison.Ordinal)
                                               && c.TextoSemEspacos.Contains(dobrado, StringComparison.Ordinal)).Select(c => c.Numero).ToList();
            var sem = cartoes.Where(c => !c.TextoSemEspacos.Contains(marcador, StringComparison.Ordinal)
                                         && !c.TextoSemEspacos.Contains(dobrado, StringComparison.Ordinal)).Select(c => c.Numero).ToList();
            Console.WriteLine($"  Cartões com '{marcador}': {normal.Count}; só com letras dobradas: {soDobrado.Count} (págs. {Texto.Intervalos(soDobrado)}); " +
                              $"sem nenhum: {sem.Count} (págs. {Texto.Intervalos(sem)})");
        }

        Console.WriteLine($"  'Cob.:' {cartoes.Sum(p => p.Cob)} ocorrência(s) em {cartoes.Count(p => p.Cob > 0)} cartão(ões); " +
                          $"'Sub.:' {cartoes.Sum(p => p.Sub)} ocorrência(s) em {cartoes.Count(p => p.Sub > 0)} cartão(ões)");
    }

    private static void ImprimirPaginasNaoCartao(List<InfoPagina> paginas)
    {
        var grupos = new List<List<InfoPagina>>();
        foreach (var pagina in paginas.Where(p => p.Tipo != TipoPagina.C))
        {
            if (grupos.Count > 0 && grupos[^1][^1].Numero == pagina.Numero - 1)
            {
                grupos[^1].Add(pagina);
            }
            else
            {
                grupos.Add([pagina]);
            }
        }

        var ultimoCartao = paginas.LastOrDefault(p => p.Tipo == TipoPagina.C)?.Numero ?? 0;
        var naoCartao = paginas.Where(p => p.Tipo != TipoPagina.C).ToList();

        Console.WriteLine();
        Console.WriteLine($"Páginas que não são cartão (K, V, T, E): {naoCartao.Count}");
        Console.WriteLine($"  Grupos de páginas consecutivas (sem cartão no meio): {grupos.Count}; tamanhos: {string.Join(", ", grupos.Select(g => g.Count))}");
        Console.WriteLine($"  Antes do último cartão (pág. {ultimoCartao}): {naoCartao.Count(p => p.Numero < ultimoCartao)}; depois: {naoCartao.Count(p => p.Numero > ultimoCartao)}");

        var textos = paginas.Where(p => p.Tipo is TipoPagina.T or TipoPagina.K).ToList();
        Console.WriteLine($"  Páginas T/K por quantidade de palavras: <10: {textos.Count(p => p.Palavras < 10)}; " +
                          $"10-99: {textos.Count(p => p.Palavras is >= 10 and < 100)}; 100+: {textos.Count(p => p.Palavras >= 100)}");
    }

    private enum Origem { Cpf, Nome, NomeParcial, Posicao }

    private enum Motivo { SemTexto, SemCandidato, Ambigua }

    /// <summary>Dono é uma chave só em memória ("C12" = 13º cartão; "P:..." = nome só da planilha). Nunca impressa.</summary>
    private sealed record Sugestao(int Pagina, bool TemTexto, Origem? Origem, string? Dono, Motivo? Motivo);

    /// <summary>
    /// Aplica a regra aprovada em 03/12 (docs/02 seção 3.5-A), parando no primeiro resultado único:
    /// 1. CPF de exatamente um cartão; 2. nome limpo de exatamente um colaborador (cartões + planilha);
    /// 3. primeiro e último nome de exatamente um colaborador, como palavras inteiras (NomeParcial);
    /// 4. página entre dois cartões → dono do cartão anterior; 5. senão SemSugestao.
    /// O nome tem de aparecer como palavras inteiras; se um nome achado está contido em outro também achado, fica o mais longo.
    /// Só imprime contagens.
    /// </summary>
    private static void ImprimirDonosDasPaginasAnexas(List<InfoPagina> paginas)
    {
        var cartoes = paginas.Where(p => p.Tipo == TipoPagina.C).ToList();
        var porCpf = cartoes.Select((c, i) => (c.CpfDoCartao, Chave: $"C{i}"))
            .Where(x => x.CpfDoCartao is not null)
            .GroupBy(x => x.CpfDoCartao!)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Chave).ToHashSet());

        // Nome limpo → donos possíveis. Nome de cartão aponta para o cartão; nome que só existe na planilha, para a linha.
        var porNome = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        for (var i = 0; i < cartoes.Count; i++)
        {
            if (cartoes[i].NomeDoCartao is { Length: >= TamanhoMinimoNome } nome)
            {
                Adicionar(porNome, nome, $"C{i}");
            }
        }

        var nomesDeCartao = porNome.Count;
        foreach (var nome in InspecaoPlanilha.NomesEmMemoria.Where(n => n.Length >= TamanhoMinimoNome).Distinct(StringComparer.Ordinal))
        {
            if (!porNome.ContainsKey(nome))
            {
                Adicionar(porNome, nome, $"P:{nome}");
            }
        }

        // NomeParcial: primeiro e último nome como palavras inteiras na página (não precisam estar juntos).
        var primeiroEUltimo = porNome.ToDictionary(
            kv => kv.Key,
            kv => (Primeiro: $" {kv.Key.Split(' ')[0]} ", Ultimo: $" {kv.Key.Split(' ')[^1]} "),
            StringComparer.Ordinal);

        var primeiroCartao = cartoes.FirstOrDefault()?.Numero ?? 0;
        var ultimoCartao = cartoes.LastOrDefault()?.Numero ?? 0;
        var sugestoes = new List<Sugestao>();
        var cpfDeVariosCartoes = 0;
        var cpfENomeConcordam = 0;
        var cpfENomeDivergem = 0;

        foreach (var pagina in paginas.Where(p => p.Tipo != TipoPagina.C))
        {
            var temTexto = pagina.Tipo != TipoPagina.V && pagina.TextoLimpo.Trim().Length > 0;
            var viaCpf = pagina.CpfsNoTexto.Where(porCpf.ContainsKey).SelectMany(c => porCpf[c]).ToHashSet();
            var achados = porNome.Keys.Where(n => pagina.TextoLimpo.Contains($" {n} ", StringComparison.Ordinal)).ToList();
            achados = achados.Where(n => !achados.Any(m => m.Length > n.Length && m.Contains(n, StringComparison.Ordinal))).ToList();
            var viaNome = achados.SelectMany(n => porNome[n]).ToHashSet();
            var viaParcial = primeiroEUltimo
                .Where(kv => pagina.TextoLimpo.Contains(kv.Value.Primeiro, StringComparison.Ordinal)
                    && pagina.TextoLimpo.Contains(kv.Value.Ultimo, StringComparison.Ordinal))
                .SelectMany(kv => porNome[kv.Key])
                .ToHashSet();

            if (viaCpf.Count > 1)
            {
                cpfDeVariosCartoes++;
            }

            if (viaCpf.Count == 1 && viaNome.Count > 0)
            {
                if (viaNome.SetEquals(viaCpf)) cpfENomeConcordam++;
                else cpfENomeDivergem++;
            }

            if (viaCpf.Count == 1)
            {
                sugestoes.Add(new(pagina.Numero, temTexto, Origem.Cpf, viaCpf.Single(), null));
            }
            else if (viaNome.Count == 1)
            {
                sugestoes.Add(new(pagina.Numero, temTexto, Origem.Nome, viaNome.Single(), null));
            }
            else if (viaParcial.Count == 1)
            {
                sugestoes.Add(new(pagina.Numero, temTexto, Origem.NomeParcial, viaParcial.Single(), null));
            }
            else if (pagina.Numero > primeiroCartao && pagina.Numero < ultimoCartao)
            {
                var anterior = cartoes.FindLastIndex(c => c.Numero < pagina.Numero);
                sugestoes.Add(new(pagina.Numero, temTexto, Origem.Posicao, $"C{anterior}", null));
            }
            else
            {
                var ambigua = viaCpf.Count > 1 || viaNome.Count > 1 || viaParcial.Count > 1;
                var motivo = !temTexto ? Motivo.SemTexto : ambigua ? Motivo.Ambigua : Motivo.SemCandidato;
                sugestoes.Add(new(pagina.Numero, temTexto, null, null, motivo));
            }
        }

        var comTexto = sugestoes.Where(s => s.TemTexto).ToList();
        var semSugestao = sugestoes.Where(s => s.Origem is null).ToList();

        Console.WriteLine();
        Console.WriteLine("Dono sugerido das páginas anexas, pela regra aprovada em 03/12 (só contagens):");
        Console.WriteLine($"  Nomes candidatos: {porNome.Count} ({nomesDeCartao} de cartão; {porNome.Count - nomesDeCartao} só da planilha); CPFs de cartão: {porCpf.Count}");
        Console.WriteLine($"  Páginas anexas: {sugestoes.Count}; com texto: {comTexto.Count}; sem texto: {sugestoes.Count - comTexto.Count}");
        Console.WriteLine($"  Sugerido por Cpf: {sugestoes.Count(s => s.Origem == Origem.Cpf)}; " +
                          $"por Nome: {sugestoes.Count(s => s.Origem == Origem.Nome)} " +
                          $"(dos quais por nome só da planilha: {sugestoes.Count(s => s.Origem == Origem.Nome && s.Dono!.StartsWith("P:", StringComparison.Ordinal))}); " +
                          $"por NomeParcial: {sugestoes.Count(s => s.Origem == Origem.NomeParcial)}; " +
                          $"por Posicao: {sugestoes.Count(s => s.Origem == Origem.Posicao)}");
        Console.WriteLine($"  SemSugestao: {semSugestao.Count} (sem texto: {semSugestao.Count(s => s.Motivo == Motivo.SemTexto)}; " +
                          $"com texto e sem candidato: {semSugestao.Count(s => s.Motivo == Motivo.SemCandidato)}; " +
                          $"ambíguas: {semSugestao.Count(s => s.Motivo == Motivo.Ambigua)})");
        Console.WriteLine($"  Conferência do CPF: CPF de 2+ cartões: {cpfDeVariosCartoes}; CPF único e nome do mesmo dono: {cpfENomeConcordam}; " +
                          $"CPF único e nome de outro dono: {cpfENomeDivergem}");

        var problematicas = comTexto.Count(s => s.Origem is null);
        var percentual = comTexto.Count == 0 ? 0 : 100.0 * problematicas / comTexto.Count;
        Console.WriteLine($"  LIMITE DA COORDENAÇÃO: páginas COM TEXTO ambíguas ou sem sugestão: {problematicas} de {comTexto.Count} ({percentual:0.0}%) → " +
                          (percentual > 50 ? "ACIMA de 50%: parar e avisar" : "dentro do limite (até 50%)"));

        var donos = sugestoes.Where(s => s.Dono is not null).Select(s => s.Dono!).Distinct().ToList();
        Console.WriteLine($"  Donos distintos sugeridos: {donos.Count} ({donos.Count(d => d.StartsWith('C'))} com cartão; {donos.Count(d => d.StartsWith('P'))} só na planilha)");

        // Ordem: as páginas anexas seguem a ordem dos cartões? Só entre páginas com dono de cartão.
        var sequencia = sugestoes.Where(s => s.Dono is not null && s.Dono.StartsWith('C')).Select(s => int.Parse(s.Dono![1..])).ToList();
        var sobe = sequencia.Zip(sequencia.Skip(1)).Count(x => x.Second > x.First);
        var repete = sequencia.Zip(sequencia.Skip(1)).Count(x => x.Second == x.First);
        var desce = sequencia.Zip(sequencia.Skip(1)).Count(x => x.Second < x.First);
        Console.WriteLine($"  Ordem do dono entre páginas sugeridas seguidas: sobe {sobe}, repete {repete}, desce {desce}");

        // Itens de PaginaAnexaDto: junta só páginas consecutivas com o MESMO dono sugerido; sem sugestão = 1 página por item.
        var itens = new List<int>();
        Sugestao? previa = null;
        foreach (var s in sugestoes)
        {
            if (previa is not null && s.Dono is not null && s.Dono == previa.Dono && s.Pagina == previa.Pagina + 1)
            {
                itens[^1]++;
            }
            else
            {
                itens.Add(1);
            }

            previa = s;
        }

        Console.WriteLine($"  Itens de página anexa (PaginaAnexaDto): {itens.Count}; páginas por item: " +
                          string.Join("; ", itens.GroupBy(t => t).OrderBy(g => g.Key).Select(g => $"{g.Key} pág.: {g.Count()}")));
    }

    private static void Adicionar(Dictionary<string, HashSet<string>> porNome, string nome, string chave)
    {
        if (!porNome.TryGetValue(nome, out var donos))
        {
            porNome[nome] = donos = [];
        }

        donos.Add(chave);
    }

    private static void ImprimirSequencia(List<InfoPagina> paginas)
    {
        var partes = new List<string>();
        var i = 0;
        while (i < paginas.Count)
        {
            var tipo = paginas[i].Tipo;
            var j = i;
            while (j < paginas.Count && paginas[j].Tipo == tipo)
            {
                j++;
            }

            partes.Add(j - i == 1 ? $"{tipo}" : $"{tipo}x{j - i}");
            i = j;
        }

        Console.WriteLine();
        Console.WriteLine("Sequência compacta das páginas (CxN = N páginas seguidas do tipo C):");
        Console.WriteLine($"  {string.Join(' ', partes)}");
    }

    private static void ImprimirCabecalhoDaGrade(List<InfoPagina> paginas)
    {
        Console.WriteLine();
        Console.WriteLine("Cabeçalho da grade (rótulos em pelo menos metade dos cartões do layout), x mín-máx:");
        foreach (var layout in paginas.Where(p => p.Tipo == TipoPagina.C && p.Layout is not null).GroupBy(p => p.Layout!))
        {
            var total = layout.Count();
            var rotulos = layout
                .SelectMany(p => p.CabecalhoGrade)
                .GroupBy(r => r.Rotulo)
                .Where(g => g.Count() >= total * FracaoVocabulario)
                .OrderBy(g => g.Min(r => r.X));

            Console.WriteLine($"  {layout.Key} ({total} cartões):");
            foreach (var g in rotulos)
            {
                Console.WriteLine($"    {g.Key,-14} x {g.Min(r => r.X):0.0}-{g.Max(r => r.X):0.0} ({g.Count()} cartões)");
            }
        }
    }

    private static void ImprimirVocabulario(List<InfoPagina> paginas)
    {
        var cartoes = paginas.Where(p => p.Tipo == TipoPagina.C).ToList();
        Console.WriteLine();
        if (cartoes.Count < 10)
        {
            Console.WriteLine("Vocabulário estrutural: menos de 10 cartões identificados; omitido para não arriscar imprimir dados.");
            return;
        }

        var frequentes = cartoes
            .SelectMany(p => p.Vocabulario)
            .Where(p => !RegexTemDigito().IsMatch(p) && p.Length > 1)
            .GroupBy(p => p)
            .Select(g => (Palavra: g.Key, Cartoes: g.Count()))
            .Where(x => x.Cartoes >= cartoes.Count * FracaoVocabulario)
            .OrderByDescending(x => x.Cartoes)
            .ThenBy(x => x.Palavra)
            .Take(150)
            .ToList();

        Console.WriteLine($"Vocabulário estrutural (palavras sem dígitos, 2+ letras, em >= {FracaoVocabulario:P0} das {cartoes.Count} páginas C):");
        Console.WriteLine($"  {string.Join(" | ", frequentes.Select(x => $"{x.Palavra} {100.0 * x.Cartoes / cartoes.Count:0}%"))}");
    }

    /// <summary>"CCCPPPFFF:::" → "CPF:". Só quando TODOS os caracteres vêm em trincas iguais.</summary>
    private static string Destriplicar(string texto)
    {
        if (texto.Length < 3 || texto.Length % 3 != 0)
        {
            return texto;
        }

        for (var i = 0; i < texto.Length; i += 3)
        {
            if (texto[i] != texto[i + 1] || texto[i] != texto[i + 2])
            {
                return texto;
            }
        }

        return string.Concat(Enumerable.Range(0, texto.Length / 3).Select(i => texto[i * 3]));
    }

    private static string Norm(Word palavra) => Texto.Normalizar(Destriplicar(palavra.Text));

    /// <summary>Começo da margem direita: o texto mais à direita do corpo (hora de emissão) começa em x ≈ 547.</summary>
    private const double MargemDireita = 575;

    /// <summary>Palavras do corpo: horizontais e fora da margem direita (onde fica o carimbo vertical).</summary>
    private static List<Word> Horizontais(IEnumerable<Word> palavras) =>
        palavras.Where(DoCorpo).ToList();

    private static bool DoCorpo(Word p) =>
        p.TextOrientation == TextOrientation.Horizontal && p.BoundingBox.Left < MargemDireita;

    private static string SoDigitos(string texto) => new(texto.Where(char.IsDigit).ToArray());

    private static List<List<Word>> AgruparEmLinhas(List<Word> palavras)
    {
        var linhas = new List<List<Word>>();
        foreach (var palavra in palavras.OrderByDescending(p => p.BoundingBox.Bottom))
        {
            var linha = linhas.FirstOrDefault(l => Math.Abs(l[0].BoundingBox.Bottom - palavra.BoundingBox.Bottom) <= ToleranciaLinha);
            if (linha is null)
            {
                linhas.Add([palavra]);
            }
            else
            {
                linha.Add(palavra);
            }
        }

        return linhas;
    }

    private static string Descricao(TipoPagina tipo) => tipo switch
    {
        TipoPagina.C => "início de cartão",
        TipoPagina.K => "grade ou 10+ datas, sem CPF",
        TipoPagina.V => "sem texto",
        TipoPagina.T => "texto fora do layout",
        _ => "erro de leitura",
    };

    [GeneratedRegex(@"\b\d{2}/(?<mes>\d{2})/(?<ano>\d{4})\b")]
    private static partial Regex RegexData();

    [GeneratedRegex(@"\b\d{3}\.\d{3}\.\d{3}-\d{2}\b")]
    private static partial Regex RegexCpf();

    [GeneratedRegex(@"(?<!\d)\d{11}(?!\d)")]
    private static partial Regex RegexOnzeDigitos();

    /// <summary>CPF formatado no texto sem espaços (pega "123.456.789 - 10" quebrado em palavras).</summary>
    [GeneratedRegex(@"(?<![\d.])\d{3}\.\d{3}\.\d{3}-\d{2}(?!\d)")]
    private static partial Regex RegexCpfColado();

    [GeneratedRegex(@"\bCOB\.\s*:")]
    private static partial Regex RegexCob();

    [GeneratedRegex(@"\bSUB\.\s*:")]
    private static partial Regex RegexSub();

    [GeneratedRegex(@"\d")]
    private static partial Regex RegexTemDigito();
}
