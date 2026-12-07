using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Importacao.Vinculos;

/// <summary>
/// Q26 (coordenação, 07/12): quantas das páginas anexas SEM sugestão ganhariam uma com as técnicas do Conferidor
/// (docs/03 seção 6)? Medição com o PDF REAL de agosto (dados-locais/, fora do Git). Só CONTAGENS na saída.
/// As técnicas são prototipadas aqui, no teste; nada entra no código de produção antes da aprovação.
/// </summary>
public sealed class Q26BuscaToleranteArquivoRealTests(ITestOutputHelper saida)
{
    private static readonly HashSet<string> Stop = ["DE", "DA", "DO", "DAS", "DOS", "E", "D"];

    [FactSkipSemDadosLocais(DadosLocais.PontoAgosto)]
    public void Mede_quantas_paginas_sem_sugestao_ganham_dono_com_as_tecnicas_do_conferidor()
    {
        using var pdf = File.OpenRead(DadosLocais.Caminho(DadosLocais.PontoAgosto));
        var ponto = InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(pdf));

        var porCpf = ponto.Cartoes.GroupBy(c => c.Cpf!).ToDictionary(g => g.Key, _ => Guid.NewGuid());
        var candidatos = ponto.Cartoes.GroupBy(c => c.Cpf!)
            .Select(g => new CandidatoColaborador(porCpf[g.Key], g.First().Nome ?? string.Empty, g.Key,
                g.Select(c => c.Matricula).OfType<string>().ToList(), []))
            .ToList();
        var atual = VinculadorPaginas.Sugerir(
            ponto.PaginasNaoCartao, ponto.Cartoes.Select(c => new CartaoComDono(c.Pagina, porCpf[c.Cpf!])).ToList(), candidatos).Paginas;

        var nomes = candidatos.ToDictionary(c => c.Id, c => TextoPdf.Limpar(c.Nome));
        var textos = ponto.PaginasNaoCartao.ToDictionary(p => p.Pagina, p => p);
        var semSugestaoComTexto = atual.Where(p => p.TemTexto && p.ColaboradorId is null).ToList();
        var scans = atual.Where(p => !p.TemTexto && p.ColaboradorId is null).ToList();

        // 1) Busca tolerante nas páginas com texto e sem sugestão. Variante A = regra do Conferidor; B = exige 1º e último nome.
        var ganhoA = 0; var empateA = 0; var ganhoB = 0; var empateB = 0;
        var donoA = new Dictionary<int, Guid>();
        foreach (var s in semSugestaoComTexto)
        {
            var pagina = Preparar(textos[s.Pagina].TextoLimpo);
            var (a, b) = Melhores(nomes, pagina, estrita: false);
            if (a.Count == 1) { ganhoA++; donoA[s.Pagina] = a[0]; } else if (a.Count > 1) { empateA++; }

            var (e, _) = Melhores(nomes, pagina, estrita: true);
            if (e.Count == 1) { ganhoB++; } else if (e.Count > 1) { empateB++; }
        }

        // 2) Ordem alfabética: dono conhecido = sugestão atual ou ganho da variante A; cada scan entre dois vizinhos.
        var dono = atual.Where(p => p.ColaboradorId is not null).ToDictionary(p => p.Pagina, p => p.ColaboradorId!.Value);
        foreach (var (pag, id) in donoA) { dono[pag] = id; }
        var ordenadas = dono.OrderBy(d => d.Key).ToList();
        var pares = 0; var ok = 0;
        for (var i = 1; i < ordenadas.Count; i++)
        {
            pares++;
            if (string.CompareOrdinal(nomes[ordenadas[i].Value], nomes[ordenadas[i - 1].Value]) >= 0) { ok++; }
        }

        var alfabetica = ordenadas.Count > 4 && pares > 0 && ok / (double)pares >= 0.8;
        var scansComIntervalo = 0; var scansMesmoDono = 0; var faixas = new List<int>();
        foreach (var s in scans)
        {
            var antes = ordenadas.LastOrDefault(d => d.Key < s.Pagina);
            var depois = ordenadas.FirstOrDefault(d => d.Key > s.Pagina);
            if (antes.Value == Guid.Empty || depois.Value == Guid.Empty) { continue; }

            var nA = nomes[antes.Value]; var nD = nomes[depois.Value];
            if (string.CompareOrdinal(nA, nD) > 0) { continue; }

            scansComIntervalo++;
            if (antes.Value == depois.Value) { scansMesmoDono++; }
            faixas.Add(nomes.Values.Count(n => string.CompareOrdinal(n, nA) >= 0 && string.CompareOrdinal(n, nD) <= 0));
        }

