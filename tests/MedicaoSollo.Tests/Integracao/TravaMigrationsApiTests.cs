using MedicaoSollo.Infrastructure.Ambientes;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>A trava lê as migrations do código e as do banco de verdade: no banco de testes (migrado pela fixture), nada pendente.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class TravaMigrationsApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Banco_migrado_pela_fixture_nao_tem_pendencia()
    {
        await Should.NotThrowAsync(() => TravaMigrations.ExigirSemPendentesAsync(fixture.Fabrica.Services));
    }
}
