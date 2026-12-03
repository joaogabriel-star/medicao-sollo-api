using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Parâmetro solloOperaEnvio (docs/02 v0.7, revisão de 03/12). Desligado (padrão até a Fase 3): a Sollo não cria
/// competência, não envia nem exclui arquivos, não processa em nenhum status, não envia e não recebe "criar-competencia".
/// Ligado (Fase 3): pode tudo isso. O F G não mudam. Os testes que ligam o parâmetro o desligam no fim
/// (<see cref="ApiFixture.LigarSolloOperaEnvioAsync"/>), porque o banco é compartilhado pela coleção.
/// Meses 2041-xx, só desta classe.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class SolloOperaEnvioTests(ApiFixture fixture)
{
    // ---------- Parâmetro desligado (padrão) ----------

    [FactSkipSemBanco]
    public async Task Desligado_a_sollo_nao_cria_competencia()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var resposta = await sollo.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2041-01" });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        (await fixture.NoBancoAsync(db => db.Competencias.AnyAsync(c => c.Mes == "2041-01"))).ShouldBeFalse();
    }

    [FactSkipSemBanco]
    public async Task Desligado_a_sollo_nao_envia_nem_exclui_arquivos_mas_lista_e_baixa()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2041-02");
        var arquivoId = await EnviarPdfAsync(fiscal, competenciaId, HttpStatusCode.Created);

        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        await EnviarPdfAsync(sollo, competenciaId, HttpStatusCode.Forbidden);
        (await sollo.DeleteAsync($"/api/v1/arquivos/{arquivoId}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        (await sollo.GetAsync($"/api/v1/competencias/{competenciaId}/arquivos")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await sollo.GetAsync($"/api/v1/arquivos/{arquivoId}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Desligado_so_a_fiscalizacao_recebe_criar_competencia_no_contrato()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();

        (await AcoesDoContratoAsync("sollo@teste.local", contratoId)).ShouldBeEmpty();
        (await AcoesDoContratoAsync("leitura@teste.local", contratoId)).ShouldBeEmpty();
        foreach (var email in new[] { "operador@teste.local", "fiscal@teste.local", "gestor@teste.local" })
        {
            (await AcoesDoContratoAsync(email, contratoId)).ToArray().ShouldBe(new[] { AcaoContrato.CriarCompetencia }, email);
        }

        // No JSON, o código kebab-case do contrato, também na lista.
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        (await gestor.GetStringAsync($"/api/v1/contratos/{contratoId}")).ShouldContain("\"acoesPermitidas\":[\"criar-competencia\"]");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        (await sollo.GetStringAsync("/api/v1/contratos")).ShouldContain("\"acoesPermitidas\":[]");
    }

    /// <summary>Matriz corrigida em 03/12: sem o parâmetro, a Sollo não processa em NENHUM status; responder continua.</summary>
    [FactSkipSemBanco]
    public async Task Desligado_a_sollo_responde_mas_nao_processa_no_saneamento()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2041-03");
        await DefinirStatusAsync(competenciaId, StatusCompetencia.EmSaneamento);

        (await AcoesNaListaEDetalheAsync("sollo@teste.local", competenciaId)).ShouldBe(new[] { AcaoCompetencia.Responder });
        (await AcoesNaListaEDetalheAsync("fiscal@teste.local", competenciaId)).ShouldBe(new[] { AcaoCompetencia.Processar });

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            (await AcoesNaListaEDetalheAsync("sollo@teste.local", competenciaId))
                .ShouldBe(new[] { AcaoCompetencia.Processar, AcaoCompetencia.Responder });
        }
    }

    /// <summary>v0.7 (revisão de 03/12): acoesPermitidas vem no Resumo (lista da T02), igual ao do Detalhe.</summary>
    [FactSkipSemBanco]
    public async Task Lista_traz_acoes_permitidas_conforme_o_parametro()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2041-07");

        (await AcoesNaListaEDetalheAsync("sollo@teste.local", competenciaId)).ShouldBeEmpty();
        (await AcoesNaListaEDetalheAsync("leitura@teste.local", competenciaId)).ShouldBeEmpty();
        (await AcoesNaListaEDetalheAsync("gestor@teste.local", competenciaId)).ShouldBe(new[] { AcaoCompetencia.Processar, AcaoCompetencia.Enviar });

        var contratoId = await fixture.ContratoSeedIdAsync();
        (await fiscal.GetStringAsync($"/api/v1/contratos/{contratoId}/competencias")).ShouldContain("\"acoesPermitidas\":[\"processar\",\"enviar\"]");

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            (await AcoesNaListaEDetalheAsync("sollo@teste.local", competenciaId)).ShouldBe(new[] { AcaoCompetencia.Processar, AcaoCompetencia.Enviar });
        }
    }

    // ---------- Parâmetro ligado (Fase 3) ----------

    [FactSkipSemBanco]
    public async Task Ligado_a_sollo_cria_competencia_com_processar_e_enviar()
    {
        await using var fase2 = await fixture.LigarSolloOperaEnvioAsync();
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var resposta = await sollo.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2041-04" });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var criada = await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json);
        criada!.AcoesPermitidas.ToArray().ShouldBe(new[] { AcaoCompetencia.Processar, AcaoCompetencia.Enviar });
        (await AcoesDoContratoAsync("sollo@teste.local", contratoId)).ToArray().ShouldBe(new[] { AcaoContrato.CriarCompetencia });
        (await AcoesDoContratoAsync("leitura@teste.local", contratoId)).ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Ligado_a_sollo_envia_e_exclui_arquivos()
    {
        await using var fase2 = await fixture.LigarSolloOperaEnvioAsync();
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        var competenciaId = await CriarCompetenciaAsync(sollo, "2041-05");

        var arquivoId = await EnviarPdfAsync(sollo, competenciaId, HttpStatusCode.Created);
        (await sollo.DeleteAsync($"/api/v1/arquivos/{arquivoId}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [FactSkipSemBanco]
    public async Task Ligado_a_leitura_continua_sem_poder_criar()
    {
        await using var fase2 = await fixture.LigarSolloOperaEnvioAsync();
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        (await leitura.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2041-06" }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- O parâmetro em si ----------

    [FactSkipSemBanco]
    public async Task Padrao_e_desligado_e_o_gestor_liga_pela_api()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var url = $"/api/v1/contratos/{contratoId}/parametros";
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        (await gestor.GetStringAsync(url)).ShouldContain("\"solloOperaEnvio\":false");

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            (await gestor.GetStringAsync(url)).ShouldContain("\"solloOperaEnvio\":true");
        }

        (await gestor.GetStringAsync(url)).ShouldContain("\"solloOperaEnvio\":false");
    }

    [FactSkipSemBanco]
    public async Task Parametros_gravados_sem_o_campo_sao_lidos_como_desligado()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        await using var fase2 = await fixture.LigarSolloOperaEnvioAsync();

        // Simula um contrato gravado antes de o campo existir: tira a chave do jsonb.
        await fixture.NoBancoAsync(db => db.Database.ExecuteSqlRawAsync(
            "UPDATE contrato SET parametros = parametros - 'solloOperaEnvio'"));

        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var parametros = await fiscal.GetFromJsonAsync<ParametrosDto>($"/api/v1/contratos/{contratoId}/parametros", ApiFixture.Json);
        parametros!.SolloOperaEnvio.ShouldBeFalse();
        (await AcoesDoContratoAsync("sollo@teste.local", contratoId)).ShouldBeEmpty();
    }

    // ---------- Apoio ----------

    /// <summary>acoesPermitidas da competência vista pelo usuário: confere que lista (Resumo) e Detalhe trazem o mesmo.</summary>
    private async Task<AcaoCompetencia[]> AcoesNaListaEDetalheAsync(string email, Guid competenciaId)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

        var detalhe = await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
        var lista = await cliente.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json);

        var daLista = lista!.Single(c => c.Id == competenciaId).AcoesPermitidas.ToArray();
        daLista.ShouldBe(detalhe!.AcoesPermitidas.ToArray(), $"lista e detalhe iguais, {email}");
        return daLista;
    }

    private Task DefinirStatusAsync(Guid competenciaId, StatusCompetencia status) =>
        fixture.NoBancoAsync(db => db.Competencias
            .Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status)));

    private async Task<IReadOnlyList<AcaoContrato>> AcoesDoContratoAsync(string email, Guid contratoId)
    {
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
        var contrato = await cliente.GetFromJsonAsync<ContratoDto>($"/api/v1/contratos/{contratoId}", ApiFixture.Json);
        var lista = await cliente.GetFromJsonAsync<List<ContratoDto>>("/api/v1/contratos", ApiFixture.Json);
        lista!.Single(c => c.Id == contratoId).AcoesPermitidas.ToArray().ShouldBe(contrato!.AcoesPermitidas.ToArray(), "lista e detalhe iguais");
        return contrato.AcoesPermitidas;
    }

    private async Task<Guid> CriarCompetenciaAsync(HttpClient cliente, string mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var resposta = await cliente.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
    }

    /// <summary>Envia um PDF mínimo e fictício como ponto. Devolve o id quando criado.</summary>
    private static async Task<Guid?> EnviarPdfAsync(HttpClient cliente, Guid competenciaId, HttpStatusCode esperado)
    {
        var conteudo = new ByteArrayContent(Encoding.ASCII.GetBytes($"%PDF-1.4\n% teste {Guid.NewGuid()}\n%%EOF\n"));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        using var form = new MultipartFormDataContent { { conteudo, "arquivo", "ponto.pdf" } };

        using var resposta = await cliente.PostAsync($"/api/v1/competencias/{competenciaId}/arquivos/ponto", form);
        resposta.StatusCode.ShouldBe(esperado);
        return resposta.IsSuccessStatusCode ? (await resposta.Content.ReadFromJsonAsync<ArquivoDto>(ApiFixture.Json))!.Id : null;
    }
}
