using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Tests.Dominio;

public sealed class CadastrosTests
{
    [Fact]
    public void Nova_vigencia_encerra_a_anterior_no_dia_anterior()
    {
        var cargo = new Cargo(Guid.CreateVersion7(), "Recepcionista", null, null);
        var agosto = cargo.DefinirNovaVigencia(6282.49m, 2749.17m, 46.38m, new DateOnly(2026, 8, 1));

        var janeiro = cargo.DefinirNovaVigencia(6500.00m, 2850.00m, 47.00m, new DateOnly(2027, 1, 1));

        agosto.VigenciaFim.ShouldBe(new DateOnly(2026, 12, 31));
        janeiro.VigenciaFim.ShouldBeNull();
        cargo.ValorVigenteEm(new DateOnly(2026, 12, 31)).ShouldBe(agosto);
        cargo.ValorVigenteEm(new DateOnly(2027, 1, 1)).ShouldBe(janeiro);
        cargo.ValorVigenteEm(new DateOnly(2026, 7, 31)).ShouldBeNull();
    }

    [Fact]
    public void Nova_vigencia_nao_pode_comecar_antes_da_ultima()
    {
        var cargo = new Cargo(Guid.CreateVersion7(), "Recepcionista", null, null);
        cargo.DefinirNovaVigencia(6282.49m, 2749.17m, 46.38m, new DateOnly(2026, 8, 1));

        Should.Throw<ExcecaoDominio>(() => cargo.DefinirNovaVigencia(1m, 1m, 1m, new DateOnly(2026, 8, 1)));
        Should.Throw<ExcecaoDominio>(() => cargo.DefinirNovaVigencia(1m, 1m, 1m, new DateOnly(2026, 7, 1)));
    }

    [Fact]
    public void Cargo_corresponde_ao_nome_e_aos_aliases_sem_acento_nem_caixa()
    {
        var cargo = new Cargo(Guid.CreateVersion7(), "Técnico em Secretariado", new[] { "TEC SECRETARIADO" }, null);

        cargo.Corresponde("  tecnico   em secretariado ").ShouldBeTrue();
        cargo.Corresponde("Tec Secretariado").ShouldBeTrue();
        cargo.Corresponde("Secretário Executivo I").ShouldBeFalse();
        cargo.Corresponde("").ShouldBeFalse();
    }

    [Theory]
    [InlineData("2026-09", true, 30)]
    [InlineData("2028-02", true, 29)]
    [InlineData("2026-13", false, 0)]
    [InlineData("2026-9", false, 0)]
    [InlineData("26-09", false, 0)]
    [InlineData("2026/09", false, 0)]
    [InlineData("", false, 0)]
    public void Mes_competencia_aceita_so_AAAA_MM(string texto, bool valido, int dias)
    {
        MesCompetencia.TryParse(texto, out var mes).ShouldBe(valido);
        if (valido)
        {
            mes.ToString().ShouldBe(texto);
            mes.DiasNoMes.ShouldBe(dias);
        }
    }

    [Fact]
    public void Normalizacao_remove_acentos_e_espacos_extras()
    {
        TextoNormalizado.Normalizar("  Giovana   Yumi Claudino N. ").ShouldBe("GIOVANA YUMI CLAUDINO N.");
        TextoNormalizado.Normalizar("Secretário Executivo II – Bilíngue").ShouldBe("SECRETARIO EXECUTIVO II – BILINGUE");
        TextoNormalizado.LimparEspacos("  ASS.   ADMINISTRATIVO ").ShouldBe("ASS. ADMINISTRATIVO");
    }

    [Fact]
    public void Cpf_mascarado_troca_os_dois_ultimos_digitos()
    {
        Cpf.Mascarar("054.841.861-23").ShouldBe("054.841.861-XX");
        Cpf.Mascarar("054.841.861-XX").ShouldBe("054.841.861-XX");
    }

    [Fact]
    public void Valores_do_contrato_sem_vigencia_substituem_e_exigem_maior_que_zero()
    {
        var cargo = new Cargo(Guid.NewGuid(), "Cargo Ficticio", null, null);
        cargo.ValorPostoContrato.ShouldBeNull();
        cargo.RemuneracaoContrato.ShouldBeNull();

        cargo.DefinirValoresContrato(100.50m, 80.25m);
        cargo.DefinirValoresContrato(200m, 150m);
        cargo.ValorPostoContrato.ShouldBe(200m);
        cargo.RemuneracaoContrato.ShouldBe(150m);
        cargo.Valores.ShouldBeEmpty(); // o histórico antigo (com vigência) não é tocado

        Should.Throw<ExcecaoDominio>(() => cargo.DefinirValoresContrato(0m, 1m));
        Should.Throw<ExcecaoDominio>(() => cargo.DefinirValoresContrato(1m, -1m));
        cargo.ValorPostoContrato.ShouldBe(200m);
    }
}
