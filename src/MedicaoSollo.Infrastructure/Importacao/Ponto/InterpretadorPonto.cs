using System.Globalization;
using System.Text.RegularExpressions;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

/// <summary>
/// Camada 2 do leitor do ponto: páginas de palavras posicionadas → cartões, dias e páginas anexas.
/// Código puro (sem PdfPig), testado com fixtures JSON de dados fictícios.
/// <para>
/// Formato do Tirvu levantado na etapa 2 (passo 4) só com a forma mascarada do PDF real:
/// <list type="bullet">
/// <item>cartão = página com o cabeçalho da grade (DATA, DIA…) e o rótulo CPF; um cartão por página;</item>
/// <item>colunas ancoradas no x de cada rótulo do cabeçalho da grade; layout Estendido se houver CARGA, (-), (+)…;</item>
/// <item>uma linha por dia, começando por dd/mm/aaaa; a observação nunca quebra linha;</item>
/// <item>rodapé lido por rótulo e bloco de x (esquerda, meio, direita), nunca por linha: o y dos valores varia;</item>
/// <item>assinatura = carimbo girado na margem direita com "ASSINADO DIGITALMENTE".</item>
/// </list>
/// </para>
/// Avisos citam só página, linha e data: nunca nome, CPF ou texto do PDF.
/// </summary>
public static partial class InterpretadorPonto
{
    private const double ToleranciaLinha = 2.0;
    private const double ToleranciaColuna = 3.0;

    /// <summary>Blocos do rodapé: rótulos começam em x ≈ 14, 227 e 425 nos dois layouts.</summary>
    private const double InicioMeioRodape = 220;
    private const double InicioDireitaRodape = 420;

    private static readonly HashSet<string> RotulosCabecalho =
        ["EMPRESA", "CNPJ", "NOME", "MATRICULA", "CARGO", "CTPS", "JORNADA", "ADMISSAO", "LOTACAO", "CPF"];

    private static readonly HashSet<string> RotulosEstendido = ["CARGA", "(-)", "(+)", "H.E.", "B.H.", "B.SALDO"];

    private sealed record Linha(double Y, IReadOnlyList<PalavraPdf> Palavras)
    {
        public string Texto => string.Join(' ', Palavras.Select(p => p.Texto));
    }

    private sealed record Coluna(string Rotulo, double X);

    public static ResultadoLeituraPonto Interpretar(IReadOnlyList<PaginaPdf> paginas)
    {
        var cartoes = new List<CartaoLido>();
        var outras = new List<PaginaNaoCartao>();
        var avisos = new List<AvisoPonto>();

        if (paginas.All(p => p.Palavras.Count == 0 && p.PalavrasGiradas.Count == 0))
        {
            avisos.Add(new AvisoPonto(CodigosAvisoPonto.NaoPdfTexto, null, null,
                "Nenhuma página do PDF tem texto extraível. Envie o arquivo original emitido pelo sistema de ponto, não um scan."));
        }

        foreach (var pagina in paginas)
        {
            var linhas = AgruparEmLinhas(pagina.Palavras);
            var iGrade = linhas.FindIndex(EhCabecalhoDaGrade);
            var temCpf = pagina.Palavras.Any(p => TextoPdf.Norm(p.Texto).StartsWith("CPF", StringComparison.Ordinal));
            if (iGrade < 0 || !temCpf)
            {
                outras.Add(LerPaginaNaoCartao(pagina, linhas));
                continue;
            }

            var cartao = LerCartao(pagina, linhas, iGrade, avisos);
            if (cartao is null)
            {
                continue;
            }

            cartoes.Add(cartao);
            if (!cartao.Assinado)
            {
                avisos.Add(new AvisoPonto(CodigosAvisoPonto.SemAssinatura, pagina.Numero, null,
                    $"Pág. {pagina.Numero}: cartão sem a linha 'Arquivo assinado digitalmente'."));
            }
        }

        return new ResultadoLeituraPonto(paginas.Count, cartoes, outras, avisos);
    }

    // ------------------------------------------------------------------ cartão

