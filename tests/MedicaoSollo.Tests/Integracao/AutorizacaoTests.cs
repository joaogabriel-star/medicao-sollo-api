using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>Matriz de permissões (docs/02 seção 6) e acesso por contrato (contratoIds).</summary>
[Collection(ColecaoApi.Nome)]
public sealed class AutorizacaoTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Sollo_nao_consegue_alterar_parametros()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var parametros = await gestor.GetFromJsonAsync<ParametrosDto>($"/api/v1/contratos/{contratoId}/parametros", ApiFixture.Json);

        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        var resposta = await sollo.PutAsJsonAsync($"/api/v1/contratos/{contratoId}/parametros", parametros, ApiFixture.Json);

        resposta.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", HttpStatusCode.Forbidden)]
    [InlineData("operador@teste.local", HttpStatusCode.OK)]
    [InlineData("fiscal@teste.local", HttpStatusCode.OK)]
    [InlineData("gestor@teste.local", HttpStatusCode.OK)]
    [InlineData("leitura@teste.local", HttpStatusCode.OK)]
    public async Task Ler_parametros_e_para_O_F_G_L(string email, HttpStatusCode esperado)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

        var resposta = await cliente.GetAsync($"/api/v1/contratos/{contratoId}/parametros");

        resposta.StatusCode.ShouldBe(esperado);
    }

    [TheorySkipSemBanco]
    [InlineData("operador@teste.local")]
    [InlineData("fiscal@teste.local")]
    [InlineData("leitura@teste.local")]
    [InlineData("sollo@teste.local")]
    public async Task So_o_gestor_altera_parametros(string email)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var parametros = await gestor.GetFromJsonAsync<ParametrosDto>($"/api/v1/contratos/{contratoId}/parametros", ApiFixture.Json);

        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
        var resposta = await cliente.PutAsJsonAsync($"/api/v1/contratos/{contratoId}/parametros", parametros, ApiFixture.Json);

        resposta.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [FactSkipSemBanco]
    public async Task Gestor_altera_parametros_e_valida_o_conteudo()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var url = $"/api/v1/contratos/{contratoId}/parametros";
        var originais = await gestor.GetFromJsonAsync<ParametrosDto>(url, ApiFixture.Json);

        // Inválido: divisor zero → 400 com o campo no "errors".
        var invalido = await gestor.PutAsJsonAsync(url, originais! with { DivisorHoraDia = 0m }, ApiFixture.Json);
        invalido.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await invalido.Content.ReadAsStringAsync()).ShouldContain("divisorHoraDia");

        // Válido: tolerância de chegada 45 → 200, e depois volta ao original.
        var alterado = await gestor.PutAsJsonAsync(url, originais with { ToleranciaChegadaCoberturaMinutos = 45 }, ApiFixture.Json);
        alterado.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await alterado.Content.ReadFromJsonAsync<ParametrosDto>(ApiFixture.Json))!.ToleranciaChegadaCoberturaMinutos.ShouldBe(45);

        var restaurado = await gestor.PutAsJsonAsync(url, originais, ApiFixture.Json);
        restaurado.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>
    /// v0.7 (Fase 1): O F G criam competência e já recebem "processar" e "enviar". Um mês por perfil.
    /// A Sollo depende de solloOperaEnvio: ver SolloOperaEnvioTests.
    /// </summary>
    [TheorySkipSemBanco]
    [InlineData("operador@teste.local", "2040-02")]
    [InlineData("fiscal@teste.local", "2040-03")]
    [InlineData("gestor@teste.local", "2040-04")]
    public async Task Fiscalizacao_cria_competencia(string email, string mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

        var resposta = await cliente.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var criada = await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json);
        criada!.AcoesPermitidas.ToArray().ShouldBe(new[] { AcaoCompetencia.Processar, AcaoCompetencia.Enviar });
    }

    [FactSkipSemBanco]
    public async Task Leitura_nao_cria_competencia()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var resposta = await leitura.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2040-05" });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [FactSkipSemBanco]
    public async Task Sollo_nao_ve_colaboradores_nem_auditoria()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        (await sollo.GetAsync($"/api/v1/contratos/{contratoId}/colaboradores")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await sollo.GetAsync("/api/v1/auditoria")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [FactSkipSemBanco]
    public async Task Usuario_nao_acessa_contrato_fora_do_seu_token()
    {
        // Um segundo contrato, ao qual nenhum usuário de teste tem acesso.
        var outroId = await fixture.NoBancoAsync(async db =>
        {
            var outro = new Contrato(
                $"TESTE {Guid.NewGuid():N}"[..30],
                "Outro órgão",
                "Outra empresa",
                "00.000.000/0001-00",
                "Objeto de teste",
                new DateOnly(2026, 1, 1),
                null);
            db.Contratos.Add(outro);
            await db.SaveChangesAsync();
            return outro.Id;
        });

        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        (await gestor.GetAsync($"/api/v1/contratos/{outroId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await gestor.GetAsync($"/api/v1/contratos/{outroId}/cargos")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await gestor.GetAsync($"/api/v1/contratos/{outroId}/competencias")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var visiveis = await gestor.GetFromJsonAsync<List<ContratoDto>>("/api/v1/contratos", ApiFixture.Json);
        visiveis!.ShouldNotContain(c => c.Id == outroId);
    }
}
