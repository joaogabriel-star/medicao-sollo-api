using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-B (M2): valores por cargo, tabela do contrato. Valores fictícios (nenhum valor real entra em teste). Usa o
/// ÚLTIMO cargo da lista (o banco é compartilhado; nenhum outro teste lê esses campos).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ValoresCargoApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/cargos";

    private static async Task<List<CargoValoresDto>> ListarAsync(HttpClient cliente) =>
        (await cliente.GetFromJsonAsync<List<CargoValoresDto>>(Rota, ApiFixture.Json))!;

    [FactSkipSemBanco]
    public async Task Admin_define_e_so_admin_e_fiscalizacao_veem_os_valores()
    {
        using var admin = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargoId = (await ListarAsync(admin)).Last().Id;

        var resposta = await admin.PutAsJsonAsync($"{Rota}/{cargoId}/valores", new { valorPosto = 1111.11m, remuneracao = 2222.22m });
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await resposta.Content.ReadFromJsonAsync<CargoValoresDto>(ApiFixture.Json))!;
        dto.Id.ShouldBe(cargoId);
        dto.ValorPosto.ShouldBe(1111.11m);
        dto.Remuneracao.ShouldBe(2222.22m);

        foreach (var cliente in new[] { admin, fiscal, operador })
        {
            var item = (await ListarAsync(cliente)).Single(c => c.Id == cargoId);
            item.ValorPosto.ShouldBe(1111.11m);
            item.Remuneracao.ShouldBe(2222.22m);
        }

        // Preposta lista os cargos (admissão), mas os valores vêm null, inclusive no JSON.
        (await ListarAsync(preposta)).ShouldAllBe(c => c.ValorPosto == null && c.Remuneracao == null);
        var json = await preposta.GetStringAsync(Rota);
        json.ShouldContain("\"valorPosto\":null");
        json.ShouldNotContain("1111.11");

        // Substitui (sem vigência) e o log guarda o anterior e o novo.
        (await admin.PutAsJsonAsync($"{Rota}/{cargoId}/valores", new { valorPosto = 3333.33m, remuneracao = 4444.44m }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var item2 = (await ListarAsync(fiscal)).Single(c => c.Id == cargoId);
        item2.ValorPosto.ShouldBe(3333.33m);
        item2.Remuneracao.ShouldBe(4444.44m);

        var log = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "Cargo" && l.EntidadeId == cargoId.ToString() && l.Acao.Contains("(PUT /"))
            .OrderByDescending(l => l.Em)
            .FirstAsync());
        log.Detalhes.ShouldNotBeNull();
        log.Detalhes.ShouldContain("1111.11");
        log.Detalhes.ShouldContain("3333.33");
        log.Detalhes.ShouldContain("4444.44");
    }

    [FactSkipSemBanco]
    public async Task Put_so_admin_com_valores_maiores_que_zero()
    {
        using var admin = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var cargoId = (await ListarAsync(admin)).Last().Id;
        var rota = $"{Rota}/{cargoId}/valores";
        var corpo = new { valorPosto = 10m, remuneracao = 5m };

        foreach (var email in new[] { "fiscal@teste.local", "operador@teste.local", "preposta@teste.local", "leitura@teste.local", "sollo@teste.local" })
        {
            using var outro = await fixture.CriarClienteAutenticadoAsync(email);
            (await outro.PutAsJsonAsync(rota, corpo)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, email);
        }

        (await admin.PutAsJsonAsync($"{Rota}/{Guid.NewGuid()}/valores", corpo)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var antes = (await ListarAsync(admin)).Single(c => c.Id == cargoId);
        foreach (var invalido in new object[]
                 {
                     new { valorPosto = 0m, remuneracao = 5m },
                     new { valorPosto = 10m, remuneracao = -1m },
                     new { valorPosto = 10m },
                     new { remuneracao = 5m },
                 })
        {
            (await admin.PutAsJsonAsync(rota, invalido)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        // Nada mudou com os 400.
        var depois = (await ListarAsync(admin)).Single(c => c.Id == cargoId);
        depois.ShouldBe(antes);
    }

    [FactSkipSemBanco]
    public async Task Leitura_e_sollo_nao_listam_cargos()
    {
        foreach (var email in new[] { "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            (await cliente.GetAsync(Rota)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, email);
        }
    }
}
