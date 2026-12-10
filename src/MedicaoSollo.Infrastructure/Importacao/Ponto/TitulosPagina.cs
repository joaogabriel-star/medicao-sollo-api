using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;

namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

/// <summary>Título e tipo detectados numa página que não é cartão. O título é SEMPRE um texto do catálogo fixo.</summary>
public sealed record DeteccaoPagina(string? Titulo, TipoAnexo? Tipo)
{
    public static readonly DeteccaoPagina Nenhuma = new(null, null);
}

/// <summary>
/// 3c-C, B3 (10/12): título curto e tipo das páginas anexas (atestados, declarações, e-mails), para a T03 mostrar
/// "Declaração de comparecimento" no lugar de "Página 290". Regras:
/// <list type="bullet">
/// <item><b>Título:</b> procurado só nas <see cref="LinhasDoTopo"/> primeiras linhas com texto, contra um CATÁLOGO FIXO
/// (o mais específico primeiro). O que se grava é o texto do catálogo, nunca o que está escrito na página: atestado tem
/// dado de saúde e nome, e nada disso vai para o banco.</item>
/// <item><b>Tipo:</b> o do título, quando o título já diz; senão, deduzido de palavras-chave da página inteira
/// (acompanhamento, comparecimento, óbito, CID/CRM, rescisão; e-mail com dispensa/abono ou compensação).</item>
/// <item>Página imagem (sem texto): nada.</item>
/// </list>
/// O tipo detectado só desempata a ligação automática (<c>VinculadorAnexos</c>); quem decide é a fiscalização na T03.
/// </summary>
public static class TitulosPagina
{
    public const int LinhasDoTopo = 6;

    /// <summary>(padrão já limpo por <see cref="TextoPdf.Limpar"/>, título exibido, tipo). Do mais específico ao genérico.</summary>
    private static readonly (string Padrao, string Titulo, TipoAnexo? Tipo)[] Catalogo =
    [
        ("ATESTADO DE COMPARECIMENTO", "Atestado de comparecimento", TipoAnexo.AtestadoComparecimento),
        ("DECLARACAO DE COMPARECIMENTO", "Declaração de comparecimento", TipoAnexo.DeclaracaoComparecimento),
        ("ATESTADO DE ACOMPANHAMENTO", "Atestado de acompanhamento", TipoAnexo.AtestadoAcompanhamento),
        ("DECLARACAO DE ACOMPANHAMENTO", "Declaração de acompanhamento", TipoAnexo.AtestadoAcompanhamento),
        ("ATESTADO DE OBITO", "Atestado de óbito", TipoAnexo.AtestadoObito),
        ("CERTIDAO DE OBITO", "Certidão de óbito", TipoAnexo.AtestadoObito),
        ("DECLARACAO DE OBITO", "Declaração de óbito", TipoAnexo.AtestadoObito),
        ("TERMO DE RESCISAO", "Termo de rescisão", TipoAnexo.Trct),
        ("ACORDO DE COMPENSACAO", "Acordo de compensação", TipoAnexo.AcordoCompensacao),
        ("ATESTADO MEDICO", "Atestado médico", TipoAnexo.AtestadoMedico),
        ("ATESTADO", "Atestado", null),
        ("DECLARACAO", "Declaração", null),
    ];

    private const string TituloEmail = "E-mail";

    /// <param name="linhas">As linhas da página de cima para baixo, como vieram do PDF (só em memória).</param>
    public static DeteccaoPagina Detectar(IEnumerable<string> linhas)
    {
        var limpas = linhas.Select(TextoPdf.Limpar).Where(l => l.Length > 0).ToList();
        if (limpas.Count == 0)
        {
            return DeteccaoPagina.Nenhuma;
        }

        var topo = limpas.Take(LinhasDoTopo).Select(l => $" {l} ").ToList();
        var texto = $" {string.Join(' ', limpas)} ";

        // E-mail primeiro: "Assunto:" no começo de uma linha do topo, ou um "De:" E um "Para:". O tipo vem das palavras.
        bool Comeca(string rotulo) => topo.Any(l => l.StartsWith($" {rotulo} ", StringComparison.Ordinal));
        if (Comeca("ASSUNTO") || (Comeca("DE") && Comeca("PARA")))
        {
            return new DeteccaoPagina(TituloEmail, PorPalavras(texto, TituloEmail, email: true));
        }

        var titulo = Catalogo.FirstOrDefault(c => topo.Any(l => l.Contains($" {c.Padrao} ", StringComparison.Ordinal)));
        return new DeteccaoPagina(titulo.Titulo, titulo.Tipo ?? PorPalavras(texto, titulo.Titulo, email: false));
    }

    private static TipoAnexo? PorPalavras(string texto, string? titulo, bool email)
    {
        bool Tem(params string[] palavras) => palavras.Any(p => texto.Contains($" {p} ", StringComparison.Ordinal));
        bool Comeca(params string[] radicais) => radicais.Any(r => texto.Contains($" {r}", StringComparison.Ordinal));

        if (email)
        {
            return Comeca("COMPENSAC") ? TipoAnexo.AcordoCompensacao
                : Comeca("DISPENS", "ABONO", "ABONAD") ? TipoAnexo.EmailDispensa
                : null;
        }

        if (Comeca("ACOMPANHA"))
        {
            return TipoAnexo.AtestadoAcompanhamento;
        }

        if (Tem("COMPARECIMENTO", "COMPARECEU"))
        {
            return titulo == "Declaração" ? TipoAnexo.DeclaracaoComparecimento : TipoAnexo.AtestadoComparecimento;
        }

        if (Comeca("OBITO", "FALECIMENTO"))
        {
            return TipoAnexo.AtestadoObito;
        }

        if (Tem("RESCISAO") && Tem("TRABALHO"))
        {
            return TipoAnexo.Trct;
        }

        if (Tem("CID", "CRM", "AFASTAMENTO", "REPOUSO") || (titulo == "Atestado" && Comeca("MEDIC")))
        {
            return TipoAnexo.AtestadoMedico;
        }

        return null;
    }

    /// <summary>Item de várias páginas: o título da primeira página que tem título; o tipo da primeira que tem tipo.</summary>
    public static void Preencher(IEnumerable<PaginaAnexa> itens, IReadOnlyDictionary<int, PaginaNaoCartao> lidas)
    {
        foreach (var item in itens)
        {
            var deteccoes = item.Paginas
                .Select(p => lidas.TryGetValue(p, out var lida) ? lida.DeteccaoNaPagina : DeteccaoPagina.Nenhuma)
                .ToList();
            item.DefinirDeteccao(deteccoes.Select(d => d.Titulo).FirstOrDefault(t => t is not null),
                deteccoes.Select(d => d.Tipo).FirstOrDefault(t => t is not null));
        }
    }
}