    private static CartaoLido? LerCartao(PaginaPdf pagina, List<Linha> linhas, int iGrade, List<AvisoPonto> avisos)
    {
        var n = pagina.Numero;
        var colunas = linhas[iGrade].Palavras.Select(p => new Coluna(TextoPdf.Norm(p.Texto), p.X)).ToList();
        var layout = colunas.Any(c => RotulosEstendido.Contains(c.Rotulo)) ? LayoutCartao.Estendido : LayoutCartao.Simples;

        var acima = linhas.Take(iGrade).ToList();
        var campos = LerCampos(acima);
        var cpf = campos.GetValueOrDefault("CPF") is { } textoCpf && RegexCpf().Match(textoCpf) is { Success: true } m
            ? CpfCanonico(m.Value)
            : null;
        if (cpf is null)
        {
            avisos.Add(Ilegivel(n, null, $"Pág. {n}: não foi possível ler o CPF do cartão."));
            return null;
        }

        var (inicio, fim) = LerPeriodo(acima);

        var dias = new List<DiaLido>();
        var ultimaLinhaDeDia = iGrade;
        var posicao = 0;
        for (var i = iGrade + 1; i < linhas.Count; i++)
        {
            if (!RegexDataGrade().IsMatch(linhas[i].Palavras[0].Texto))
            {
                continue;
            }

            posicao++;
            ultimaLinhaDeDia = i;
            if (LerDia(n, posicao, linhas[i], colunas, avisos) is { } dia)
            {
                dias.Add(dia);
            }
        }

        if (inicio is { } a && fim is { } b && dias.Count != b.DayNumber - a.DayNumber + 1)
        {
            avisos.Add(Ilegivel(n, null, $"Pág. {n}: li {dias.Count} de {b.DayNumber - a.DayNumber + 1} dias da grade."));
        }
        else if (dias.Count == 0)
        {
            avisos.Add(Ilegivel(n, null, $"Pág. {n}: não foi possível ler a grade do cartão."));
        }

        return new CartaoLido(
            n,
            layout,
            Valor(campos, "NOME"),
            Valor(campos, "MATRICULA"),
            Valor(campos, "CARGO"),
            cpf,
            LerData(Valor(campos, "ADMISSAO")),
            Valor(campos, "LOTACAO"),
            Valor(campos, "JORNADA"),
            inicio,
            fim,
            Assinado(pagina),
            LerRodape(linhas.Skip(ultimaLinhaDeDia + 1).ToList()),
            dias);
    }

    /// <summary>
    /// Campos "RÓTULO : valor" acima da grade. Numa linha pode haver dois campos ("NOME : … MATRICULA : …"):
    /// o valor de um vai até o próximo rótulo conhecido seguido de ":".
    /// </summary>
    private static Dictionary<string, string> LerCampos(IEnumerable<Linha> linhas)
    {
        var campos = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var linha in linhas)
        {
            string? atual = null;
            var valor = new List<string>();
            var palavras = linha.Palavras;
            for (var i = 0; i < palavras.Count; i++)
            {
                var norm = TextoPdf.Norm(palavras[i].Texto);
                var rotulo = norm.TrimEnd(':');
                var colado = norm.EndsWith(':');
                var seguido = i + 1 < palavras.Count && palavras[i + 1].Texto.Trim() == ":";
                if (RotulosCabecalho.Contains(rotulo) && (colado || seguido) && !campos.ContainsKey(rotulo))
                {
                    Guardar(campos, atual, valor);
                    atual = rotulo;
                    valor = [];
                    if (!colado)
                    {
                        i++; // pula o ":" separado
                    }

                    continue;
                }

                if (atual is not null)
                {
                    valor.Add(palavras[i].Texto);
                }
            }

            Guardar(campos, atual, valor);
        }

