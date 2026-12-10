using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Cartão lido e o seu dono (R11, R12, R13, R16 e R30).</summary>
public sealed record CartaoRegras(Guid ColaboradorId, CartaoLido Cartao);

/// <summary>
/// Regras do cartão de ponto, só para colaboradores com linha na medição (os demais saem na R14):
/// <list type="bullet">
/// <item><b>R11</b> (P, seção 4, uma por colaborador): saldo do mês no rodapé (Q11) diferente de zero, sem tolerância (D12);</item>
/// <item><b>R12</b> (P, seção 4, uma por dia; v0.8): trecho de trabalho contínuo acima de <c>limiteJornadaContinuaMinutos</c>
/// (360) entre uma entrada e a saída seguinte, em qualquer jornada (<see cref="AnaliseBatidas"/>). O texto cita a data e as
/// batidas. A partir da 3ª no mês, <c>advertencia = true</c> (Q15); não gera IMR. Com a tolerância da Q34, só acima de
/// limite + <c>toleranciaJornadaContinuaMinutos</c>; o dia dentro da tolerância não conta para a advertência;</item>
/// <item><b>R13</b> (P, seção 2, uma por colaborador): cartão sem a linha de assinatura digital;</item>
/// <item><b>R30</b> (A, fora do ofício, uma por dia; v0.8): registro de ponto inconsistente (número ímpar de batidas,
/// fora de ordem ou repetidas no mesmo minuto), com a data e as batidas.</item>
/// </list>
/// Com mais de um cartão do mesmo colaborador, R11 usa o primeiro; R12, R13 e R30 olham todos (o mesmo dia em dois
/// cartões vale uma vez, o do primeiro cartão).
/// </summary>
public static class RegrasCartao
{
    public const string TituloR11 = "Saldo de horas";
    public const string TituloR12 = "Ausência de intervalo";
    public const string TituloR13 = "Ponto sem assinatura";
    public const string TituloR30 = "Registro de ponto inconsistente";
    public const int LimitePadraoMinutos = 360;
    public const int OcorrenciaQueAdverte = 3;

    public static IEnumerable<PendenciaGerada> Gerar(
        IEnumerable<CartaoRegras> cartoes, IReadOnlySet<Guid> medidos, int limiteJornadaContinuaMinutos = LimitePadraoMinutos,
        int toleranciaMinutos = 0)
    {
        // Q34: o trecho só vira R12 acima de limite + tolerância (com 360 + 10, 370 min não gera, 371 gera).
        // O texto continua citando o limite (6h): é a referência da regra; a tolerância só evita o achado miúdo.
        var corte = limiteJornadaContinuaMinutos + toleranciaMinutos;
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

            // Um dia por data (o primeiro cartão que o traz), só com batidas.
            var dias = porPagina
                .SelectMany(c => c.Dias.Select(d => (c.Pagina, Dia: d)))
                .Where(x => x.Dia.Batidas.Count > 0)
                .DistinctBy(x => x.Dia.Data)
                .OrderBy(x => x.Dia.Data)
                .ToList();

            var semIntervalo = dias
                .Select(x => (x.Pagina, x.Dia, Trechos: AnaliseBatidas.TrechosAcimaDoLimite(x.Dia.Batidas, corte)))
                .Where(x => x.Trechos.Count > 0)
                .ToList();
            for (var i = 0; i < semIntervalo.Count; i++)
            {
                var (pagina, dia, trechos) = semIntervalo[i];
                var n = i + 1;
                var advertencia = n >= OcorrenciaQueAdverte;
                yield return new PendenciaGerada(
                    RegraId.R12, null, Severidade.Pendencia, colaborador, [dia.Data], TituloR12,
                    $"Em {TextoPendencia.Data(dia.Data)}, {Trechos(trechos)} sem intervalo, acima do limite de " +
                    $"{AnaliseBatidas.Duracao(limiteJornadaContinuaMinutos)} (batidas: {AnaliseBatidas.Listar(dia.Batidas)})." +
                    (advertencia ? $" É a {n}ª no mês: advertência." : ""),
                    Advertencia: advertencia,
                    Paginas: [new PaginaEvidencia(pagina, IndiceCartoes.Descrever(IndiceCartoes.Cartao, [dia.Data]))]);
            }

            foreach (var (pagina, dia) in dias)
            {
                var inconsistencias = AnaliseBatidas.Inconsistencias(dia.Batidas);
                if (inconsistencias == InconsistenciaBatidas.Nenhuma)
                {
                    continue;
                }

                yield return new PendenciaGerada(
                    RegraId.R30, null, Severidade.Aviso, colaborador, [dia.Data], TituloR30,
                    $"Em {TextoPendencia.Data(dia.Data)}, registro de ponto inconsistente: {Descrever(inconsistencias)} " +
                    $"(batidas: {AnaliseBatidas.Listar(dia.Batidas)}).",
                    Paginas: [new PaginaEvidencia(pagina, IndiceCartoes.Descrever(IndiceCartoes.Cartao, [dia.Data]))]);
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

    /// <summary>"trabalho contínuo de 07:00 às 14:00 (7h)" ou, com dois trechos, "... e de 15:00 às 22:00 (7h)".</summary>
    private static string Trechos(IReadOnlyList<TrechoContinuo> trechos) =>
        "trabalho contínuo " + string.Join(" e ", trechos.Select(t =>
            $"de {AnaliseBatidas.Formatar(t.Entrada)} às {AnaliseBatidas.Formatar(t.Saida)} ({AnaliseBatidas.Duracao(t.Minutos)})"));

    /// <summary>"número ímpar de batidas, batida fora de ordem e batidas repetidas no mesmo minuto".</summary>
    public static string Descrever(InconsistenciaBatidas i)
    {
        var partes = new List<string>();
        if (i.HasFlag(InconsistenciaBatidas.NumeroImpar))
        {
            partes.Add("número ímpar de batidas");
        }

        if (i.HasFlag(InconsistenciaBatidas.ForaDeOrdem))
        {
            partes.Add("batida fora de ordem");
        }

        if (i.HasFlag(InconsistenciaBatidas.RepetidaNoMesmoMinuto))
        {
            partes.Add("batidas repetidas no mesmo minuto");
        }

        return partes.Count <= 1 ? string.Join("", partes) : $"{string.Join(", ", partes.Take(partes.Count - 1))} e {partes[^1]}";
    }

    /// <summary>"+1:05", "-0:30".</summary>
    public static string Horas(int minutos) => $"{(minutos < 0 ? "-" : "+")}{Math.Abs(minutos) / 60}:{Math.Abs(minutos) % 60:00}";
}
