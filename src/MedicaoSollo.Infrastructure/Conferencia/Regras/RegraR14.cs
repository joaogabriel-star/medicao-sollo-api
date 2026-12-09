using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Cartão MCID cujo dono não está confirmado nem sugerido em nenhuma linha (o mesmo critério do PONTO_CPF_SEM_POSTO).</summary>
public sealed record CartaoSemLinha(Guid ColaboradorId, int Pagina);

/// <summary>
/// R14 (P, Q1; uma por colaborador): "ponto ausente" = linha da medição sem cartão no PDF (os dias ficam como a
/// planilha lançou, sem R09); "colaborador não medido" = cartão sem linha na planilha.
/// Evidências (v0.8): "sem-linha" aponta o cartão; "sem-cartao" é da planilha e vem com a lista vazia.
/// </summary>
public static class RegraR14
{
    public const string TituloSemCartao = "Ponto ausente";
    public const string TituloSemLinha = "Colaborador não medido";

    public static IEnumerable<PendenciaGerada> SemCartao(LinhaConferida linha)
    {
        if (linha.Conta is not null)
        {
            yield break;
        }

        yield return new PendenciaGerada(
            RegraId.R14, "sem-cartao", Severidade.Pendencia, linha.Linha.ColaboradorId, [], TituloSemCartao,
            $"Colaborador medido na linha {linha.Linha.LinhaPlanilha} da planilha sem cartão de ponto no PDF.",
            LinhaPlanilha: linha.Linha.LinhaPlanilha);
    }

    public static IEnumerable<PendenciaGerada> SemLinha(IEnumerable<CartaoSemLinha> cartoes) =>
        cartoes
            .GroupBy(c => c.ColaboradorId)
            .Select(g => g.MinBy(c => c.Pagina)!)
            .OrderBy(c => c.Pagina)
            .Select(c => new PendenciaGerada(
                RegraId.R14, "sem-linha", Severidade.Pendencia, c.ColaboradorId, [], TituloSemLinha,
                $"Cartão de ponto da pág. {c.Pagina} sem linha correspondente na planilha.",
                Paginas: [new PaginaEvidencia(c.Pagina, IndiceCartoes.Cartao)]));
}
