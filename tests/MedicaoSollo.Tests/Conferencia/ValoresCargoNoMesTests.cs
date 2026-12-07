using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Valor do cargo na competência (dia 1) e os avisos CARGO_SEM_VALOR_VIGENTE e CARGO_VIGENCIA_NO_MES (Q29).</summary>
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
    public void Vale_o_valor_vigente_no_dia_1_mesmo_com_repactuacao_no_meio_do_mes()
    {
        var cargo = NovoCargo("Cargo A", new DateOnly(2026, 1, 1), Nov(15));

        ValoresCargoNoMes.Vigente(cargo, Novembro)!.ValorPosto.ShouldBe(1000m);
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
        aviso.Mensagem.ShouldContain("Cargo B");
        aviso.Mensagem.ShouldContain("15/11/2026");
    }

    [Fact]
    public void Cargo_sem_valor_vigente_no_dia_1()
    {
        var cargo = NovoCargo("Cargo D", Nov(10));

        ValoresCargoNoMes.Vigente(cargo, Novembro).ShouldBeNull();
        var aviso = ValoresCargoNoMes.SemValorVigente(37, Novembro);
        (aviso.Codigo, aviso.Linha).ShouldBe((CodigosAvisoPlanilha.CargoSemValorVigente, (int?)37));
        aviso.Mensagem.ShouldStartWith("Linha 37:");
    }
}
