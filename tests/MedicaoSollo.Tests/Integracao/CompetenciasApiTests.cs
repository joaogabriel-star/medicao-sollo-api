using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

[Collection(ColecaoApi.Nome)]
public sealed class CompetenciasApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Fiscal_cria_2026_09_em_rascunho_com_acoes_coerentes()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2026-09" });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var jsonCriada = await resposta.Content.ReadAsStringAsync();
        jsonCriada.ShouldContain("\"acoesPermitidas\":[\"processar\",\"enviar\"]"); // códigos kebab-case do contrato
        var criada = System.Text.Json.JsonSerializer.Deserialize<CompetenciaDetalheDto>(jsonCriada, ApiFixture.Json);
        resposta.Headers.Location.ShouldNotBeNull();
        resposta.Headers.Location.OriginalString.ShouldBe($"/api/v1/competencias/{criada!.Id}");
        criada.Mes.ShouldBe("2026-09");
        criada.Status.ShouldBe(StatusCompetencia.Rascunho);
        criada.DiasNoMes.ShouldBe(30);
        criada.ContratoId.ShouldBe(contratoId);
        criada.Totais.ShouldBeNull();
        criada.Pendencias.ShouldBe(new ContagemPendenciasDto(0, 0, 0));
        criada.AcoesPermitidas.ToArray().ShouldBe(new[] { AcaoCompetencia.Processar, AcaoCompetencia.Enviar });
        criada.Historico.Count.ShouldBe(1);
        criada.Historico[0].De.ShouldBeNull();
        criada.Historico[0].Para.ShouldBe(StatusCompetencia.Rascunho);
        criada.Historico[0].Por.ShouldBe("Fiscal COSEG (teste)");

        // Aparece na lista com status "Rascunho" (string no JSON).
        var listaJson = await fiscal.GetStringAsync($"/api/v1/contratos/{contratoId}/competencias");
        listaJson.ShouldContain("\"status\":\"Rascunho\"");
        var lista = await fiscal.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json);
        lista!.ShouldContain(c => c.Id == criada.Id && c.Status == StatusCompetencia.Rascunho);

        // v0.7 (Fase 1): o Gestor também processa e envia; a Leitura e a Sollo (solloOperaEnvio desligado) não têm ações.
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var vistaPeloGestor = await gestor.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{criada.Id}", ApiFixture.Json);
        vistaPeloGestor!.AcoesPermitidas.ToArray().ShouldBe(new[] { AcaoCompetencia.Processar, AcaoCompetencia.Enviar });

        foreach (var email in new[] { "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            var vista = await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{criada.Id}", ApiFixture.Json);
            vista!.AcoesPermitidas.ShouldBeEmpty(email);
        }
    }

    [FactSkipSemBanco]
    public async Task Criar_o_mesmo_mes_duas_vezes_devolve_409()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");
        var url = $"/api/v1/contratos/{contratoId}/competencias";

        (await operador.PostAsJsonAsync(url, new { mes = "2026-10" })).StatusCode.ShouldBe(HttpStatusCode.Created);
        var repetida = await operador.PostAsJsonAsync(url, new { mes = "2026-10" });

        repetida.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        repetida.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [TheorySkipSemBanco]
    [InlineData("2026-13")]
    [InlineData("2026-9")]
    [InlineData("setembro")]
    public async Task Mes_invalido_devolve_400(string mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var resposta = await gestor.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });

        resposta.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await resposta.Content.ReadAsStringAsync()).ShouldContain("mes");
    }

    [FactSkipSemBanco]
    public async Task Competencia_inexistente_devolve_404()
    {
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var resposta = await leitura.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}");

        resposta.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }
}
