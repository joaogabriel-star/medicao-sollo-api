using MedicaoSollo.Infrastructure.Ambientes;

namespace MedicaoSollo.Tests.Ambientes;

/// <summary>Incidente de 11/12: em Producao, a API não sobe com migration pendente. Sem banco.</summary>
public sealed class TravaMigrationsTests
{
    [Fact]
    public void Banco_em_dia_sobe()
    {
        var pendentes = TravaMigrations.Pendentes(["2026_A", "2026_B"], ["2026_A", "2026_B"]);

        pendentes.ShouldBeEmpty();
        Should.NotThrow(() => TravaMigrations.Verificar(pendentes));
    }

    [Fact]
    public void Migration_do_codigo_que_falta_no_banco_impede_a_subida_e_manda_rodar_copia_e_seed()
    {
        var pendentes = TravaMigrations.Pendentes(["2026_A", "2026_C", "2026_B"], ["2026_A"]);

        pendentes.ShouldBe(["2026_B", "2026_C"]);
        var erro = Should.Throw<TravaAmbienteException>(() => TravaMigrations.Verificar(pendentes));
        erro.Message.ShouldContain("2026_B, 2026_C");
        erro.Message.ShouldContain("exportar-dados");
        erro.Message.ShouldContain("-- seed");
    }

    [Fact]
    public void Banco_a_frente_do_codigo_sobe_para_o_redeploy_da_versao_anterior()
    {
        TravaMigrations.Pendentes(["2026_A"], ["2026_A", "2026_B"]).ShouldBeEmpty();
    }
}
