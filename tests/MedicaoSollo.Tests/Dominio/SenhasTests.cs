using MedicaoSollo.Api.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>D35 (docs/04, item 4): senha temporária, regras da nova senha, último admin e papel → perfil.</summary>
public class SenhasTests
{
    [Fact]
    public void Senha_temporaria_tem_14_caracteres_sem_os_ambiguos_e_muda_a_cada_vez()
    {
        var senhas = Enumerable.Range(0, 50).Select(_ => Senhas.GerarTemporaria()).ToList();

        senhas.ShouldAllBe(s => s.Length == Senhas.TamanhoTemporaria);
        senhas.ShouldAllBe(s => s.IndexOfAny("0O1lI".ToCharArray()) < 0);
        senhas.Distinct().Count().ShouldBe(50);
        Senhas.TamanhoTemporaria.ShouldBeGreaterThanOrEqualTo(Senhas.Minimo);
    }

    [Theory]
    [InlineData(null, "atual-qualquer", false)]
    [InlineData("curta-123", "atual-qualquer", false)]            // 9
    [InlineData("exatos-10!", "atual-qualquer", true)]            // 10
    [InlineData("          a", "atual-qualquer", false)]          // espaços não contam
    [InlineData("mesma-senha-123", "mesma-senha-123", false)]
    public void Nova_senha(string? nova, string atual, bool serve)
    {
        (Senhas.ProblemaNovaSenha(nova, atual) is null).ShouldBe(serve);
    }

    [Fact]
    public void Nova_senha_tem_maximo()
    {
        Senhas.ProblemaNovaSenha(new string('a', Senhas.Maximo), "x").ShouldBeNull();
        Senhas.ProblemaNovaSenha(new string('a', Senhas.Maximo + 1), "x").ShouldNotBeNull();
    }

    [Theory]
    [InlineData(true, false, 0, true)]    // último admin ativo deixando de ser admin ativo
    [InlineData(true, false, 1, false)]   // há outro admin ativo
    [InlineData(true, true, 0, false)]    // continua admin ativo (ex.: só trocou o nome)
    [InlineData(false, false, 0, false)]  // não era admin ativo
    public void Ultimo_admin(bool era, bool continua, int outros, bool bloqueia)
    {
        RegraUltimoAdmin.Bloqueia(era, continua, outros).ShouldBe(bloqueia);
    }

    [Theory]
    [InlineData(Papel.Admin, Perfil.Gestor)]
    [InlineData(Papel.Fiscalizacao, Perfil.Fiscal)]
    [InlineData(Papel.Preposta, Perfil.Preposta)]
    public void Papel_gerenciavel_vira_perfil(Papel papel, Perfil perfil)
    {
        Papeis.PerfilPadrao(papel).ShouldBe(perfil);
        Papeis.De(perfil).ShouldBe(papel);
    }

    [Theory]
    [InlineData(Papel.Leitura)]
    [InlineData(Papel.Sollo)]
    public void Leitura_e_sollo_nao_sao_gerenciados_pela_tela(Papel papel)
    {
        Papeis.Gerenciaveis.ShouldNotContain(papel);
        Should.Throw<ArgumentOutOfRangeException>(() => Papeis.PerfilPadrao(papel));
    }
}