        return campos;
    }

    private static void Guardar(Dictionary<string, string> campos, string? rotulo, List<string> valor)
    {
        if (rotulo is not null && !campos.ContainsKey(rotulo))
        {
            campos[rotulo] = string.Join(' ', valor).Trim();
        }
    }

    private static string? Valor(Dictionary<string, string> campos, string rotulo) =>
        campos.GetValueOrDefault(rotulo) is { Length: > 0 } v ? v : null;

    /// <summary>"PERIODO: 01/08/2026 A 31/08/2026 EMITIDO EM …": as duas primeiras datas depois de PERIODO.</summary>
    private static (DateOnly? Inicio, DateOnly? Fim) LerPeriodo(IEnumerable<Linha> linhas)
    {
        foreach (var linha in linhas)
        {
            var texto = TextoPdf.Norm(linha.Texto);
            var indice = texto.IndexOf("PERIODO", StringComparison.Ordinal);
            if (indice < 0)
            {
                continue;
            }

            var datas = RegexData().Matches(texto[indice..]).Select(m => LerData(m.Value)).ToList();
            return datas.Count >= 2 ? (datas[0], datas[1]) : (null, null);
        }

        return (null, null);
    }

    /// <summary>Tem o carimbo girado "Arquivo assinado digitalmente por …" (D1, R13). Lê nas duas ordens.</summary>
    private static bool Assinado(PaginaPdf pagina)
    {
        const string marcador = "ASSINADODIGITALMENTE";
        string Juntar(IEnumerable<PalavraPdf> palavras) =>
            string.Concat(palavras.Select(p => TextoPdf.Norm(p.Texto))).Replace(" ", string.Empty, StringComparison.Ordinal);

        return Juntar(pagina.PalavrasGiradas.OrderByDescending(p => p.Y)).Contains(marcador, StringComparison.Ordinal)
               || Juntar(pagina.PalavrasGiradas.OrderBy(p => p.Y)).Contains(marcador, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ dia

    private static DiaLido? LerDia(int pagina, int posicao, Linha linha, List<Coluna> colunas, List<AvisoPonto> avisos)
    {
        var porColuna = linha.Palavras
            .GroupBy(p => ColunaDe(p, colunas))
            .ToDictionary(g => g.Key, g => g.Select(p => p.Texto).ToList(), StringComparer.Ordinal);
        List<string> Tokens(string rotulo) => porColuna.GetValueOrDefault(rotulo) ?? [];
        string? Texto(string rotulo) => Tokens(rotulo) is { Count: > 0 } t ? string.Join(' ', t) : null;

        if (LerData(Texto("DATA")) is not { } data)
        {
            avisos.Add(Ilegivel(pagina, posicao, $"Pág. {pagina}, linha {posicao} da grade: data ilegível."));
            return null;
        }

        var problemas = new List<string>();
        int? Duracao(string rotulo)
        {
            var texto = Texto(rotulo);
            if (texto is null)
            {
                return null;
            }

            if (Minutos(texto) is { } minutos)
            {
                return minutos;
            }

            problemas.Add(rotulo);
            return null;
        }

        var batidas = LerBatidas(Tokens("HORARIOS"), problemas);
        var carga = Duracao("CARGA");
        var negativo = Duracao("(-)");
        var positivo = Duracao("(+)");
        var horaExtra = Duracao("H.E.");
        var bancoHoras = Duracao("B.H.");
        var bancoSaldo = Duracao("B.SALDO");

        var observacao = Tokens("OBSERVACOES");
        var (motivo, coberturaTipo, coberturaNome) = SepararObservacao(observacao);

        TipoDiaPonto tipoDia;
        TipoOcorrencia? tipoOcorrencia = null;
        var classificacao = OcorrenciasPonto.Classificar(motivo);
        if (classificacao?.Categoria == CategoriaMotivo.Folga)
        {
            tipoDia = TipoDiaPonto.FolgaEscala;
        }
        else if (classificacao?.Categoria == CategoriaMotivo.Feriado)
        {
            tipoDia = TipoDiaPonto.Feriado;
        }
        else if (classificacao?.Tipo is { } tipo)
        {
            tipoDia = TipoDiaPonto.Ocorrencia;
            tipoOcorrencia = tipo;
        }
        else
        {
            // Desconhecido, ou licença sem tipo próprio no docs/02: o fiscal vê o texto em observacaoBruta.
            if (classificacao is not null)
            {
                avisos.Add(new AvisoPonto(CodigosAvisoPonto.OcorrenciaDesconhecida, pagina, posicao,
                    $"Pág. {pagina}, dia {Data(data)}: motivo da observação não reconhecido; guardado como veio no PDF."));
            }

            tipoDia = batidas.Count > 0 ? TipoDiaPonto.Normal : TipoDiaPonto.SemRegistro;
        }

        if (problemas.Count > 0)
        {
            avisos.Add(Ilegivel(pagina, posicao,
                $"Pág. {pagina}, dia {Data(data)}: valor ilegível em {string.Join(", ", problemas.Distinct())}."));
        }

        return new DiaLido(
            posicao,
            data,
            Texto("DIA") ?? string.Empty,
            Texto("POSTO"),
            carga,
            batidas,
            negativo,
            positivo,
            horaExtra,
            bancoHoras,
            bancoSaldo,
            observacao.Count > 0 ? string.Join(' ', observacao) : null,
            motivo,
            coberturaTipo,
            coberturaNome,
            tipoDia,
            tipoOcorrencia);
    }

    /// <summary>Coluna de uma palavra: o último rótulo do cabeçalho da grade que começa à esquerda dela.</summary>
    private static string ColunaDe(PalavraPdf palavra, List<Coluna> colunas) =>
        colunas.LastOrDefault(c => c.X <= palavra.X + ToleranciaColuna)?.Rotulo ?? colunas[0].Rotulo;

    /// <summary>"08:00 / 12:00* / 13:00 / 17:00": até 4 batidas, "*" = ajuste. Batidas ímpares só são guardadas.</summary>
    private static List<BatidaLida> LerBatidas(IEnumerable<string> tokens, List<string> problemas)
    {
        var batidas = new List<BatidaLida>();
        foreach (var token in tokens.SelectMany(t => t.Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)))
        {
            if (token == "*")
            {
                if (batidas.Count > 0)
                {
                    batidas[^1] = batidas[^1] with { Ajustada = true };
                }

                continue;
            }

            var m = RegexBatida().Match(token);
            if (m.Success && TimeOnly.TryParseExact(m.Groups["hora"].Value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var hora))
            {
                batidas.Add(new BatidaLida(hora, m.Groups["ajuste"].Success));
            }
            else
            {
                problemas.Add("HORARIOS");
            }
        }

        return batidas;
    }

    /// <summary>
    /// "[motivo] [>>] [COB.: nome]" ou "SUB.: nome". Motivo vazio vira null.
    /// "COB.:" e "SUB.:" podem vir colados ao ":" ou ao nome.
    /// </summary>
    internal static (string? Motivo, TipoCoberturaPonto? Tipo, string? Nome) SepararObservacao(IReadOnlyList<string> tokens)
    {
        var indice = -1;
        for (var i = 0; i < tokens.Count; i++)
        {
            var norm = TextoPdf.Norm(tokens[i]);
            if (norm.StartsWith("COB.", StringComparison.Ordinal) || norm.StartsWith("SUB.", StringComparison.Ordinal))
            {
                indice = i;
                break;
            }
        }

        var antes = indice < 0 ? tokens : tokens.Take(indice);
        var motivo = string.Join(' ', antes.Select(t => t.Trim().TrimEnd('>')).Where(t => t.Length > 0)).Trim();

        TipoCoberturaPonto? tipo = null;
        string? nome = null;
        if (indice >= 0)
        {
            tipo = TextoPdf.Norm(tokens[indice]).StartsWith("COB.", StringComparison.Ordinal) ? TipoCoberturaPonto.Cob : TipoCoberturaPonto.Sub;
            var colado = tokens[indice][4..].TrimStart(':').Trim();
            var partes = tokens.Skip(indice + 1).Select(t => t.Trim()).ToList();
            if (partes.Count > 0 && partes[0] == ":")
            {
                partes.RemoveAt(0);
            }

            if (colado.Length > 0)
            {
                partes.Insert(0, colado);
            }

            nome = partes.Count > 0 ? string.Join(' ', partes) : null;
        }

        return (motivo.Length > 0 ? motivo : null, tipo, nome);
    }

    // ------------------------------------------------------------------ rodapé

    private static RodapeLido LerRodape(List<Linha> linhas)
    {
        string Bloco(Func<double, bool> noBloco) =>
            string.Join(' ', linhas.SelectMany(l => l.Palavras.Where(p => noBloco(p.X))).Select(p => TextoPdf.Norm(p.Texto)));

        var esquerda = Bloco(x => x < InicioMeioRodape);
        var direita = Bloco(x => x >= InicioDireitaRodape);

        int? diasTrabalhados = RegexDiasTrabalhados().Match(esquerda) is { Success: true } d ? int.Parse(d.Groups[1].Value, CultureInfo.InvariantCulture) : null;
        int? saldoMes = RegexSaldoMes().Match(direita) is { Success: true } s ? Minutos(s.Groups[1].Value) : null;

        int? faltas = null, injustificadas = null, justificadas = null;
        if (RegexFaltas().Match(direita) is { Success: true } f)
        {
            faltas = int.Parse(f.Groups["total"].Value, CultureInfo.InvariantCulture);
            void Detalhe(Group letra, Group valor)
            {
                if (!letra.Success)
                {
                    return;
                }

                var quantidade = int.Parse(valor.Value, CultureInfo.InvariantCulture);
                if (letra.Value == "I")
                {
                    injustificadas = quantidade;
                }
                else if (letra.Value == "J")
                {
                    justificadas = quantidade;
                }
            }

            Detalhe(f.Groups["l1"], f.Groups["v1"]);
            Detalhe(f.Groups["l2"], f.Groups["v2"]);
        }

        return new RodapeLido(diasTrabalhados, saldoMes, faltas, injustificadas, justificadas);
    }

    // ------------------------------------------------------------------ páginas que não são cartão

    /// <summary>
    /// Datas escritas nas páginas (o mesmo texto e o mesmo critério do <see cref="LerPaginaNaoCartao"/>), só em memória.
    /// Usado pelo PUT da página anexa (v0.8) para ligar a página aos dias sem reprocessar.
    /// </summary>
    public static IReadOnlySet<DiaMes> DatasDasPaginas(IEnumerable<PaginaPdf> paginas) =>
        paginas.SelectMany(p => DatasNoTexto(TextoJunto(p))).ToHashSet();

    private static string TextoJunto(PaginaPdf pagina) =>
        string.Join(' ', pagina.Palavras.Concat(pagina.PalavrasGiradas).Select(p => p.Texto));

    private static PaginaNaoCartao LerPaginaNaoCartao(PaginaPdf pagina, List<Linha> linhas)
    {
        var todas = pagina.Palavras.Concat(pagina.PalavrasGiradas).ToList();
        var juntas = TextoJunto(pagina);
        var semEspacos = string.Concat(todas.Select(p => p.Texto));
        var cpfs = RegexCpf().Matches(juntas)
            .Concat(RegexCpf().Matches(semEspacos))
            .Concat(RegexOnzeDigitos().Matches(juntas))
            .Select(m => CpfCanonico(m.Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var textoLimpo = " " + string.Join(' ', linhas.Select(l => TextoPdf.Limpar(l.Texto)).Where(t => t.Length > 0)) + " ";
        return new PaginaNaoCartao(pagina.Numero, todas.Count > 0, cpfs, textoLimpo, DatasNoTexto(juntas), DatasCompletasNoTexto(juntas),
            TitulosPagina.Detectar(linhas.Select(l => l.Texto))); // 3c-C, B3
    }

    /// <summary>
    /// 3c-B: datas completas "dd/mm/aaaa" (também com "." ou "-", dia e mês com 1 ou 2 dígitos) escritas na página, com a
    /// mesma correção de O, l, I e | do <see cref="DatasNoTexto"/>. Só datas que existem no calendário; sem filtro de mês
    /// (quem usa filtra pelo mês da competência).
    /// </summary>
    internal static IReadOnlyList<DateOnly> DatasCompletasNoTexto(string texto)
    {
        var corrigido = texto.Replace('O', '0').Replace('o', '0').Replace('l', '1').Replace('I', '1').Replace('|', '1');
        var datas = new List<DateOnly>();
        foreach (Match m in RegexDataCompleta().Matches(corrigido))
        {
            var dia = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            var mes = int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture);
            var ano = int.Parse(m.Groups["a"].Value, CultureInfo.InvariantCulture);
            if (mes is >= 1 and <= 12 && ano is >= 1900 and <= 2999 && dia >= 1 && dia <= DateTime.DaysInMonth(ano, mes))
            {
                datas.Add(new DateOnly(ano, mes, dia));
            }
        }

        return datas.Distinct().Order().ToList();
    }

    /// <summary>
    /// Datas "d/mm", "dd.mm" ou "dd-mm" (com ou sem ano) escritas na página, como o dataNaPagina do Conferidor:
    /// antes de procurar, O vira 0 e l, I e | viram 1 (erros comuns de digitação e de texto extraído).
    /// </summary>
    internal static IReadOnlyList<DiaMes> DatasNoTexto(string texto)
    {
        var corrigido = texto.Replace('O', '0').Replace('o', '0').Replace('l', '1').Replace('I', '1').Replace('|', '1');
        return RegexDiaMes().Matches(corrigido)
            .Select(m => (Dia: int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture), Mes: int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture)))
            .Where(x => x.Dia is >= 1 and <= 31 && x.Mes is >= 1 and <= 12)
            .Select(x => new DiaMes(x.Dia, x.Mes))
            .Distinct()
            .ToList();
    }

    // ------------------------------------------------------------------ utilitários

    private static List<Linha> AgruparEmLinhas(IEnumerable<PalavraPdf> palavras)
    {
        var linhas = new List<List<PalavraPdf>>();
        foreach (var palavra in palavras.OrderByDescending(p => p.Y))
        {
            if (linhas.Count > 0 && Math.Abs(linhas[^1][0].Y - palavra.Y) <= ToleranciaLinha)
            {
                linhas[^1].Add(palavra);
            }
            else
            {
                linhas.Add([palavra]);
            }
        }

        return linhas.Select(l => new Linha(l[0].Y, l.OrderBy(p => p.X).ToList())).ToList();
    }

    private static bool EhCabecalhoDaGrade(Linha linha) =>
        linha.Palavras.Any(p => TextoPdf.Norm(p.Texto) == "DATA") && linha.Palavras.Any(p => TextoPdf.Norm(p.Texto) == "DIA");

    private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static DateOnly? LerData(string? texto) =>
        DateOnly.TryParseExact(texto?.Trim(), "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data) ? data : null;

    /// <summary>"08:00", "-01:30", "+12:00", "-176:00:00" → minutos com sinal (segundos ignorados).</summary>
    internal static int? Minutos(string texto)
    {
        var m = RegexDuracao().Match(texto.Trim());
        if (!m.Success)
        {
            return null;
        }

        var total = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture) * 60 + int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture);
        return m.Groups["sinal"].Value == "-" ? -total : total;
    }

    /// <summary>"12345678901" ou "123.456.789-01" → "123.456.789-01". Aceita o final "XX" dos dados anonimizados (D8).</summary>
    internal static string CpfCanonico(string texto)
    {
        var c = new string(texto.Where(ch => char.IsDigit(ch) || ch == 'X').ToArray());
        return c.Length == 11 ? $"{c[..3]}.{c[3..6]}.{c[6..9]}-{c[9..]}" : texto;
    }

    private static AvisoPonto Ilegivel(int pagina, int? linha, string mensagem) =>
        new(CodigosAvisoPonto.CartaoIlegivel, pagina, linha, mensagem);

    [GeneratedRegex(@"(?<![\d.])\d{3}\.\d{3}\.\d{3}-[\dX]{2}(?![\dX])")]
    private static partial Regex RegexCpf();

    [GeneratedRegex(@"(?<!\d)\d{11}(?!\d)")]
    private static partial Regex RegexOnzeDigitos();

    [GeneratedRegex(@"^\d{2}/\d{2}/\d{4}$")]
    private static partial Regex RegexDataGrade();

    [GeneratedRegex(@"\d{2}/\d{2}/\d{4}")]
    private static partial Regex RegexData();

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})\s*[/.\-]\s*(?<m>\d{2})(?!\d)")]
    private static partial Regex RegexDiaMes();

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})\s*[/.\-]\s*(?<m>\d{1,2})\s*[/.\-]\s*(?<a>\d{4})(?!\d)")]
    private static partial Regex RegexDataCompleta();

    [GeneratedRegex(@"^(?<hora>\d{2}:\d{2})(?<ajuste>\*)?$")]
    private static partial Regex RegexBatida();

    [GeneratedRegex(@"^(?<sinal>[+-])?(?<h>\d+):(?<m>\d{2})(?::\d{2})?$")]
    private static partial Regex RegexDuracao();

    [GeneratedRegex(@"DIAS\s+TRABALHADOS\s*:\s*(\d+)")]
    private static partial Regex RegexDiasTrabalhados();

    [GeneratedRegex(@"SALDO\s+MES\s*:\s*([+-]?\d+:\d{2}(?::\d{2})?)")]
    private static partial Regex RegexSaldoMes();

    [GeneratedRegex(@"FALTAS\s*:\s*(?<total>\d+)(?:\s*\(\s*(?<l1>\p{L})\s*=\s*(?<v1>\d+)\s*/\s*(?<l2>\p{L})\s*=\s*(?<v2>\d+)\s*\))?")]
    private static partial Regex RegexFaltas();
}
