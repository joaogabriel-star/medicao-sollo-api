using MedicaoSollo.Infrastructure.Ambientes;

namespace MedicaoSollo.Tests.Ambientes;

/// <summary>D31, trava do marcador "ambiente" do banco, conferido ao subir e antes do seed. Sem banco.</summary>
public sealed class TravasMarcadorTests
{
    [Fact]
    public void Producao_sobe_com_banco_marcado_producao()
    {
        Should.NotThrow(() => TravasMarcador.Verificar(producao: true, AmbienteProducao.MarcadorProducao));
    }

    [Fact]
    public void Producao_recusa_banco_marcado_dev()
    {
        Should.Throw<TravaAmbienteException>(() => TravasMarcador.Verificar(producao: true, AmbienteProducao.MarcadorDev))
            .Message.ShouldContain("marcado como 'dev'");
    }

    [Fact]
    public void Producao_recusa_banco_sem_marcador_e_manda_rodar_o_seed()
    {
        Should.Throw<TravaAmbienteException>(() => TravasMarcador.Verificar(producao: true, null))
            .Message.ShouldContain("seed de produção");
    }

    [Fact]
    public void Fora_de_producao_recusa_banco_marcado_producao()
    {
        Should.Throw<TravaAmbienteException>(() => TravasMarcador.Verificar(producao: false, AmbienteProducao.MarcadorProducao))
            .Message.ShouldContain("marcado como 'producao'");
    }

    [Theory]
    [InlineData("dev")]
    [InlineData(null)]
    public void Fora_de_producao_sobe_com_dev_ou_sem_marcador(string? marcador)
    {
        Should.NotThrow(() => TravasMarcador.Verificar(producao: false, marcador));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Marcador_desconhecido_e_recusado(bool producao)
    {
        Should.Throw<TravaAmbienteException>(() => TravasMarcador.Verificar(producao, "piloto"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Seed_aceita_banco_novo_sem_marcador(bool producao)
    {
        Should.NotThrow(() => TravasMarcador.VerificarAntesDoSeed(producao, null));
    }

    [Theory]
    [InlineData(true, "dev")]
    [InlineData(false, "producao")]
    public void Seed_recusa_banco_do_outro_ambiente(bool producao, string marcador)
    {
        Should.Throw<TravaAmbienteException>(() => TravasMarcador.VerificarAntesDoSeed(producao, marcador));
    }

    [Fact]
    public void Marcador_e_nome_de_cada_ambiente()
    {
        AmbienteProducao.Marcador(producao: true).ShouldBe("producao");
        AmbienteProducao.Marcador(producao: false).ShouldBe("dev");
        AmbienteProducao.EhProducao("Producao").ShouldBeTrue();
        AmbienteProducao.EhProducao("producao").ShouldBeTrue();
        AmbienteProducao.EhProducao("Development").ShouldBeFalse();
        AmbienteProducao.EhProducao("Testing").ShouldBeFalse();
        AmbienteProducao.EhProducao("Production").ShouldBeFalse(); // o nome do perfil é "Producao", sem tradução automática
    }
}
