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
            .Select(p => SugerirPagina(p, preparados, paginasDeCartao))
            .ToList();

        var itens = Agrupar(sugestoes);
        var avisos = itens
            .Where(i => i.ColaboradorSugeridoId is null)
            .Select(i => new AvisoPonto(CodigosAvisoPonto.PaginaSemDono, i.PaginaInicial, null,
                $"Pág. {i.PaginaInicial}: página sem dono identificado; escolha o colaborador na T03."))
            .ToList();

        return new ResultadoVinculoPaginas(sugestoes, itens, avisos);
    }

    private static SugestaoPagina SugerirPagina(PaginaNaoCartao pagina, List<Preparado> candidatos, List<CartaoComDono> cartoes)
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
        }

        // Posição: entre dois cartões, o dono do cartão anterior (em agosto, nunca acontece).
        var anterior = cartoes.LastOrDefault(c => c.Pagina < pagina.Pagina);
        if (anterior is not null && cartoes.Any(c => c.Pagina > pagina.Pagina))
        {
            return new SugestaoPagina(pagina.Pagina, pagina.TemTexto, anterior.ColaboradorId, OrigemSugestao.Posicao, ambigua);
        }

        return new SugestaoPagina(pagina.Pagina, pagina.TemTexto, null, null, ambigua);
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
        public string? Cpf { get; }
        public List<string> NomesCompletos { get; }
        public (string Primeiro, string Ultimo)? PrimeiroEUltimo { get; }
    }
}
