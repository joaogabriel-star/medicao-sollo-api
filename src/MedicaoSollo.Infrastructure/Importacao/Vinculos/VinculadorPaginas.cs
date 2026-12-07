using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Importacao.Vinculos;

/// <summary>Página de cartão de ponto e o colaborador dono (pelo CPF do cartão). Usado na regra da posição.</summary>
public sealed record CartaoComDono(int Pagina, Guid ColaboradorId);

/// <summary>Sugestão para uma página anexa (antes de agrupar).</summary>
public sealed record SugestaoPagina(int Pagina, bool TemTexto, Guid? ColaboradorId, OrigemSugestao? Origem, bool Ambigua);

/// <summary>Item da lista de páginas anexas: páginas consecutivas com o MESMO dono sugerido; sem sugestão, uma página.</summary>
public sealed record ItemPaginaAnexa(int PaginaInicial, int PaginaFinal, Guid? ColaboradorSugeridoId, OrigemSugestao? Origem)
{
    public PaginaAnexa Criar(Guid competenciaId, Guid arquivoId)
    {
        var item = new PaginaAnexa(competenciaId, arquivoId, PaginaInicial, PaginaFinal);
        if (ColaboradorSugeridoId is { } colaborador && Origem is { } origem)
        {
            item.Sugerir(colaborador, origem);
        }

        return item;
    }
}

public sealed record ResultadoVinculoPaginas(
    IReadOnlyList<SugestaoPagina> Paginas, IReadOnlyList<ItemPaginaAnexa> Itens, IReadOnlyList<AvisoPonto> Avisos);

/// <summary>
/// Sugere o dono de cada página anexa (docs/02 seção 3.5-A, revisão de 03/12), parando no primeiro nível com
/// resultado ÚNICO:
/// <list type="number">
/// <item>o texto contém o CPF de exatamente um colaborador → Cpf;</item>
/// <item>o texto contém o nome completo (ou um nome alternativo) de exatamente um colaborador → Nome;</item>
/// <item>o texto contém o primeiro e o último nome de exatamente um colaborador, como palavras inteiras → NomeParcial;</item>
/// <item>a página está entre dois cartões → dono do cartão anterior, Posicao;</item>
/// <item>senão (scan, nenhum candidato ou mais de um) → sem sugestão, e a fiscalização escolhe.</item>
/// </list>
/// O texto da página é usado só aqui, em memória. A sugestão é ajuda, não decisão: tudo passa pela T03.
/// </summary>
public static class VinculadorPaginas
{
    private static readonly HashSet<string> Conectivos = ["DE", "DA", "DO", "DAS", "DOS", "E"];

    public static ResultadoVinculoPaginas Sugerir(
        IReadOnlyList<PaginaNaoCartao> paginas, IReadOnlyList<CartaoComDono> cartoes, IReadOnlyList<CandidatoColaborador> candidatos)
    {
        var preparados = candidatos.Select(c => new Preparado(c)).ToList();
        var paginasDeCartao = cartoes.OrderBy(c => c.Pagina).ToList();

        var sugestoes = paginas
            .OrderBy(p => p.Pagina)
            .Select(p => SugerirPorTexto(p, preparados))
            .ToList();

        AplicarOrdemAlfabetica(sugestoes, preparados);
        AplicarPosicao(sugestoes, paginasDeCartao);

        var itens = Agrupar(sugestoes);
        var avisos = itens
            .Where(i => i.ColaboradorSugeridoId is null)
            .Select(i => new AvisoPonto(CodigosAvisoPonto.PaginaSemDono, i.PaginaInicial, null,
                $"Pág. {i.PaginaInicial}: página sem dono identificado; escolha o colaborador na T03."))
            .ToList();

        return new ResultadoVinculoPaginas(sugestoes, itens, avisos);
    }

