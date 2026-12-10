using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Tests.Importacao.Processador;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// 3c-B (docs/02 3.5-A, 09/12): <c>PUT .../planilha/vinculos/{vinculoId}/observacao</c> e
/// <c>VinculoLinhaPlanilhaDto.observacaoOficio</c>. Dados fictícios: meses 2074-xx; no processamento, CPFs 974.* (n = 74).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ObservacaoOficioApiTests(ApiFixture fixture)
{
    private const string TextoFicticio = "Colaborador desligado; não há cartão de ponto. Solicitamos o termo de rescisão.";

    private static string Rota(Guid competenciaId, Guid vinculoId) =>
        $"/api/v1/competencias/{competenciaId}/planilha/vinculos/{vinculoId}/observacao";

    [FactSkipSemBanco]
    public async Task Criar_editar_e_remover_com_secao_2_contagem_e_reprocessamento()
    {
        var mes = MesCompetencia.De(2074, 1);
        var competenciaId = await CriarCompetenciaComArquivosAsync(mes);
        var planilha = DadosProcessamento.Planilha(
            DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa),
            DadosProcessamento.Linha(3, $"ZETA F. SEM CARTAO {mes}"));
        await using var api = new ApiComLeitorFixo(fixture, new LeitorFixo(DadosProcessamento.Ponto(mes, 74), planilha));
        using var fiscal = await api.ClienteAsync("fiscal@teste.local");

        (await fiscal.PostAsync($"/api/v1/competencias/{competenciaId}/processar", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await NomesPendentesAsync(fiscal, competenciaId)).ShouldBe(1); // a linha 3 (sem cartão)
        var linha3 = await VinculoAsync(fiscal, competenciaId, 3);
        linha3.ObservacaoOficio.ShouldBeNull();

        // Criar.
        var criada = await fiscal.PutAsJsonAsync(Rota(competenciaId, linha3.Id), new { texto = "  " + TextoFicticio + "  " });
        criada.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await criada.Content.ReadFromJsonAsync<VinculoLinhaPlanilhaDto>(ApiFixture.Json))!;
        var observacao = dto.ObservacaoOficio.ShouldNotBeNull();
        observacao.Texto.ShouldBe(TextoFicticio); // sem os espaços das pontas
        (await NomesPendentesAsync(fiscal, competenciaId)).ShouldBe(0); // a linha anotada sai dos nomes pendentes
        (await VinculoAsync(fiscal, competenciaId, 3)).ObservacaoOficio.ShouldBe(observacao);

        // Na prévia do ofício: pendência manual, Esclarecimento, seção 2, "Linha 3 da planilha".
        var pendencia = (await fiscal.GetFromJsonAsync<List<PendenciaDto>>(
            $"/api/v1/competencias/{competenciaId}/pendencias?regra=Manual", ApiFixture.Json))!.ShouldHaveSingleItem();
        pendencia.Id.ShouldBe(observacao.PendenciaId);
        (pendencia.Severidade, pendencia.Status, pendencia.Natureza, pendencia.SecaoOficio)
            .ShouldBe((Severidade.Pendencia, StatusPendencia.Aberta, NaturezaPendencia.Esclarecimento, 2));
        pendencia.Titulo.ShouldBe("Linha 3 da planilha");
        pendencia.Texto.ShouldBe(TextoFicticio);
        pendencia.Colaborador.ShouldBeNull(); // a linha não tem colaborador confirmado

        // Editar: a mesma pendência, com o texto novo.
        var editada = await fiscal.PutAsJsonAsync(Rota(competenciaId, linha3.Id), new { texto = "Texto fictício revisado." });
        editada.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await editada.Content.ReadFromJsonAsync<VinculoLinhaPlanilhaDto>(ApiFixture.Json))!.ObservacaoOficio
            .ShouldBe(new ObservacaoOficioDto(observacao.PendenciaId, "Texto fictício revisado."));

        // Reprocessar: o vínculo é recriado (outro id), a observação continua na linha 3 e fora dos nomes pendentes.
        (await fiscal.PostAsync($"/api/v1/competencias/{competenciaId}/processar", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var linha3Depois = await VinculoAsync(fiscal, competenciaId, 3);
        linha3Depois.ObservacaoOficio.ShouldBe(new ObservacaoOficioDto(observacao.PendenciaId, "Texto fictício revisado."));
        (await NomesPendentesAsync(fiscal, competenciaId)).ShouldBe(0);

        // Remover (ainda Aberta): a pendência sai e a linha volta a contar.
        var removida = await fiscal.PutAsJsonAsync(Rota(competenciaId, linha3Depois.Id), new { texto = (string?)null });
        removida.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await removida.Content.ReadFromJsonAsync<VinculoLinhaPlanilhaDto>(ApiFixture.Json))!.ObservacaoOficio.ShouldBeNull();
        (await fixture.NoBancoAsync(db => db.Pendencias.AnyAsync(p => p.Id == observacao.PendenciaId))).ShouldBeFalse();
        (await NomesPendentesAsync(fiscal, competenciaId)).ShouldBe(1);

        // Auditado: uma escrita por PUT, com a ação, e nunca o texto.
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "LancamentoPlanilha" && l.Acao.Contains("observacao")
                        && (l.EntidadeId == linha3.Id.ToString() || l.EntidadeId == linha3Depois.Id.ToString()))
            .OrderBy(l => l.Em)
            .ToListAsync());
        logs.Count.ShouldBe(3);
        var detalhes = logs.Select(l => l.Detalhes.ShouldNotBeNull()).ToArray();
        detalhes[0].ShouldContain("criada");
        detalhes[1].ShouldContain("atualizada");
        detalhes[2].ShouldContain("removida");
        detalhes.ShouldAllBe(d => !d.Contains("desligado") && !d.Contains("revisado"));
    }

    [FactSkipSemBanco]
    public async Task Remover_ou_editar_depois_de_respondida_responde_409()
    {
        var (competenciaId, vinculoId) = await PrepararLinhaAsync(MesCompetencia.De(2074, 2));
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var criada = await fiscal.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto = TextoFicticio });
        criada.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pendenciaId = (await criada.Content.ReadFromJsonAsync<VinculoLinhaPlanilhaDto>(ApiFixture.Json))!.ObservacaoOficio!.PendenciaId;
        await fixture.NoBancoAsync(db => db.Pendencias.Where(p => p.Id == pendenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, StatusPendencia.Respondida)));

        var remover = await fiscal.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto = (string?)null });
        remover.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await remover.Content.ReadAsStringAsync()).ShouldContain("linha 12");
        (await fiscal.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto = "Outro texto fictício." }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var pendencia = await fixture.NoBancoAsync(db => db.Pendencias.AsNoTracking().SingleAsync(p => p.Id == pendenciaId));
        (pendencia.Status, pendencia.Texto).ShouldBe((StatusPendencia.Respondida, TextoFicticio));
    }

    [FactSkipSemBanco]
    public async Task Texto_vazio_ou_longo_400_status_409_404_e_permissoes()
    {
        var (competenciaId, vinculoId) = await PrepararLinhaAsync(MesCompetencia.De(2074, 3));
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        foreach (var texto in new[] { "", "   ", new string('x', 2001) })
        {
            var resposta = await fiscal.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto });
            resposta.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"texto com {texto.Length} caracteres");
            (await resposta.Content.ReadAsStringAsync()).ShouldContain("\"texto\"");
        }

        (await fiscal.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto = new string('x', 2000) })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fiscal.PutAsJsonAsync(Rota(competenciaId, Guid.NewGuid()), new { texto = TextoFicticio })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await leitura.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto = TextoFicticio })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await sollo.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto = TextoFicticio })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await fixture.NoBancoAsync(db => db.Competencias.Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusCompetencia.EmConferencia)));
        (await fiscal.PutAsJsonAsync(Rota(competenciaId, vinculoId), new { texto = (string?)null })).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await fixture.NoBancoAsync(db => db.Pendencias.CountAsync(p => p.CompetenciaId == competenciaId && p.Regra == RegraId.Manual))).ShouldBe(1);
    }

    // ---------- Apoio ----------

    private static async Task<int> NomesPendentesAsync(HttpClient cliente, Guid competenciaId) =>
        (await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json))!
        .UltimoProcessamento!.Contagens.LinhasPlanilhaPendentes;

    private static async Task<VinculoLinhaPlanilhaDto> VinculoAsync(HttpClient cliente, Guid competenciaId, int linha) =>
        (await cliente.GetFromJsonAsync<List<VinculoLinhaPlanilhaDto>>(
            $"/api/v1/competencias/{competenciaId}/planilha/vinculos", ApiFixture.Json))!.Single(v => v.LinhaPlanilha == linha);

    /// <summary>Competência (pela API) e uma linha 12 sem sugestão gravada direto no banco, sem processamento.</summary>
    private async Task<(Guid CompetenciaId, Guid VinculoId)> PrepararLinhaAsync(MesCompetencia mes)
    {
        var competenciaId = await CriarCompetenciaComArquivosAsync(mes);
        return (competenciaId, await fixture.NoBancoAsync(async db =>
        {
            var planilhaId = await db.ArquivosImportados.Where(a => a.CompetenciaId == competenciaId && a.Tipo == TipoArquivo.PlanilhaMedicao)
                .Select(a => a.Id).SingleAsync();
            var linha = new LancamentoPlanilha
            {
                CompetenciaId = competenciaId, ArquivoId = planilhaId, LinhaPlanilha = 12,
                NomeNaPlanilha = $"ZETA F. SEM CARTAO {mes}", NomeNormalizado = $"ZETA F SEM CARTAO {mes}", CargoNaPlanilha = "RECEPCIONISTA",
            };
            linha.Sugerir([]);
            db.LancamentosPlanilha.Add(linha);
            await db.SaveChangesAsync();
            return linha.Id;
        }));
    }

    /// <summary>Competência criada pela API (como Fiscal) e os dois arquivos vigentes, registrados direto no banco.</summary>
    private async Task<Guid> CriarCompetenciaComArquivosAsync(MesCompetencia mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = mes.ToString() });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            ArquivoImportado Arquivo(TipoArquivo tipo, string extensao, char preenchimento) => new()
            {
                CompetenciaId = competenciaId, Tipo = tipo, NomeOriginal = $"ficticio{extensao}",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio{extensao}", TamanhoBytes = 1,
                Sha256 = $"{mes.Ano}{mes.Mes:00}".PadRight(64, preenchimento), EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            db.ArquivosImportados.AddRange(Arquivo(TipoArquivo.PlanilhaMedicao, ".xlsx", 'c'), Arquivo(TipoArquivo.PontoPdf, ".pdf", 'd'));
            await db.SaveChangesAsync();
            return 0;
        });
        return competenciaId;
    }

    /// <summary>Cópia da API com a leitura de arquivos trocada (como em <see cref="ProcessamentoApiTests"/>).</summary>
    private sealed class ApiComLeitorFixo(ApiFixture fixture, LeitorFixo leitor) : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _fabrica = fixture.Fabrica.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddScoped<ILeitorArquivosProcessamento>(_ => leitor)));

        public async Task<HttpClient> ClienteAsync(string email)
        {
            using var principal = await fixture.CriarClienteAutenticadoAsync(email);
            var cliente = _fabrica.CreateClient();
            cliente.DefaultRequestHeaders.Authorization = principal.DefaultRequestHeaders.Authorization;
            return cliente;
        }

        public ValueTask DisposeAsync() => _fabrica.DisposeAsync();
    }
}
