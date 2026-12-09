using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Cartão lido e o seu dono (R11, R12, R13 e R16).</summary>
public sealed record CartaoRegras(Guid ColaboradorId, CartaoLido Cartao);

/// <summary>
/// Regras do cartão de ponto, só para colaboradores com linha na medição (os demais saem na R14):
/// <list type="bullet">
/// <item><b>R11</b> (P, seção 4, uma por colaborador): saldo do mês no rodapé (Q11) diferente de zero, sem tolerância (D12);</item>
/// <item><b>R12</b> (P, seção 4, uma por dia): carga de 8 horas e só 2 marcações (sem intervalo). A partir da 3ª no mês,
/// <c>advertencia = true</c> (Q15); não gera IMR;</item>
/// <item><b>R13</b> (P, seção 2, uma por colaborador): cartão sem a linha de assinatura digital.</item>
/// </list>
/// Com mais de um cartão do mesmo colaborador, R11 usa o primeiro; R12 e R13 olham todos.
/// </summary>
public static class RegrasCartao
{
    public const string TituloR11 = "Saldo de horas";
    public const string TituloR12 = "Ausência de intervalo";
    public const string TituloR13 = "Ponto sem assinatura";
    public const int CargaComIntervaloMinutos = 8 * 60;
    public const int OcorrenciaQueAdverte = 3;

    public static IEnumerable<PendenciaGerada> Gerar(IEnumerable<CartaoRegras> cartoes, IReadOnlySet<Guid> medidos)
    {
        foreach (var grupo in cartoes.Where(c => medidos.Contains(c.ColaboradorId)).GroupBy(c => c.ColaboradorId)
                     .OrderBy(g => g.Min(c => c.Cartao.Pagina)))
        {
            var colaborador = grupo.Key;
            var porPagina = grupo.OrderBy(c => c.Cartao.Pagina).Select(c => c.Cartao).ToList();
            var primeiro = porPagina[0];

            if (primeiro.Rodape.SaldoMesMinutos is { } saldo and not 0)
            {
                yield return new PendenciaGerada(
                    RegraId.R11, null, Severidade.Pendencia, colaborador, [], TituloR11,
                    $"Saldo de horas do mês diferente de zero no cartão de ponto (pág. {primeiro.Pagina}): {Horas(saldo)}.",
                    Paginas: [new PaginaEvidencia(primeiro.Pagina, "Cartão de ponto, saldo do mês")]);
            }

            var semIntervalo = porPagina
                .SelectMany(c => c.Dias.Select(d => (c.Pagina, Dia: d)))
                .Where(x => x.Dia.CargaMinutos == CargaComIntervaloMinutos && x.Dia.Batidas.Count == 2)
                .DistinctBy(x => x.Dia.Data)
                .OrderBy(x => x.Dia.Data)
                .ToList();
            for (var i = 0; i < semIntervalo.Count; i++)
            {
                var n = i + 1;
                var advertencia = n >= OcorrenciaQueAdverte;
                var data = semIntervalo[i].Dia.Data;
                yield return new PendenciaGerada(
                    RegraId.R12, null, Severidade.Pendencia, colaborador, [data], TituloR12,
                    $"Em {TextoPendencia.Data(data)}, jornada de 8 horas com só 2 marcações (sem registro do intervalo)." +
                    (advertencia ? $" É a {n}ª no mês: advertência." : ""),
                    Advertencia: advertencia,
                    Paginas: [new PaginaEvidencia(semIntervalo[i].Pagina, IndiceCartoes.Descrever(IndiceCartoes.Cartao, [data]))]);
            }

            if (porPagina.FirstOrDefault(c => !c.Assinado) is { } semAssinatura)
            {
                yield return new PendenciaGerada(
                    RegraId.R13, null, Severidade.Pendencia, colaborador, [], TituloR13,
                    $"Cartão de ponto da pág. {semAssinatura.Pagina} sem a linha de assinatura digital.",
                    Paginas: [new PaginaEvidencia(semAssinatura.Pagina, "Cartão de ponto sem assinatura")]);
            }
        }
    }

    /// <summary>"+1:05", "-0:30".</summary>
    public static string Horas(int minutos) => $"{(minutos < 0 ? "-" : "+")}{Math.Abs(minutos) / 60}:{Math.Abs(minutos) % 60:00}";
}
