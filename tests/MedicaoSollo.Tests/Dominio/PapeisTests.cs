using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>D35 (docs/04 seção 2; coordenação 10/12): perfil → papel.</summary>
public class PapeisTests
{
    [Theory]
    [InlineData(Perfil.Gestor, Papel.Admin)]
    [InlineData(Perfil.Fiscal, Papel.Fiscalizacao)]
    [InlineData(Perfil.Operador, Papel.Fiscalizacao)]
    [InlineData(Perfil.Preposta, Papel.Preposta)]
    [InlineData(Perfil.Leitura, Papel.Leitura)]
    [InlineData(Perfil.Sollo, Papel.Sollo)]
    public void Cada_perfil_tem_o_seu_papel(Perfil perfil, Papel papel) => Papeis.De(perfil).ShouldBe(papel);

    [Fact]
    public void Todo_perfil_tem_papel() =>
        Enum.GetValues<Perfil>().ShouldAllBe(p => Enum.IsDefined(Papeis.De(p)));

    [Fact]
    public void Perfis_de_cada_grupo_das_rotas_novas()
    {
        Papeis.PerfisCom(Papel.Admin).ShouldBe([Perfil.Gestor]);
        Papeis.PerfisCom(Papel.Admin, Papel.Preposta).ShouldBe([Perfil.Gestor, Perfil.Preposta], ignoreOrder: true);
        Papeis.PerfisCom(Papel.Admin, Papel.Fiscalizacao, Papel.Preposta)
            .ShouldBe([Perfil.Operador, Perfil.Fiscal, Perfil.Gestor, Perfil.Preposta], ignoreOrder: true);
    }
}
