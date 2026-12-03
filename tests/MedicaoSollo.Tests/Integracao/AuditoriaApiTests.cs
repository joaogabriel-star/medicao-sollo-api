using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>LogAcesso (cláusula 11.10).</summary>
[Collection(ColecaoApi.Nome)]
public sealed class AuditoriaApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Get_de_colaboradores_gera_log_de_acesso()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");
        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);

        (await operador.GetAsync($"/api/v1/contratos/{contratoId}/colaboradores")).EnsureSuccessStatusCode();

        var log = await fixture.NoBancoAsync(db => db.LogsAcesso
            .Where(l => l.Entidade == "Colaborador" && l.Perfil == Perfil.Operador && l.Em >= antes)
            .OrderByDescending(l => l.Em)
            .FirstOrDefaultAsync());
        log.ShouldNotBeNull();
        log.Acao.ShouldStartWith("GET /api/v1/contratos/");
        log.UsuarioNome.ShouldBe("Operador COSEG (teste)");
        log.Ip.ShouldNotBeNullOrWhiteSpace();
        log.StatusHttp.ShouldBe(200);
    }

    [FactSkipSemBanco]
    public async Task Get_sem_dado_de_colaborador_nao_gera_log()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);

        (await leitura.GetAsync($"/api/v1/contratos/{contratoId}/cargos")).EnsureSuccessStatusCode();

        var quantidade = await fixture.NoBancoAsync(db => db.LogsAcesso
            .CountAsync(l => l.Perfil == Perfil.Leitura && l.Em >= antes && l.Acao.StartsWith("GET")));
        quantidade.ShouldBe(0);
    }

    [FactSkipSemBanco]
    public async Task Escrita_gera_log_com_entidade_e_id()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2026-11" });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var criada = await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json);

        var id = criada!.Id.ToString();
        var log = await fixture.NoBancoAsync(db => db.LogsAcesso.SingleOrDefaultAsync(l => l.EntidadeId == id));
        log.ShouldNotBeNull();
        log.Entidade.ShouldBe("Competencia");
        log.Perfil.ShouldBe(Perfil.Fiscal);
        log.Acao.ShouldStartWith("POST ");
        log.StatusHttp.ShouldBe(201);
    }

    [FactSkipSemBanco]
    public async Task Alterar_parametros_guarda_valor_antigo_e_novo()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var url = $"/api/v1/contratos/{contratoId}/parametros";
        var originais = await gestor.GetFromJsonAsync<ParametrosDto>(url, ApiFixture.Json);
        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);

        (await gestor.PutAsJsonAsync(url, originais, ApiFixture.Json)).EnsureSuccessStatusCode();

        var log = await fixture.NoBancoAsync(db => db.LogsAcesso
            .Where(l => l.Entidade == "Contrato" && l.Em >= antes)
            .OrderByDescending(l => l.Em)
            .FirstOrDefaultAsync());
        log.ShouldNotBeNull();
        log.EntidadeId.ShouldBe(contratoId.ToString());
        log.Detalhes.ShouldNotBeNull();
        log.Detalhes.ShouldContain("anterior");
        log.Detalhes.ShouldContain("novo");
    }

    [FactSkipSemBanco]
    public async Task Filtros_de_data_usam_o_fuso_de_brasilia_e_ate_e_inclusivo()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var hojeEmBrasilia = DateOnly.FromDateTime(DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-3)).DateTime);

        // O login do próprio gestor acabou de gerar um log "de hoje": 'ate' hoje inclui o dia inteiro.
        var hoje = await gestor.GetFromJsonAsync<PaginaDto<LogAcessoDto>>(
            $"/api/v1/auditoria?de={hojeEmBrasilia:yyyy-MM-dd}&ate={hojeEmBrasilia:yyyy-MM-dd}", ApiFixture.Json);
        hoje!.Total.ShouldBeGreaterThan(0);

        var passado = await gestor.GetFromJsonAsync<PaginaDto<LogAcessoDto>>("/api/v1/auditoria?ate=2000-01-01", ApiFixture.Json);
        passado!.Total.ShouldBe(0);

        var futuro = await gestor.GetFromJsonAsync<PaginaDto<LogAcessoDto>>("/api/v1/auditoria?de=2099-01-01", ApiFixture.Json);
        futuro!.Total.ShouldBe(0);
    }

    [FactSkipSemBanco]
    public async Task Filtros_de_data_invalidos_devolvem_400()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        (await gestor.GetAsync("/api/v1/auditoria?de=ontem")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await gestor.GetAsync("/api/v1/auditoria?de=2026-10-02&ate=2026-10-01")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [FactSkipSemBanco]
    public async Task So_o_gestor_ve_a_auditoria()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var pagina = await gestor.GetFromJsonAsync<PaginaDto<LogAcessoDto>>("/api/v1/auditoria?pageSize=5", ApiFixture.Json);
        pagina!.Items.ShouldNotBeEmpty(); // ao menos os logins
        pagina.PageSize.ShouldBe(5);

        (await fiscal.GetAsync("/api/v1/auditoria")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
