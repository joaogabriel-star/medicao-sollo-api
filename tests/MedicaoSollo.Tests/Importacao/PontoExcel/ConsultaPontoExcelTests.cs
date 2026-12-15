using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>docs/04 4-D (M3-a, passo 3): contadores do resumo, horas "HH:mm" e dia da semana (puros).</summary>
public class ConsultaPontoExcelTests
{
    [Fact]
    public void Conta_cada_situacao_e_soma_o_saldo_futuro_sem_contador()
    {
        var contagem = ConsultaPontoExcel.Contar(
        [
            (SituacaoDiaPonto.Trabalhado, 30),
            (SituacaoDiaPonto.Trabalhado, -90),
            (SituacaoDiaPonto.Folga, null),
            (SituacaoDiaPonto.Ocorrencia, null),
            (SituacaoDiaPonto.SemBatida, -480),
            (SituacaoDiaPonto.BatidaIncompleta, null),
            (SituacaoDiaPonto.OcorrenciaNaoReconhecida, 0),
            (SituacaoDiaPonto.Futuro, null),
            (SituacaoDiaPonto.Futuro, 15),
            (SituacaoDiaPonto.SemJornada, null), // 4-D bis: sem contador no resumo
        ]);

        contagem.ShouldBe(new ContagemSituacoesPonto(
            Trabalhados: 2, Folgas: 1, Ocorrencias: 1, SemBatida: 1, BatidasIncompletas: 1, NaoReconhecidas: 1,
            SaldoMinutos: 30 - 90 - 480 + 15));
    }

    [Theory]
    [InlineData(0, "00:00")]
    [InlineData(482, "08:02")]
    [InlineData(1439, "23:59")]
    [InlineData(-90, "-01:30")]
    [InlineData(6000, "100:00")]
    public void Hora_em_hh_mm(int minutos, string esperado)
    {
        ConsultaPontoExcel.Hora(minutos).ShouldBe(esperado);
    }

    [Fact]
    public void Hora_vazia_fica_null()
    {
        ConsultaPontoExcel.Hora(null).ShouldBeNull();
    }

    [Theory]
    [InlineData(13, "DOM")]
    [InlineData(14, "SEG")]
    [InlineData(15, "TER")]
    [InlineData(16, "QUA")]
    [InlineData(17, "QUI")]
    [InlineData(18, "SEX")]
    [InlineData(19, "SAB")]
    public void Dia_da_semana_como_o_excel(int dia, string esperado)
    {
        ConsultaPontoExcel.DiaSemana(new DateOnly(2026, 12, dia)).ShouldBe(esperado);
    }
}