    private static SugestaoPagina SugerirPorTexto(PaginaNaoCartao pagina, List<Preparado> candidatos)
    {
        var ambigua = false;

        if (pagina.TemTexto)
        {
            var cpfs = pagina.Cpfs.Select(InterpretadorPonto.CpfCanonico).ToHashSet(StringComparer.Ordinal);
            var texto = pagina.TextoLimpo;

            var niveis = new (OrigemSugestao Origem, Func<Preparado, bool> Casa)[]
            {
                (OrigemSugestao.Cpf, c => c.Cpf is not null && cpfs.Contains(c.Cpf)),
                (OrigemSugestao.Nome, c => c.NomesCompletos.Any(n => texto.Contains($" {n} ", StringComparison.Ordinal))),
                (OrigemSugestao.NomeParcial, c => c.PrimeiroEUltimo is { } pu &&
                    texto.Contains($" {pu.Primeiro} ", StringComparison.Ordinal) &&
                    texto.Contains($" {pu.Ultimo} ", StringComparison.Ordinal)),
            };

            foreach (var (origem, casa) in niveis)
            {
                var achados = candidatos.Where(casa).Select(c => c.Id).Distinct().ToList();
                if (achados.Count == 1)
                {
                    return new SugestaoPagina(pagina.Pagina, true, achados[0], origem, false);
                }

                ambigua |= achados.Count > 1;
            }

            // Busca tolerante (Conferidor): só com dono único; empate = sem sugestão.
            var pagina2 = PaginaPreparada.De(texto);
            var aproximados = MelhoresPorBuscaTolerante(candidatos, pagina2);
            if (aproximados.Count == 1)
            {
                return new SugestaoPagina(pagina.Pagina, true, aproximados[0], OrigemSugestao.NomeAproximado, false);
            }

            ambigua |= aproximados.Count > 1;
        }

        return new SugestaoPagina(pagina.Pagina, pagina.TemTexto, null, null, ambigua);
    }

    /// <summary>Nota de uma palavra do nome na página: 1 igual; 0,8 com uma letra errada (5+ letras); 0,7 colada; 0 não achou.</summary>
    private static double NotaDaPalavra(string palavra, PaginaPreparada pagina)
    {
        if (pagina.Palavras.Contains(palavra))
        {
            return 1;
        }

        if (palavra.Length >= 5)
        {
            foreach (var w in pagina.Palavras)
            {
                if (Math.Abs(w.Length - palavra.Length) <= 1 && w[0] == palavra[0] && DistanciaAteUm(w, palavra))
                {
                    return 0.8;
                }
            }

            if (pagina.Colada.Contains(palavra, StringComparison.Ordinal))
            {
                return 0.7;
            }
        }

        return 0;
    }

    /// <summary>Candidatos de maior nota que passam na regra de aceitação do Conferidor (vários = empate).</summary>
    private static List<Guid> MelhoresPorBuscaTolerante(List<Preparado> candidatos, PaginaPreparada pagina)
    {
        var melhores = new List<Guid>();
        var melhor = 0.0;
        foreach (var c in candidatos)
        {
            if (c.Palavras.Count == 0)
            {
                continue;
            }

            var notas = c.Palavras.Select(p => NotaDaPalavra(p, pagina)).ToList();
            var nota = notas.Sum() / notas.Count;
            var aceita = (notas[0] > 0 && nota >= 0.6 && notas.Count >= 2) || nota >= 0.85;
            if (!aceita)
            {
                continue;
            }

            if (nota > melhor + 1e-9)
            {
                melhor = nota;
                melhores = [c.Id];
            }
            else if (Math.Abs(nota - melhor) <= 1e-9)
            {
                melhores.Add(c.Id);
            }
        }

        return melhores;
    }

    /// <summary>Distância de edição ≤ 1 (uma troca, inserção ou remoção), sem alocar matriz.</summary>
    private static bool DistanciaAteUm(string a, string b)
    {
        if (a == b)
        {
            return true;
        }

        if (a.Length < b.Length)
        {
            (a, b) = (b, a);
        }

        var i = 0;
        while (i < b.Length && a[i] == b[i])
        {
            i++;
        }

        return a.Length == b.Length
            ? a.AsSpan(i + 1).SequenceEqual(b.AsSpan(i + 1))
            : a.AsSpan(i + 1).SequenceEqual(b.AsSpan(i));
    }

    /// <summary>
    /// Escaneada entre duas páginas do MESMO dono, num arquivo em ordem alfabética (≥ 80% dos pares de páginas com dono
    /// em ordem, com mais de 4 páginas) → OrdemAlfabetica. Faixas com vários candidatos não geram sugestão.
    /// </summary>
    private static void AplicarOrdemAlfabetica(List<SugestaoPagina> sugestoes, List<Preparado> candidatos)
    {
        var nomes = candidatos.ToDictionary(c => c.Id, c => c.NomeLimpo);
        var comDono = sugestoes.Where(s => s.ColaboradorId is not null && nomes.ContainsKey(s.ColaboradorId.Value)).ToList();
        if (comDono.Count <= 4)
        {
            return;
        }

        var pares = comDono.Count - 1;
        var emOrdem = Enumerable.Range(1, pares)
            .Count(i => string.CompareOrdinal(nomes[comDono[i].ColaboradorId!.Value], nomes[comDono[i - 1].ColaboradorId!.Value]) >= 0);
        if (emOrdem / (double)pares < 0.8)
        {
            return;
        }

        for (var i = 0; i < sugestoes.Count; i++)
        {
            var s = sugestoes[i];
            if (s.TemTexto || s.ColaboradorId is not null)
            {
                continue;
            }

            var antes = comDono.LastOrDefault(d => d.Pagina < s.Pagina);
            var depois = comDono.FirstOrDefault(d => d.Pagina > s.Pagina);
            if (antes is not null && depois is not null && antes.ColaboradorId == depois.ColaboradorId)
            {
                sugestoes[i] = s with { ColaboradorId = antes.ColaboradorId, Origem = OrigemSugestao.OrdemAlfabetica };
            }
        }
    }

