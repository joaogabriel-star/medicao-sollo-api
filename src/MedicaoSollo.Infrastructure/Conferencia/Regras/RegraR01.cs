using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R01 (P, seção 3): ausência de dia inteiro no ponto, dentro do vínculo, sem cobertura efetiva e sem dispensa ou
/// compensação. Uma pendência por dia (Q4), com a glosa do dia (E ÷ dias do mês, a 2 casas). Ficam fora: férias isentas
/// da R17 e dispensa antes da D5 (não estão em <see cref="ContaPonto.AusenciasSemCobertura"/>) e dispensa comprovada
/// depois da D5 (R03: só glosa, sem pendência). Compensação não é ausência (<see cref="AvaliadorDias"/>).
/// Sem cartão não há R01: a falta do cartão sai como R14.
/// </summary>
public static class RegraR01
{
    public const string Titulo = "Ausência de cobertura";

    public static IEnumerable<PendenciaGerada> Gerar(LinhaConferida linha, int diasNoMes, IReadOnlySet<DateOnly>? dispensas)
    {
        if (linha.Conta is null)
        {
            yield break;
        }

        var glosaDia = CalculadoraMedicao.Arredondar(linha.Linha.ValorPosto / diasNoMes);
        foreach (var data in linha.Conta.AusenciasSemCobertura.Where(d => dispensas is null || !dispensas.Contains(d)))
        {
            yield return new PendenciaGerada(
                RegraId.R01, null, Severidade.Pendencia, linha.Linha.ColaboradorId, [data], Titulo,
                $"Ausência de dia inteiro em {TextoPendencia.Data(data)} sem cobertura registrada no ponto e sem dispensa " +
                "ou compensação comprovada.",
                LinhaPlanilha: linha.Linha.LinhaPlanilha,
                GlosaSugerida: glosaDia);
        }
    }
}