        saida.WriteLine($"PÁGINAS SEM SUGESTÃO: com texto {semSugestaoComTexto.Count}; scans {scans.Count}; total {semSugestaoComTexto.Count + scans.Count}");
        saida.WriteLine($"BUSCA TOLERANTE (regra do Conferidor): ganham dono único {ganhoA}; empate entre candidatos {empateA}; " +
                        $"sem candidato {semSugestaoComTexto.Count - ganhoA - empateA}");
        saida.WriteLine($"BUSCA TOLERANTE ESTRITA (1º e último nome batem): ganham dono único {ganhoB}; empate {empateB}; " +
                        $"sem candidato {semSugestaoComTexto.Count - ganhoB - empateB}");
        saida.WriteLine($"ORDEM ALFABÉTICA: páginas com dono {ordenadas.Count}; pares em ordem {ok}/{pares}; arquivo alfabético: {alfabetica}");
        saida.WriteLine($"  Scans entre dois vizinhos em ordem: {scansComIntervalo} (mesmo dono dos dois lados: {scansMesmoDono}); " +
                        $"candidatos possíveis por scan, faixas: 1: {faixas.Count(f => f == 1)}; 2-3: {faixas.Count(f => f is 2 or 3)}; " +
                        $"4-10: {faixas.Count(f => f is >= 4 and <= 10)}; mais de 10: {faixas.Count(f => f > 10)}");

        (ganhoA + empateA).ShouldBeGreaterThanOrEqualTo(0); // medição; sem valores fixados até a aprovação
    }

    // ---------- Protótipo das técnicas do Conferidor ----------

    private sealed record Pagina(HashSet<string> Palavras, string Colada);

    private static Pagina Preparar(string textoLimpo)
    {
        var palavras = textoLimpo.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return new Pagina(palavras.ToHashSet(StringComparer.Ordinal), string.Concat(palavras));
    }

    private static double Token(string tok, Pagina pg)
    {
        if (pg.Palavras.Contains(tok)) { return 1; }
        if (tok.Length >= 5)
        {
            foreach (var w in pg.Palavras)
            {
                if (Math.Abs(w.Length - tok.Length) <= 1 && w[0] == tok[0] && Levenshtein(w, tok) <= 1) { return 0.8; }
            }

            if (pg.Colada.Contains(tok, StringComparison.Ordinal)) { return 0.7; }
        }

        return 0;
    }

    /// <summary>Candidatos de maior nota que passam na regra de aceitação (vários = empate).</summary>
    private static (List<Guid> Melhores, double Nota) Melhores(Dictionary<Guid, string> nomes, Pagina pg, bool estrita)
    {
        var melhores = new List<Guid>(); var melhor = 0.0;
        foreach (var (id, nome) in nomes)
        {
            var toks = nome.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(t => t.Length > 1 && !Stop.Contains(t)).ToList();
            if (toks.Count == 0) { continue; }

            var notas = toks.Select(t => Token(t, pg)).ToList();
            var nota = notas.Sum() / toks.Count;
            var aceita = notas[0] > 0 && nota >= 0.6 && toks.Count >= 2 || nota >= 0.85;
            if (estrita) { aceita &= toks.Count >= 2 && notas[0] > 0 && notas[^1] > 0 && nota >= 0.6; }
            if (!aceita) { continue; }

            if (nota > melhor + 1e-9) { melhor = nota; melhores = [id]; }
            else if (Math.Abs(nota - melhor) <= 1e-9) { melhores.Add(id); }
        }

        return (melhores, melhor);
    }

    private static int Levenshtein(string a, string b)
    {
        var p = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var c = new int[b.Length + 1]; c[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                c[j] = Math.Min(Math.Min(p[j] + 1, c[j - 1] + 1), p[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }

            p = c;
        }

        return p[b.Length];
    }
}
