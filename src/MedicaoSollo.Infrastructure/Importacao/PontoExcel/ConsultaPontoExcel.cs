using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>
/// Os contadores de um colaborador no mês (<c>GET /ponto/resumo</c>). <see cref="SituacaoDiaPonto.Futuro"/> e
/// <see cref="SituacaoDiaPonto.SemJornada"/> não têm contador.
/// </summary>
public sealed record ContagemSituacoesPonto(
    int Trabalhados,
    int Folgas,
    int Ocorrencias,
    int SemBatida,
    int BatidasIncompletas,
    int NaoReconhecidas,
    int SaldoMinutos);

/// <summary>docs/04 4-D: regras puras das consultas do ponto (resumo e dias).</summary>
public static class ConsultaPontoExcel
{
    private static readonly string[] DiasSemana = ["DOM", "SEG", "TER", "QUA", "QUI", "SEX", "SAB"];

    /// <summary>Conta os dias por situação e soma o saldo (célula vazia conta zero).</summary>
    public static ContagemSituacoesPonto Contar(IEnumerable<(SituacaoDiaPonto Situacao, int? SaldoMinutos)> dias)
    {
        int trabalhados = 0, folgas = 0, ocorrencias = 0, semBatida = 0, incompletas = 0, naoReconhecidas = 0, saldo = 0;
        foreach (var (situacao, saldoMinutos) in dias)
        {
            saldo += saldoMinutos ?? 0;
            switch (situacao)
            {
                case SituacaoDiaPonto.Trabalhado:
                    trabalhados++;
                    break;
                case SituacaoDiaPonto.Folga:
                    folgas++;
                    break;
                case SituacaoDiaPonto.Ocorrencia:
                    ocorrencias++;
                    break;
                case SituacaoDiaPonto.SemBatida:
                    semBatida++;
                    break;
                case SituacaoDiaPonto.BatidaIncompleta:
                    incompletas++;
                    break;
                case SituacaoDiaPonto.OcorrenciaNaoReconhecida:
                    naoReconhecidas++;
                    break;
                case SituacaoDiaPonto.Futuro:
                case SituacaoDiaPonto.SemJornada: // 4-D bis: o resumo do contrato não tem contador para ela
                    break;
            }
        }

        return new ContagemSituacoesPonto(trabalhados, folgas, ocorrencias, semBatida, incompletas, naoReconhecidas, saldo);
    }

    /// <summary>Minutos → "HH:mm" (com "-" se negativo; horas acima de 99 continuam inteiras); null fica null.</summary>
    public static string? Hora(int? minutos)
    {
        if (minutos is not { } m)
        {
            return null;
        }

        var absoluto = Math.Abs(m);
        return $"{(m < 0 ? "-" : string.Empty)}{absoluto / 60:00}:{absoluto % 60:00}";
    }

    /// <summary>Como o Excel traz na coluna <c>Dia</c>: DOM, SEG, TER, QUA, QUI, SEX, SAB (calculado pela data).</summary>
    public static string DiaSemana(DateOnly data) => DiasSemana[(int)data.DayOfWeek];
}
