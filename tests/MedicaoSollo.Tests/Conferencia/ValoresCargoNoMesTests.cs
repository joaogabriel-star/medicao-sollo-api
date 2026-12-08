using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Valores do cargo na competência (Q29: média ponderada pelos dias corridos) e os avisos de cargo.</summary>
public sealed class ValoresCargoNoMesTests
{
    private static Cargo NovoCargo(string nome, params DateOnly[] inicios)
    {
        var cargo = new Cargo(Guid.NewGuid(), nome, null, null);
        var valor = 1000m;
        foreach (var inicio in inicios)
        {
            cargo.DefinirNovaVigencia(valor, valor / 2, 40m, inicio);
            valor += 100m;
        }

        return cargo;
    }

    [Fact]
    public void Uma_vigencia_so_vale_o_proprio_valor()
    {
        var tabela = ValoresCargoNoMes.NoMes(NovoCargo("Cargo A", new DateOnly(2026, 1, 1)), Novembro)!;

        (tabela.ValorPosto, tabela.Remuneracao, tabela.VaDiaCorrido, tabela.Proporcional).ShouldBe((1000m, 500m, 40m, false));
    }

    [Fact]
    public void Q29_vigencia_que_comeca_no_dia_15_vira_media_ponderada_pelos_dias_corridos()
    {
        // Novembro/2026: dias 1 a 14 (14 dias) com 1000/500, dias 15 a 30 (16 dias) com 1100/550.
        var tabela = ValoresCargoNoMes.NoMes(NovoCargo("Cargo A", new DateOnly(2026, 1, 1), Nov(15)), Novembro)!;

        tabela.ValorPosto.ShouldBe((1000m * 14 + 1100m * 16) / 30); // 1.053,333…
        tabela.Remuneracao.ShouldBe((500m * 14 + 550m * 16) / 30);
        tabela.Proporcional.ShouldBeTrue();
        tabela.Vigentes.Select(v => v.ValorPosto).ToArray().ShouldBe(new[] { 1000m, 1100m });
    }

    [Fact]
    public void Q29_va_usa_o_valor_de_cada_dia()
    {
        var cargo = new Cargo(Guid.NewGuid(), "Cargo VA", null, null);
        cargo.DefinirNovaVigencia(1000m, 500m, 40m, new DateOnly(2026, 1, 1));
        cargo.DefinirNovaVigencia(1100m, 550m, 50m, Nov(15));
        var tabela = ValoresCargoNoMes.NoMes(cargo, Novembro)!;

        // 3 dias antes do dia 15 (40) e 1 depois (50): média 42,50, e 42,50 × 4 = 170 = 40 × 3 + 50.
        tabela.VaDiaMedio([Nov(3), Nov(4), Nov(5), Nov(16)]).ShouldBe(42.5m);
        tabela.VaDiaMedio([]).ShouldBe((40m * 14 + 50m * 16) / 30); // sem cartão: pelos dias corridos
    }

    [Fact]
    public void Vigencia_que_comeca_dentro_do_mes_gera_um_aviso_por_cargo()
    {
        var noMeio = NovoCargo("Cargo B", new DateOnly(2026, 1, 1), Nov(15));
        var noDia1 = NovoCargo("Cargo A", new DateOnly(2026, 1, 1), Nov(1));
        var noMesSeguinte = NovoCargo("Cargo C", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 1));

        var avisos = ValoresCargoNoMes.VigenciasNoMes([noMeio, noMeio, noDia1, noMesSeguinte], Novembro);

        var aviso = avisos.ShouldHaveSingleItem();
        aviso.Codigo.ShouldBe(CodigosAvisoPlanilha.CargoVigenciaNoMes);
        aviso.Linha.ShouldBeNull();
        aviso.Mensagem.ShouldBe("O cargo 'Cargo B' tem nova vigência a partir de 15/11/2026. O cálculo foi proporcional aos dias de cada vigência.");
    }

    [Fact]
    public void Cargo_sem_valor_vigente_no_dia_1()
    {
        var cargo = NovoCargo("Cargo D", Nov(10));

        ValoresCargoNoMes.NoMes(cargo, Novembro).ShouldBeNull();
        var aviso = ValoresCargoNoMes.SemValorVigente(37, Novembro);
        (aviso.Codigo, aviso.Linha).ShouldBe((CodigosAvisoPlanilha.CargoSemValorVigente, (int?)37));
        aviso.Mensagem.ShouldStartWith("Linha 37:");
    }
}
