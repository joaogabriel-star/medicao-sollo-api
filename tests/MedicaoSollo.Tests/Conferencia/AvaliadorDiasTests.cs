using MedicaoSollo.Infrastructure.Conferencia;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Quando um dia do cartão é ausência, sem VA ou compensado (Conferidor + Q8, Q27.2, D14). Dados fictícios.</summary>
public sealed class AvaliadorDiasTests
{
    private static readonly DateOnly Terca = Nov(3);
    private static readonly DateOnly Sabado = Nov(7);

    private static DiaAvaliado Util(string? motivo, int batidas, int? carga = 480, bool meioPeriodoEhAusencia = true) =>
        AvaliadorDias.Avaliar(Terca, true, Dia(Terca, motivo, batidas, carga), meioPeriodoEhAusencia);

    [Theory]
    [InlineData("ATESTADO MEDICO", 0, true, false)]
    [InlineData("ATESTADO MEDICO", 4, false, false)] // trabalhou: o atestado não vira ausência
    [InlineData("FALTA", 0, true, true)]
    [InlineData("FERIAS", 0, true, true)]
    [InlineData("AFASTAMENTO INSS", 0, true, true)]
    [InlineData("ABONO", 0, true, false)]
    [InlineData("TRAB. EXTERNO", 0, false, false)]
    [InlineData("FOLGA ESCALA", 0, false, false)]
    [InlineData("FERIADO", 0, false, false)] // feriado marcado só neste cartão: não é ausência
    public void Motivo_reconhecido(string motivo, int batidas, bool ausente, bool semVa)
    {
        var d = Util(motivo, batidas);

        d.Ausente.ShouldBe(ausente);
        d.SemVa.ShouldBe(semVa);
        d.Motivo.ShouldBe(ausente ? MotivoAusencia.Ocorrencia : null);
    }

    [Fact]
    public void Desligamento_e_ausencia_mesmo_com_batida()
    {
        var d = Util("DESLIGAMENTO", 2);

        d.Ausente.ShouldBeTrue();
        d.SemVa.ShouldBeFalse(); // com batida, o VA do dia não sai (Conferidor)
    }

    [Theory]
    [InlineData(0, true, true)]   // Q27.2: meio período sem batida = ausência
    [InlineData(0, false, false)] // parâmetro desligado
    [InlineData(2, true, false)]  // D14: com batida, não é ausência
    public void Meio_periodo(int batidas, bool parametro, bool ausente) =>
        Util("DECLARACAO DE COMPARECIMENTO", batidas, meioPeriodoEhAusencia: parametro).Ausente.ShouldBe(ausente);

    [Fact]
    public void Compensacao_sem_batida_e_dia_pago()
    {
        var d = Util("COMPENSACAO", 0);

        d.Ausente.ShouldBeFalse();
        d.Compensado.ShouldBeTrue();
        d.SemVa.ShouldBeFalse();
    }

    [Fact]
    public void Motivo_desconhecido_sem_batida_conta_como_ausencia()
    {
        var d = Util("OCORRENCIA NAO MAPEADA", 0);

        d.Ausente.ShouldBeTrue();
        d.Motivo.ShouldBe(MotivoAusencia.MotivoDesconhecido);
        d.SemVa.ShouldBeFalse();
    }

    [Fact]
    public void Licenca_sem_tipo_proprio_e_ausencia_sem_va()
    {
        var d = Util("LICENCA PATERNIDADE", 0);

        d.Ausente.ShouldBeTrue();
        d.Motivo.ShouldBe(MotivoAusencia.MotivoDesconhecido); // gera o aviso de motivo desconhecido
        d.SemVa.ShouldBeTrue();
    }

    [Fact]
    public void Com_carga_sem_batida_e_sem_motivo_e_sem_marcacao()
    {
        var d = Util(null, 0);

        d.Ausente.ShouldBeTrue();
        d.Motivo.ShouldBe(MotivoAusencia.SemMarcacao);
        d.SemVa.ShouldBeTrue();
    }

    [Fact]
    public void Ferista_sem_carga_e_sem_batida_nao_e_ausencia() => // Q8
        Util(null, 0, carga: null).Ausente.ShouldBeFalse();

    [Fact]
    public void Dia_util_sem_linha_no_cartao_e_sem_registro()
    {
        var d = AvaliadorDias.Avaliar(Terca, true, null, true);

        d.Ausente.ShouldBeTrue();
        d.Motivo.ShouldBe(MotivoAusencia.SemRegistro);
        d.SemVa.ShouldBeTrue();
    }

    [Fact]
    public void Fora_do_dia_util_nada_e_ausencia()
    {
        AvaliadorDias.Avaliar(Sabado, false, Dia(Sabado, "FALTA", 0), true).Ausente.ShouldBeFalse();
        AvaliadorDias.Avaliar(Sabado, false, null, true).Ausente.ShouldBeFalse();
    }

    [Fact]
    public void Avalia_o_mes_inteiro_com_o_calendario()
    {
        var cartao = Cartao(1, d => d == Nov(2) ? Dia(d, "FERIADO", 0) : d == Nov(4) ? Dia(d, "FALTA", 0) : null);
        var calendario = CalendarioCompetencia.Montar(Novembro, [cartao], []);

        var dias = AvaliadorDias.Avaliar(cartao, calendario, true);

        dias.Count.ShouldBe(30);
        dias.Count(d => d.Util).ShouldBe(20);
        dias.Where(d => d.Ausente).Select(d => d.Data).ToArray().ShouldBe(new[] { Nov(4) });
    }
}
