using MedicaoSollo.Infrastructure;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

[Collection(ColecaoApi.Nome)]
public sealed class SeedTests(ApiFixture fixture)
{
    private sealed record Contagens(int Contratos, int Cargos, int Valores, int Usuarios, int Vinculos);

    [FactSkipSemBanco]
    public async Task Seed_rodado_varias_vezes_nao_duplica()
    {
        var antes = await fixture.NoBancoAsync(ContarAsync);

        // A fixture já rodou o seed uma vez; roda mais duas.
        await InicializacaoBanco.AplicarMigrationsESeedAsync(fixture.Fabrica.Services, ApiFixture.SenhaSeed);
        await InicializacaoBanco.AplicarMigrationsESeedAsync(fixture.Fabrica.Services, ApiFixture.SenhaSeed);

        var depois = await fixture.NoBancoAsync(ContarAsync);
        depois.ShouldBe(antes);
        depois.Contratos.ShouldBe(1);
        depois.Cargos.ShouldBe(8);
        depois.Usuarios.ShouldBe(6); // D35: + preposta@teste.local
        depois.Vinculos.ShouldBe(6);
    }

    [FactSkipSemBanco]
    public async Task Seed_sem_senha_falha_com_mensagem_clara()
    {
        var erro = await Should.ThrowAsync<InvalidOperationException>(
            () => InicializacaoBanco.AplicarMigrationsESeedAsync(fixture.Fabrica.Services, senhaSeed: null));

        erro.Message.ShouldContain("SEED_DEFAULT_PASSWORD");
    }

    [FactSkipSemBanco]
    public async Task Senha_e_guardada_como_hash()
    {
        var hash = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == "gestor@teste.local").Select(u => u.SenhaHash).SingleAsync());

        hash.ShouldNotBe(ApiFixture.SenhaSeed);
        hash.ShouldNotContain(ApiFixture.SenhaSeed);
    }

    private static async Task<Contagens> ContarAsync(MedicaoSolloDbContext db)
    {
        // Filtra pelos dados do seed: outros testes criam contratos, vigências e usuários próprios
        // (ProducaoIntegracaoTests cria usuários fictícios com acesso a este contrato).
        var contrato = await db.Contratos.SingleAsync(c => c.Numero == "22/2025");
        var cargoIds = await db.Cargos.Where(c => c.ContratoId == contrato.Id).Select(c => c.Id).ToListAsync();
        var usuariosSeed = await db.Usuarios.Where(u => u.Email.EndsWith("@teste.local")).Select(u => u.Id).ToListAsync();

        return new Contagens(
            await db.Contratos.CountAsync(c => c.Numero == "22/2025"),
            cargoIds.Count,
            await db.ValoresCargo.CountAsync(v => cargoIds.Contains(v.CargoId)),
            usuariosSeed.Count,
            await db.UsuariosContratos.CountAsync(v => v.ContratoId == contrato.Id && usuariosSeed.Contains(v.UsuarioId)));
    }
}
