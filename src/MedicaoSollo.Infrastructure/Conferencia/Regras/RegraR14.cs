using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Cartão MCID cujo dono não está confirmado nem sugerido em nenhuma linha (o mesmo critério do PONTO_CPF_SEM_POSTO).</summary>
public sealed record CartaoSemLinha(Guid ColaboradorId, int Pagina);

/// <summary>
/// R14 (P, Q1; uma por colaborador): "ponto ausente" = linha da medição sem cartão no PDF (os dias ficam como a
/// planilha lançou, sem R09); "colaborador não medido" = cartão sem linha na planilha.
/// Evidências (v0.8): "sem-linha" aponta o cartão; "sem-cartao" é da planilha e vem com a lista vazia.
/// v0.8 (08/12): sem cartão e demitido no 1º dia útil do mês ou antes (nenhum dia útil trabalhado) não gera R14.
/// </summary>
public static class RegraR14
{
    public const string TituloSemCartao = "Ponto ausente";
    public const string TituloSemLinha = "Colaborador não medido";

    /// <param name="demissao">Demissão da linha da planilha (null = sem demissão).</param>
    /// <param name="primeiroDiaUtil">Do calendário da competência (feriados incluídos); null = primeiro dia de semana do mês.</param>
    public static IEnumerable<PendenciaGerada> SemCartao(
        LinhaConferida linha, DateOnly? demissao = null, MesCompetencia? mes = null, DateOnly? primeiroDiaUtil = null)
    {
        if (linha.Conta is not null)
        {
            yield break;
        }

        if (demissao is { } d && mes is { } m && SemDiaUtilTrabalhado(d, m, primeiroDiaUtil))
        {
            yield break;
        }

        yield return new PendenciaGerada(
            RegraId.R14, "sem-cartao", Severidade.Pendencia, linha.Linha.ColaboradorId, [], TituloSemCartao,
            $"Colaborador medido na linha {linha.Linha.LinhaPlanilha} da planilha sem cartão de ponto no PDF.",
            LinhaPlanilha: linha.Linha.LinhaPlanilha);
    }

    /// <summary>
    /// Demissão no 1º dia útil da competência ou antes dele (docs/01 R14, v0.8). Quem saiu no 2º dia útil ou depois
    /// trabalhou ao menos um dia e continua precisando do cartão desses dias.
    /// </summary>
    public static bool SemDiaUtilTrabalhado(DateOnly demissao, MesCompetencia mes, DateOnly? primeiroDiaUtil = null)
    {
        var limite = primeiroDiaUtil ?? PrimeiroDiaDeSemana(mes);
        return demissao <= limite;
    }

    private static DateOnly PrimeiroDiaDeSemana(MesCompetencia mes)
    {
        var dia = mes.PrimeiroDia;
        while (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            dia = dia.AddDays(1);
        }

        return dia;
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
