using MedicaoSollo.Infrastructure.Conferencia;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Feriado automático (≥ metade dos cartões) e feriadosExtras (etapa 3a, passo 2).</summary>
public sealed class CalendarioCompetenciaTests
{
    [Fact]
    public void Dia_de_semana_marcado_por_metade_ou_mais_dos_cartoes_vira_feriado()
    {
        var cartoes = new[]
        {
            Cartao(1, d => d == Nov(2) ? Dia(d, "FINADOS", batidas: 0) : d == Nov(20) ? Dia(d, "FERIADO", batidas: 0) : null),
            Cartao(2, d => d == Nov(2) ? Dia(d, "FERIADO", batidas: 0) : null),
            Cartao(3), // trabalhou no dia 2 (2 de 3 marcaram: feriado) e no dia 20 (1 de 3: não)
        };

        var c = CalendarioCompetencia.Montar(Novembro, cartoes, []);

        c.FeriadosDetectados.Order().ToArray().ShouldBe(new[] { Nov(2) });
        c.EhUtil(Nov(2)).ShouldBeFalse();
        c.EhUtil(Nov(20)).ShouldBeTrue();
        c.DiasUteis.Count().ShouldBe(20);
    }

    [Fact]
    public void Exatamente_metade_basta()
    {
        var cartoes = new[] { Cartao(1, d => d == Nov(20) ? Dia(d, "CONSCIENCIA NEGRA", batidas: 0) : null), Cartao(2) };

        CalendarioCompetencia.Montar(Novembro, cartoes, []).FeriadosDetectados.Order().ToArray().ShouldBe(new[] { Nov(20) });
    }

    [Fact]
    public void Fim_de_semana_nao_entra_na_deteccao()
    {
        var cartoes = new[] { Cartao(1, d => d == Nov(15) ? Dia(d, "PROCLAMACAO DA REPUBLICA", batidas: 0, carga: null) : null) };

        var c = CalendarioCompetencia.Montar(Novembro, cartoes, []);

        c.FeriadosDetectados.ShouldBeEmpty();
        c.EhUtil(Nov(15)).ShouldBeFalse(); // domingo, de qualquer forma
        c.DiasUteis.Count().ShouldBe(21);
    }

    [Fact]
    public void Feriados_extras_do_contrato_valem_so_no_mes()
    {
        var c = CalendarioCompetencia.Montar(Novembro, [Cartao(1)], [Nov(20), new DateOnly(2026, 12, 25)]);

        c.FeriadosExtras.Order().ToArray().ShouldBe(new[] { Nov(20) });
        c.Feriados.Order().ToArray().ShouldBe(new[] { Nov(20) });
        c.DiasUteis.Count().ShouldBe(20);
    }

    [Fact]
    public void Sem_cartoes_so_valem_os_extras()
    {
        CalendarioCompetencia.Montar(Novembro, [], [Nov(2)]).DiasUteis.Count().ShouldBe(20);
    }
}
