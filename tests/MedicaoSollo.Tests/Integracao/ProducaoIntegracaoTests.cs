using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure;
using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// D31 no banco de testes (marcado "dev" pelo seed): o marcador, a recusa de Producao, o seed de produção e a criação dos
/// usuários do arquivo. Pessoas fictícias, e-mails em exemplo.invalid.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ProducaoIntegracaoTests(ApiFixture fixture)
{
    private const string SenhaProducao = "Senha-producao-ficticia-1";

    private static UsuarioProducao Ficticio(string nome, Perfil perfil) =>
        new(nome, $"pessoa.producao.{Guid.NewGuid():N}@exemplo.invalid", perfil);

    [FactSkipSemBanco]
    public async Task Seed_de_dev_grava_o_marcador_dev_e_nao_o_troca_ao_rodar_de_novo()
    {
        (await fixture.NoBancoAsync(db => TravasMarcador.LerAsync(db))).ShouldBe(AmbienteProducao.MarcadorDev);

        await InicializacaoBanco.AplicarMigrationsESeedAsync(fixture.Fabrica.Services, ApiFixture.SenhaSeed);

        (await fixture.NoBancoAsync(db => db.MarcadoresAmbiente.CountAsync())).ShouldBe(1);
        (await fixture.NoBancoAsync(db => TravasMarcador.LerAsync(db))).ShouldBe(AmbienteProducao.MarcadorDev);
    }

    [FactSkipSemBanco]
    public async Task Subir_como_Producao_num_banco_dev_e_recusado_e_como_dev_passa()
    {
        (await Should.ThrowAsync<TravaAmbienteException>(() => TravasMarcador.VerificarAoSubirAsync(fixture.Fabrica.Services, producao: true)))
            .Message.ShouldContain("marcado como 'dev'");
        await Should.NotThrowAsync(() => TravasMarcador.VerificarAoSubirAsync(fixture.Fabrica.Services, producao: false));
    }

    [FactSkipSemBanco]
    public async Task Producao_recusa_banco_com_usuarios_de_teste()
    {
        var erro = await Should.ThrowAsync<TravaAmbienteException>(
            () => fixture.NoBancoAsync(async db =>
            {
                await TravasProducao.ExigirSemUsuariosDeTesteAsync(db);
                return 0;
            }));

        erro.Message.ShouldContain("@teste.local");
    }

    [FactSkipSemBanco]
    public async Task Seed_de_producao_recusa_banco_marcado_dev_sem_pedir_senha_nem_criar_usuario()
    {
        var pedidas = 0;
        var usuario = Ficticio("Fulana Producao Ficticia", Perfil.Fiscal);

        var erro = await Should.ThrowAsync<TravaAmbienteException>(() => InicializacaoBanco.AplicarMigrationsESeedProducaoAsync(
            fixture.Fabrica.Services, [usuario], _ => { pedidas++; return SenhaProducao; }));

        erro.Message.ShouldContain("marcado como 'dev'");
        pedidas.ShouldBe(0);
        (await fixture.NoBancoAsync(db => db.Usuarios.AnyAsync(u => u.Email == usuario.Email))).ShouldBeFalse();
    }

    [FactSkipSemBanco]
    public async Task Banco_aceita_um_marcador_so()
    {
        // A chave é fixa ("ambiente"): um segundo marcador viola a chave primária.
        await Should.ThrowAsync<DbUpdateException>(() => fixture.NoBancoAsync(async db =>
        {
            db.MarcadoresAmbiente.Add(new MarcadorAmbiente(AmbienteProducao.MarcadorProducao, DateTimeOffset.UtcNow));
            return await db.SaveChangesAsync();
        }));

        (await fixture.NoBancoAsync(db => TravasMarcador.LerAsync(db))).ShouldBe(AmbienteProducao.MarcadorDev);
    }

    [FactSkipSemBanco]
    public async Task Seed_de_producao_cria_so_contrato_cargos_e_parametros_sem_usuarios()
    {
        var antes = await fixture.NoBancoAsync(db => db.Usuarios.CountAsync());

        await using (var escopo = fixture.Fabrica.Services.CreateAsyncScope())
        {
            await escopo.ServiceProvider.GetRequiredService<SeedInicial>().ExecutarProducaoAsync();
        }

        (await fixture.NoBancoAsync(db => db.Usuarios.CountAsync())).ShouldBe(antes);
        (await fixture.NoBancoAsync(db => db.Contratos.CountAsync(c => c.Numero == DadosSeed.NumeroContrato))).ShouldBe(1);
    }

    [FactSkipSemBanco]
    public async Task Usuarios_do_arquivo_sao_criados_com_acesso_ao_contrato_e_a_senha_so_e_pedida_para_quem_falta()
    {
        var fulana = Ficticio("Fulana Producao Ficticia", Perfil.Fiscal);
        var beltrano = Ficticio("Beltrano Producao Ficticio", Perfil.Gestor);

        var pedidas = new List<string>();
        (await CriarAsync([fulana], u => { pedidas.Add(u.Email); return SenhaProducao; })).ShouldBe((1, 0));
        (await CriarAsync([fulana, beltrano], u => { pedidas.Add(u.Email); return SenhaProducao; })).ShouldBe((1, 1));
        pedidas.ShouldBe(new[] { fulana.Email, beltrano.Email });

        using var cliente = fixture.CriarCliente();
        var resposta = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = beltrano.Email, senha = SenhaProducao });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var login = (await resposta.Content.ReadFromJsonAsync<LoginResponse>(ApiFixture.Json))!;
        login.Usuario.Perfil.ShouldBe(Perfil.Gestor);
        login.Usuario.ContratoIds.ShouldHaveSingleItem().ShouldBe(await fixture.ContratoSeedIdAsync());
    }

    [FactSkipSemBanco]
    public async Task Senha_curta_interrompe_sem_criar_o_usuario()
    {
        var usuario = Ficticio("Sicrana Producao Ficticia", Perfil.Operador);

        (await Should.ThrowAsync<InvalidOperationException>(() => CriarAsync([usuario], _ => "curta")))
            .Message.ShouldContain("12 caracteres");
        (await fixture.NoBancoAsync(db => db.Usuarios.AnyAsync(u => u.Email == usuario.Email))).ShouldBeFalse();
    }

    private async Task<(int Criados, int Existentes)> CriarAsync(IReadOnlyList<UsuarioProducao> usuarios, Func<UsuarioProducao, string> senhaDe)
    {
        await using var escopo = fixture.Fabrica.Services.CreateAsyncScope();
        return await escopo.ServiceProvider.GetRequiredService<CadastroUsuarioProducao>().CriarFaltantesAsync(usuarios, senhaDe);
    }
}
