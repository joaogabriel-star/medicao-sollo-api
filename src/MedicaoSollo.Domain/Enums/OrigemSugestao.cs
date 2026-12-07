namespace MedicaoSollo.Domain.Enums;

/// <summary>
/// De onde veio a sugestão de dono de uma página anexa do PDF único (docs/02 v0.7, revisão de 03/12, seção 3.5-A).
/// A ordem dos valores é a ordem da regra, do mais para o menos confiável; o primeiro com resultado único vence.
/// Usado no <c>PaginaAnexaDto.origemSugestao</c> (null quando não há sugestão).
/// </summary>
public enum OrigemSugestao
{
    /// <summary>O texto da página contém o CPF de exatamente um cartão da competência.</summary>
    Cpf,

    /// <summary>O texto contém o nome completo normalizado (ou um nome alternativo confirmado) de exatamente um colaborador.</summary>
    Nome,

    /// <summary>O texto contém o primeiro e o último nome de exatamente um colaborador, como palavras inteiras.</summary>
    NomeParcial,

    /// <summary>
    /// Busca tolerante do Conferidor (docs/03 seção 6): uma letra errada em palavras de 5+ letras, nome com espaços colados,
    /// 1º nome e ao menos 60% das palavras. Só com dono único; empate = sem sugestão (ainda menos confiável).
    /// </summary>
    NomeAproximado,

    /// <summary>
    /// Página escaneada entre duas páginas do MESMO dono, num arquivo em ordem alfabética (≥ 80% dos pares em ordem).
    /// </summary>
    OrdemAlfabetica,

    /// <summary>A página está entre dois cartões: sugere o dono do cartão anterior (último recurso).</summary>
    Posicao,
}
