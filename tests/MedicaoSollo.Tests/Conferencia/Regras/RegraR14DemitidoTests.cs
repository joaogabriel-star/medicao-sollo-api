using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Regras;

namespace MedicaoSollo.Tests.Conferencia.Regras;

/// <summary>
/// Etapa 3c, passo 3 (docs/01 R14, v0.8 de 08/12): linha sem cartão de quem foi demitido no 1º dia útil da
/// competência ou antes (nenhum dia útil trabalhado) não gera R14; quem trabalhou ao menos um dia continua gerando.
/// Novembro/2026 fictício: dia 1 é domingo e o dia 2 (Finados) é feriado, então o 1º dia útil é 03/11.
/// </summary>
public sealed class RegraR14DemitidoTests
{
    private static readonly MesCompetencia Novembro = MesCompetencia.De(2026, 11);
    private static readonly DateOnly PrimeiroDiaUtil = new(2026, 11, 3);
    private static readonly Guid Ana = Guid.NewGuid();

    private static DateOnly Dia(int d) => new(2026, 11, d);

    private static LinhaConferida SemCartao() =>
        new(new LinhaMedicao { ColaboradorId = Ana, LinhaPlanilha = 7, ValorPosto = 6000m }, null, null, [], []);

    private static LancamentoPlanilha Lancamento(DateOnly? demissao)
    {
        var l = new LancamentoPlanilha { LinhaPlanilha = 7, NomeNaPlanilha = "LINHA FICTICIA", Demissao = demissao };
        l.VincularAutomaticamente(Ana);
        return l;
    }

    private static List<PendenciaGerada> R14(DateOnly? demissao, DateOnly? primeiroDiaUtil = null) =>
        GeradorPendencias.Gerar(new EntradaRegras(
                Novembro, [SemCartao()], [], new Dictionary<Guid, IReadOnlySet<DateOnly>>(), [],
                Lancamentos: [Lancamento(demissao)], PrimeiroDiaUtil: primeiroDiaUtil ?? PrimeiroDiaUtil))
            .Where(p => p.Regra == RegraId.R14)
            .ToList();

    [Theory]
    [InlineData(2)] // feriado, antes do 1º dia útil
    [InlineData(3)] // no 1º dia útil
    public void Demitido_ate_o_primeiro_dia_util_nao_gera_R14(int dia)
    {
        R14(Dia(dia)).ShouldBeEmpty();
    }

    [Fact]
    public void Demitido_antes_da_competencia_nao_gera_R14()
    {
        R14(new DateOnly(2026, 10, 31)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(4)]  // trabalhou o dia 3
    [InlineData(30)]
    public void Demitido_depois_do_primeiro_dia_util_continua_com_R14(int dia)
    {
        var r14 = R14(Dia(dia)).ShouldHaveSingleItem();
        (r14.Variante, r14.Severidade, r14.LinhaPlanilha).ShouldBe(("sem-cartao", Severidade.Pendencia, (int?)7));
    }

    [Fact]
    public void Sem_demissao_continua_com_R14()
    {
        R14(null).ShouldHaveSingleItem().Variante.ShouldBe("sem-cartao");
    }

    [Fact]
    public void Feriado_do_calendario_muda_o_primeiro_dia_util()
    {
        // Sem o feriado de Finados no calendário, o 1º dia útil é 02/11: quem saiu no dia 3 trabalhou o dia 2.
        R14(Dia(3), primeiroDiaUtil: Dia(2)).ShouldHaveSingleItem();
        RegraR14.SemDiaUtilTrabalhado(Dia(3), Novembro, Dia(3)).ShouldBeTrue();
        RegraR14.SemDiaUtilTrabalhado(Dia(3), Novembro, Dia(2)).ShouldBeFalse();
    }

    [Fact]
    public void Sem_calendario_usa_o_primeiro_dia_de_semana_do_mes()
    {
        RegraR14.SemDiaUtilTrabalhado(Dia(2), Novembro).ShouldBeTrue();  // segunda-feira
        RegraR14.SemDiaUtilTrabalhado(Dia(3), Novembro).ShouldBeFalse();
    }

    [Fact]
    public void A_excecao_so_vale_para_quem_esta_sem_cartao()
    {
        var comCartao = new LinhaConferida(
            new LinhaMedicao { ColaboradorId = Ana, LinhaPlanilha = 7, ValorPosto = 6000m },
            new ContaPonto(1, 0, 0, 0, [], [], [], []), null, [], []);

        RegraR14.SemCartao(comCartao, Dia(10), Novembro, PrimeiroDiaUtil).ShouldBeEmpty(); // tem cartão: nada de R14
        RegraR14.SemCartao(SemCartao(), Dia(10), Novembro, PrimeiroDiaUtil).ShouldHaveSingleItem();
    }

    [Fact]
    public void Calendario_da_competencia_expoe_o_primeiro_dia_util()
    {
        CalendarioCompetencia.Montar(Novembro, [], [Dia(2)]).PrimeiroDiaUtil.ShouldBe(Dia(3));
        CalendarioCompetencia.Montar(Novembro, [], []).PrimeiroDiaUtil.ShouldBe(Dia(2));
    }
}
