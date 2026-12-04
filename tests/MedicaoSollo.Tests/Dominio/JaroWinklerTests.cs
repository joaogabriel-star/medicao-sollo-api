using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Tests.Dominio;

public sealed class JaroWinklerTests
{
    // Exemplos clássicos da literatura de Jaro-Winkler (Winkler, 1990), não são pessoas.
    [Theory]
    [InlineData("MARTHA", "MARHTA", 0.9611)]
    [InlineData("DWAYNE", "DUANE", 0.8400)]
    [InlineData("DIXON", "DICKSONX", 0.8133)]
    [InlineData("ABC", "ABC", 1.0)]
    [InlineData("ABC", "XYZ", 0.0)]
    [InlineData("", "", 1.0)]
    [InlineData("ABC", "", 0.0)]
    public void Valores_de_referencia(string a, string b, double esperado) =>
        Math.Round(JaroWinkler.Similaridade(a, b), 4).ShouldBe(esperado);

    [Fact]
    public void E_simetrica() =>
        JaroWinkler.Similaridade("ALFA FICTICIA DE T.", "ALFA FICTICIA DE TESTE M.")
            .ShouldBe(JaroWinkler.Similaridade("ALFA FICTICIA DE TESTE M.", "ALFA FICTICIA DE T."), 1e-12);

    [Fact]
    public void Nome_abreviado_no_fim_passa_do_corte_e_nome_diferente_nao()
    {
        JaroWinkler.Similaridade("ALFA FICTICIA DE T.", "ALFA FICTICIA DE TESTE M.").ShouldBeGreaterThanOrEqualTo(0.85);
        JaroWinkler.Similaridade("ALFA FICTICIA DE TESTE M.", "ZETA OUTRA PESSOA K.").ShouldBeLessThan(0.85);
    }
}
