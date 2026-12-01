using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Restrição de valores para a Sollo (docs/02 seção 3.7): antes de Fechada, o BACKEND envia
/// totais e imr como null e /medicao/totais responde 403. A partir de Fechada, a Sollo vê tudo.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RestricaoValoresSolloTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Sollo_nao_recebe_imr_nem_totais_antes_de_fechada_mas_os_outros_perfis_recebem_o_imr()
    {
        var competenciaId = await CriarCompetenciaComImrAsync("2031-01");

        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        // Sollo: imr e totais nulos no JSON. O que o navegador recebe é o que conta, então confere o texto.
        var jsonSollo = await sollo.GetStringAsync($"/api/v1/competencias/{competenciaId}");
        jsonSollo.ShouldContain("\"imr\":null");
        jsonSollo.ShouldContain("\"totais\":null");

        // Gestor e Leitura veem o IMR: 2 ocorrências × 6 pontos = 12 pontos, faixa 0–25 = 0%.
        foreach (var cliente in new[] { gestor, leitura })
        {
            var detalhe = await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
            detalhe!.Imr.ShouldNotBeNull();
            detalhe.Imr.Pontos.ShouldBe(12);
            detalhe.Imr.DescontoPercentual.ShouldBe(0m);
        }
    }

    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", "2032-01", HttpStatusCode.Forbidden)]
    [InlineData("operador@teste.local", "2032-02", HttpStatusCode.OK)]
    [InlineData("fiscal@teste.local", "2032-03", HttpStatusCode.OK)]
    [InlineData("gestor@teste.local", "2032-04", HttpStatusCode.OK)]
    [InlineData("leitura@teste.local", "2032-05", HttpStatusCode.OK)]
    public async Task Medicao_totais_e_403_so_para_a_sollo_antes_de_fechada(string email, string mes, HttpStatusCode esperado)
    {
        var competenciaId = await CriarCompetenciaComImrAsync(mes);

        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
        var resposta = await cliente.GetAsync($"/api/v1/competencias/{competenciaId}/medicao/totais");

        resposta.StatusCode.ShouldBe(esperado);
        if (esperado == HttpStatusCode.Forbidden)
        {
            resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        }
    }

    [FactSkipSemBanco]
    public async Task A_partir_de_fechada_a_sollo_ve_o_imr_e_os_totais()
    {
        var competenciaId = await CriarCompetenciaComImrAsync("2033-01");
        await fixture.NoBancoAsync(db => db.Competencias
            .Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusCompetencia.Fechada)));

        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var detalhe = await sollo.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
        detalhe!.Status.ShouldBe(StatusCompetencia.Fechada);
        detalhe.Imr.ShouldNotBeNull();
        detalhe.Imr.Pontos.ShouldBe(12);

        (await sollo.GetAsync($"/api/v1/competencias/{competenciaId}/medicao/totais")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Sollo_nao_ve_totais_na_lista_de_competencias_antes_de_fechada()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        await CriarCompetenciaComImrAsync("2034-01");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var json = await sollo.GetStringAsync($"/api/v1/contratos/{contratoId}/competencias");

        json.ShouldNotContain("\"valorCheio\"");
        json.ShouldNotContain("\"glosa\"");
    }

    /// <summary>
    /// valoresRestritos é true exatamente quando a Sollo olha uma competência anterior a Fechada.
    /// Confere no detalhe e na lista, e para todos os perfis.
    /// </summary>
    [TheorySkipSemBanco]
    [InlineData("2035-01", StatusCompetencia.Rascunho, true)]
    [InlineData("2035-02", StatusCompetencia.Enviada, true)]
    [InlineData("2035-03", StatusCompetencia.EmConferencia, true)]
    [InlineData("2035-04", StatusCompetencia.EmSaneamento, true)]
    [InlineData("2035-05", StatusCompetencia.Respondida, true)]
    [InlineData("2035-06", StatusCompetencia.Fechada, false)]
    [InlineData("2035-07", StatusCompetencia.NfAutorizada, false)]
    [InlineData("2035-08", StatusCompetencia.NfRecebida, false)]
    [InlineData("2035-09", StatusCompetencia.EncaminhadaSei, false)]
    public async Task ValoresRestritos_e_true_so_para_a_sollo_antes_de_fechada(string mes, StatusCompetencia status, bool restritoParaSollo)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var competenciaId = await CriarCompetenciaComImrAsync(mes);
        await fixture.NoBancoAsync(db => db.Competencias
            .Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status)));

        foreach (var email in new[] { "sollo@teste.local", "operador@teste.local", "fiscal@teste.local", "gestor@teste.local", "leitura@teste.local" })
        {
            var esperado = email == "sollo@teste.local" && restritoParaSollo;
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

            var detalhe = await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
            detalhe!.ValoresRestritos.ShouldBe(esperado, $"detalhe, {email}, {status}");

            var lista = await cliente.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json);
            lista!.Single(c => c.Id == competenciaId).ValoresRestritos.ShouldBe(esperado, $"lista, {email}, {status}");

            // Coerência com o resto da restrição: restrito ⇒ imr e totais nulos.
            if (esperado)
            {
                detalhe.Imr.ShouldBeNull();
                detalhe.Totais.ShouldBeNull();
            }
        }
    }

    [FactSkipSemBanco]
    public async Task ValoresRestritos_aparece_no_json_em_camelCase()
    {
        var competenciaId = await CriarCompetenciaComImrAsync("2036-01");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var json = await sollo.GetStringAsync($"/api/v1/competencias/{competenciaId}");

        json.ShouldContain("\"valoresRestritos\":true");
    }

    /// <summary>Cria a competência pela API (como Sollo) e grava 2 ocorrências de cobertura no IMR, direto no banco.</summary>
    private async Task<Guid> CriarCompetenciaComImrAsync(string mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var resposta = await sollo.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        if (resposta.StatusCode == HttpStatusCode.Conflict)
        {
            // Já criada por outro teste da mesma execução: reaproveita.
            var lista = await sollo.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json);
            return lista!.Single(c => c.Mes == mes).Id;
        }

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var criada = await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json);

        await fixture.NoBancoAsync(async db =>
        {
            db.ItensImr.Add(new ItemImr
            {
                CompetenciaId = criada!.Id,
                Indicador = IndicadorImr.Cobertura,
                PontosPorOcorrencia = 6,
                Ocorrencias = 2,
                Origem = OrigemItemImr.Automatico,
            });
            await db.SaveChangesAsync();
            return 0;
        });

        return criada!.Id;
    }
}
