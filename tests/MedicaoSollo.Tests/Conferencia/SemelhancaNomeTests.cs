using MedicaoSollo.Infrastructure.Conferencia;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>nameSim do Conferidor, com nomes FICTÍCIOS.</summary>
public sealed class SemelhancaNomeTests
{
    [Theory]
    [InlineData("José da Silva Fictício", "JOSE DASILVA FICTICIO", 1.0)]  // sem acento, espaço e caixa
    [InlineData("ANA FICTICIA PRIMEIRA", "ANA FICTICIA PRI", 0.95)]      // truncado com 10+ letras
    [InlineData("ANA FICTICIA PRI", "ANA FICTICIA PRIMEIRA", 0.95)]      // a ordem não importa
    [InlineData("", "ANA", 0.0)]
    [InlineData(null, "ANA", 0.0)]
    public void Casos_fixos(string? a, string? b, double esperado)
    {
        SemelhancaNome.Calcular(a, b).ShouldBe(esperado, 1e-9);
    }

    [Fact]
    public void Truncado_curto_cai_no_Levenshtein()
    {
        // "ANAFIC" (6 letras) × "ANAFICTICIA" (11): distância 5.
        SemelhancaNome.Calcular("ANA FIC", "ANA FICTICIA").ShouldBe(1 - 5.0 / 11, 1e-9);
    }

    [Fact]
    public void Um_erro_de_leitura_fica_acima_do_corte()
    {
        // "BRUNOFICTICIO" × "BRUNOFICTICIA": distância 1 em 13.
        var nota = SemelhancaNome.Calcular("BRUNO FICTICIO", "BRUNO FICTICIA");

        nota.ShouldBe(1 - 1.0 / 13, 1e-9);
        nota.ShouldBeGreaterThanOrEqualTo(SemelhancaNome.Minima);
    }

    [Fact]
    public void Nomes_diferentes_ficam_abaixo_do_corte()
    {
        SemelhancaNome.Calcular("ANA FICTICIA PRIMEIRA", "BRUNO FICTICIO SEGUNDO").ShouldBeLessThan(SemelhancaNome.Minima);
    }

    [Fact]
    public void Compactar_deixa_so_letras_e_digitos_normalizados()
    {
        SemelhancaNome.Compactar("Ana-Fictícia d'Ávila 2").ShouldBe("ANAFICTICIADAVILA2");
    }
}
