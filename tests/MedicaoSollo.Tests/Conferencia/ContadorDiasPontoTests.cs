using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Vínculo no mês e conta do ponto (K, L, O, dias de VA). Novembro/2026 fictício: 30 dias, 21 úteis.</summary>
public sealed class ContadorDiasPontoTests
{
    [Theory]
    [InlineData(null, null, 1, 30)]           // mês inteiro; admissão desconhecida (D2) conta desde o dia 1
    [InlineData("2026-11-10", null, 10, 30)]   // admitido no mês: conta o dia da admissão
    [InlineData(null, "2026-11-25", 1, 25)]    // demitido no mês: conta o dia da demissão
    [InlineData("2020-01-01", "2026-12-15", 1, 30)] // demissão depois do mês: mês inteiro (Q7)
    [InlineData("2026-11-30", "2026-11-30", 30, 30)]
    public void Vinculo_no_mes(string? admissao, string? demissao, int inicio, int fim)
    {
        var v = VinculoMes.NoMes(Novembro, Data(admissao), Data(demissao)).ShouldNotBeNull();

        v.Inicio.ShouldBe(Nov(inicio));
        v.Fim.ShouldBe(Nov(fim));
        v.Dias.ShouldBe(fim - inicio + 1);
    }

    [Theory]
    [InlineData("2026-12-01", null)]          // admitido depois do mês
    [InlineData("2020-01-01", "2026-10-31")]  // demitido antes do mês
    public void Sem_vinculo_no_mes(string? admissao, string? demissao)
    {
        VinculoMes.NoMes(Novembro, Data(admissao), Data(demissao)).ShouldBeNull();
    }

    /// <summary>
    /// Demitido em 25/11 (quarta): K = 25, 18 dias úteis no vínculo. Atestado coberto no 3, atestado sem cobertura no 4,
    /// falta no 5, férias isentas no 6, compensação no 9; cobertura do posto no 27, depois do desligamento.
    /// </summary>
    private static ContaPonto Contar(bool descontoVaFalta = true)
    {
        var cartao = Cartao(5, d => d.Day switch
        {
            3 or 4 => Dia(d, "ATESTADO MEDICO", 0),
            5 => Dia(d, "FALTA", 0),
            6 => Dia(d, "FERIAS", 0),
            9 => Dia(d, "COMPENSACAO", 0),
            _ => null,
        });
        var calendario = CalendarioCompetencia.Montar(Novembro, [cartao], []);
        var dias = AvaliadorDias.Avaliar(cartao, calendario, meioPeriodoSemBatidaEhAusencia: true);
        var cobertos = new HashSet<DateOnly> { Nov(3), Nov(27) };

        return ContadorDiasPonto.Contar(
            VinculoMes.NoMes(Novembro, null, Nov(25))!, dias, cobertos.Contains,
            d => d.Classificacao?.Categoria == CategoriaMotivo.Ferias, descontoVaFalta);
    }

    [Fact]
    public void Conta_do_ponto_separa_falta_cobertura_e_isencao()
    {
        var c = Contar();

        c.DiasVinculo.ShouldBe(25);
        c.AusenciasCobertas.ShouldBe(new[] { Nov(3) });
        c.AusenciasSemCobertura.ShouldBe(new[] { Nov(4), Nov(5) });
        c.AusenciasIsentas.ShouldBe(new[] { Nov(6) });
        c.CobertasForaDoVinculo.ShouldBe(new[] { Nov(27) });
        c.Faltas.ShouldBe(3);       // L: 3, 4 e 5 (a coberta também entra em L e volta em O)
        c.Coberturas.ShouldBe(2);   // O: o dia 3 e o 27
        c.DiasPagos.ShouldBe(24);   // 25 − 3 + 2 = 25 − 2 sem cobertura + 1 fora do vínculo
    }

    [Theory]
    [InlineData(true, 16)]   // Q27.1: 18 úteis menos a falta (5) e as férias (6); atestado não tira VA
    [InlineData(false, 18)]
    public void Dias_de_VA(bool descontoVaFalta, int esperado)
    {
        Contar(descontoVaFalta).VaDias.ShouldBe(esperado);
    }

    private static DateOnly? Data(string? texto) => texto is null ? null : DateOnly.Parse(texto);
}
