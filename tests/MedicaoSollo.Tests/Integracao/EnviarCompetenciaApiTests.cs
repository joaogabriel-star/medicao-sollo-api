using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Passo 6: <c>POST /competencias/{id}/enviar</c> e <c>/iniciar-conferencia</c> (docs/02 seção 3.4).
/// O processamento é gravado direto no banco (o serviço já tem os seus próprios testes). Meses 2092-xx, só desta classe.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class EnviarCompetenciaApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Fiscal_envia_e_inicia_a_conferencia_com_historico_e_acoes()
    {
        var c = await PrepararAsync("2092-01", processamento: true);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var enviada = await Postar(fiscal, c.Id, "enviar");
        enviada.Status.ShouldBe(StatusCompetencia.Enviada);
        enviada.AcoesPermitidas.ToArray().ShouldBe(new[] { AcaoCompetencia.IniciarConferencia });
        enviada.Historico.Count.ShouldBe(2);

        var conferencia = await Postar(fiscal, c.Id, "iniciar-conferencia");
        conferencia.Status.ShouldBe(StatusCompetencia.EmConferencia);
        conferencia.Historico.Select(h => h.Para).ToArray()
            .ShouldBe(new[] { StatusCompetencia.Rascunho, StatusCompetencia.Enviada, StatusCompetencia.EmConferencia });
    }

    [FactSkipSemBanco]
    public async Task Enviar_sem_processamento_responde_422()
    {
        var c = await PrepararAsync("2092-02", processamento: false);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsync($"/api/v1/competencias/{c.Id}/enviar", null);

        resposta.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await resposta.Content.ReadFromJsonAsync<ProblemDetails>(ApiFixture.Json))!.Detail
            .ShouldBe("Processe a planilha e o PDF de ponto antes de enviar.");
        (await StatusAsync(c.Id)).ShouldBe(StatusCompetencia.Rascunho);
    }

    [FactSkipSemBanco]
    public async Task Enviar_com_erro_de_layout_no_ultimo_processamento_responde_422()
    {
        var c = await PrepararAsync("2092-03", processamento: true, sucesso: false);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsync($"/api/v1/competencias/{c.Id}/enviar", null);

        resposta.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await resposta.Content.ReadFromJsonAsync<ProblemDetails>(ApiFixture.Json))!.Detail!.ShouldContain("erro de layout");
    }

    [FactSkipSemBanco]
    public async Task Enviar_depois_de_trocar_o_arquivo_responde_422_ate_processar_de_novo()
    {
        var c = await PrepararAsync("2092-04", processamento: true);
        // Uma planilha nova passa a ser a vigente, sem novo processamento.
        await fixture.NoBancoAsync(async db =>
        {
            await db.ArquivosImportados.Where(a => a.Id == c.Planilha).ExecuteUpdateAsync(s => s.SetProperty(a => a.Vigente, false));
            db.ArquivosImportados.Add(Arquivo(c, TipoArquivo.PlanilhaMedicao, ".xlsx", "2092040" + new string('c', 57), versao: 2));
            await db.SaveChangesAsync();
            return 0;
        });
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsync($"/api/v1/competencias/{c.Id}/enviar", null);

        resposta.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await resposta.Content.ReadFromJsonAsync<ProblemDetails>(ApiFixture.Json))!.Detail
            .ShouldBe("Os arquivos mudaram depois do último processamento. Processe de novo.");
    }

    [FactSkipSemBanco]
    public async Task Status_errado_responde_409()
    {
        var c = await PrepararAsync("2092-05", processamento: true);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await fiscal.PostAsync($"/api/v1/competencias/{c.Id}/iniciar-conferencia", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await Postar(fiscal, c.Id, "enviar");
        (await fiscal.PostAsync($"/api/v1/competencias/{c.Id}/enviar", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [FactSkipSemBanco]
    public async Task Perfis_sem_permissao_recebem_403_e_competencia_inexistente_404()
    {
        var c = await PrepararAsync("2092-06", processamento: true);
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // Sollo com solloOperaEnvio desligado (padrão): nem envia, nem inicia a conferência.
        (await sollo.PostAsync($"/api/v1/competencias/{c.Id}/enviar", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await leitura.PostAsync($"/api/v1/competencias/{c.Id}/enviar", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await sollo.PostAsync($"/api/v1/competencias/{c.Id}/iniciar-conferencia", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await leitura.PostAsync($"/api/v1/competencias/{c.Id}/iniciar-conferencia", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PostAsync($"/api/v1/competencias/{Guid.NewGuid()}/enviar", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await fiscal.PostAsync($"/api/v1/competencias/{Guid.NewGuid()}/iniciar-conferencia", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await StatusAsync(c.Id)).ShouldBe(StatusCompetencia.Rascunho);
    }

    /// <summary>Ligado, a Sollo envia; iniciar a conferência continua só da fiscalização.</summary>
    [FactSkipSemBanco]
    public async Task Sollo_envia_so_com_solloOperaEnvio_ligado_mas_nunca_inicia_a_conferencia()
    {
        var c = await PrepararAsync("2092-07", processamento: true);

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
            (await Postar(sollo, c.Id, "enviar")).Status.ShouldBe(StatusCompetencia.Enviada);
            (await sollo.PostAsync($"/api/v1/competencias/{c.Id}/iniciar-conferencia", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    // ---------- Apoio ----------

    private sealed record Base(Guid Id, Guid ContratoId, Guid UsuarioId, Guid Planilha, Guid Pdf, string Mes);

    private static async Task<CompetenciaDetalheDto> Postar(HttpClient cliente, Guid id, string acao)
    {
        var resposta = await cliente.PostAsync($"/api/v1/competencias/{id}/{acao}", null);
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!;
    }

    private Task<StatusCompetencia> StatusAsync(Guid id) =>
        fixture.NoBancoAsync(db => db.Competencias.AsNoTracking().Where(c => c.Id == id).Select(c => c.Status).SingleAsync());

    private static ArquivoImportado Arquivo(Base c, TipoArquivo tipo, string extensao, string sha, int versao = 1) => new()
    {
        CompetenciaId = c.Id, Tipo = tipo, NomeOriginal = $"ficticio{extensao}", Versao = versao,
        CaminhoStorage = $"{c.ContratoId}/{c.Id}/{sha[..8]}{extensao}", TamanhoBytes = 1, Sha256 = sha,
        EnviadoPorId = c.UsuarioId, EnviadoEm = DateTimeOffset.UtcNow,
    };

    private async Task<Base> PrepararAsync(string mes, bool processamento, bool sucesso = true)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        return await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var parcial = new Base(id, contratoId, usuarioId, Guid.Empty, Guid.Empty, mes);
            var prefixo = mes.Replace("-", string.Empty);
            var planilha = Arquivo(parcial, TipoArquivo.PlanilhaMedicao, ".xlsx", prefixo.PadRight(64, 'a'));
            var pdf = Arquivo(parcial, TipoArquivo.PontoPdf, ".pdf", prefixo.PadRight(64, 'b'));
            db.ArquivosImportados.AddRange(planilha, pdf);
            await db.SaveChangesAsync();

            if (processamento)
            {
                db.Processamentos.Add(new Processamento
                {
                    CompetenciaId = id, ArquivoPlanilhaId = planilha.Id, ArquivoPontoId = pdf.Id,
                    ExecutadoPorId = usuarioId, ExecutadoEm = DateTimeOffset.UtcNow, Sucesso = sucesso,
                });
                await db.SaveChangesAsync();
            }

            return parcial with { Planilha = planilha.Id, Pdf = pdf.Id };
        });
    }
}