    /// <summary>Posição: entre dois cartões, o dono do cartão anterior (último recurso; em agosto, nunca acontece).</summary>
    private static void AplicarPosicao(List<SugestaoPagina> sugestoes, List<CartaoComDono> cartoes)
    {
        for (var i = 0; i < sugestoes.Count; i++)
        {
            var s = sugestoes[i];
            if (s.ColaboradorId is not null)
            {
                continue;
            }

            var anterior = cartoes.LastOrDefault(c => c.Pagina < s.Pagina);
            if (anterior is not null && cartoes.Any(c => c.Pagina > s.Pagina))
            {
                sugestoes[i] = s with { ColaboradorId = anterior.ColaboradorId, Origem = OrigemSugestao.Posicao };
            }
        }
    }

    private sealed class PaginaPreparada
    {
        public required HashSet<string> Palavras { get; init; }
        public required string Colada { get; init; }

        public static PaginaPreparada De(string textoLimpo)
        {
            var palavras = textoLimpo.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return new PaginaPreparada { Palavras = palavras.ToHashSet(StringComparer.Ordinal), Colada = string.Concat(palavras) };
        }
    }

    /// <summary>Junta páginas consecutivas com o mesmo dono sugerido; a origem do item é a mais confiável do grupo.</summary>
    private static List<ItemPaginaAnexa> Agrupar(List<SugestaoPagina> sugestoes)
    {
        var itens = new List<ItemPaginaAnexa>();
        foreach (var s in sugestoes)
        {
            var ultimo = itens.Count > 0 ? itens[^1] : null;
            if (ultimo is not null && s.ColaboradorId is not null && ultimo.ColaboradorSugeridoId == s.ColaboradorId &&
                ultimo.PaginaFinal == s.Pagina - 1)
            {
                var origem = (OrigemSugestao)Math.Min((int)ultimo.Origem!.Value, (int)s.Origem!.Value);
                itens[^1] = ultimo with { PaginaFinal = s.Pagina, Origem = origem };
                continue;
            }

            itens.Add(new ItemPaginaAnexa(s.Pagina, s.Pagina, s.ColaboradorId, s.Origem));
        }

        return itens;
    }

    private sealed class Preparado
    {
        public Preparado(CandidatoColaborador candidato)
        {
            Id = candidato.Id;
            NomeLimpo = TextoPdf.Limpar(candidato.Nome);
            Palavras = NomeLimpo.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => p.Length > 1 && !Conectivos.Contains(p) && p != "D")
                .ToList();
            Cpf = candidato.Cpf is null ? null : InterpretadorPonto.CpfCanonico(candidato.Cpf);

            // Mesma limpeza do texto da página: sem acento, maiúsculas, pontuação vira espaço ("M." → "M").
            NomesCompletos = candidato.NomesAlternativos.Append(candidato.Nome)
                .Select(TextoPdf.Limpar)
                .Where(n => n.Contains(' ', StringComparison.Ordinal))
                .Distinct(StringComparer.Ordinal)
                .ToList();

            var partes = TextoPdf.Limpar(candidato.Nome).Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Where(p => !Conectivos.Contains(p))
                .ToList();
            var ultimo = partes.Skip(1).LastOrDefault(p => p.Length >= 3); // ignora a inicial anonimizada ("M")
            PrimeiroEUltimo = partes.Count >= 2 && partes[0].Length >= 2 && ultimo is not null ? (partes[0], ultimo) : null;
        }

        public Guid Id { get; }
        public string NomeLimpo { get; } = string.Empty;

        /// <summary>Palavras do nome para a busca tolerante: mais de 1 letra, sem conectivos (DE, DA, DO, DAS, DOS, E, D).</summary>
        public List<string> Palavras { get; } = [];
        public string? Cpf { get; }
        public List<string> NomesCompletos { get; }
        public (string Primeiro, string Ultimo)? PrimeiroEUltimo { get; }
    }
}
