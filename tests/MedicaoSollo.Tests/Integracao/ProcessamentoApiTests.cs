using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Tests.Importacao.Processador;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Passo 6, tema 4: <c>POST /competencias/{id}/processar</c> (docs/02 seção 3.6). A leitura dos arquivos é trocada por
/// dados FICTÍCIOS em memória (<see cref="LeitorFixo"/>), numa cópia da API só para o teste; o resto (controller, serviço,
/// banco) é o real. Meses 2091-xx e CPFs 91n.* (n de 10 a 19), só desta classe.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ProcessamentoApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Fiscal_processa_e_o_resultado_aparece_no_detalhe_e_na_auditoria()
    {
        var mes = MesCompetencia.De(2091, 1);
        var (competenciaId, arquivos) = await PrepararAsync(mes);
        await using var api = ApiComLeitor(Leitor(mes, 10));
        using var fiscal = await api.ClienteAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsync(Rota(competenciaId), null);

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var r = (await resposta.Content.ReadFromJsonAsync<ResultadoProcessamentoDto>(ApiFixture.Json))!;
        r.Sucesso.ShouldBeTrue();
        r.ErrosLayout.ShouldBeEmpty();
        r.Contagens.CartoesLidos.ShouldBe(2);
        r.Contagens.LinhasPlanilhaConfirmadas.ShouldBe(1);
        // Etapa 3a, passo 5: primeira execução, tudo o que as regras acharam é novo e está gravado.
        (r.Pendencias.Mantidas, r.Pendencias.ResolvidasPorReprocessamento).ShouldBe((0, 0));
        r.Pendencias.PorRegra.Values.Sum().ShouldBe(r.Pendencias.Novas);
        var gravadas = await fixture.NoBancoAsync(db => db.Pendencias.AsNoTracking().Where(p => p.CompetenciaId == competenciaId).ToListAsync());
        gravadas.Count.ShouldBe(r.Pendencias.Novas);

        // Etapa 3c, passo 1 (v0.8): natureza padrão gravada e evidências sempre no PDF deste processamento.
        // Beta tem cartão e não tem linha na planilha: R14 "sem-linha", que aponta o cartão dele.
        gravadas.ShouldContain(p => p.Regra == RegraId.R14 && p.Evidencias.Count == 1);
        gravadas.Where(p => p.Regra != RegraId.R07)
            .ShouldAllBe(p => p.Natureza == MedicaoSollo.Infrastructure.Conferencia.Regras.CatalogoRegras.NaturezaPadrao(p.Regra));
        gravadas.SelectMany(p => p.Evidencias).ShouldAllBe(e => e.ArquivoId == arquivos.Pdf && e.Pagina > 0 && e.Descricao != "");
        gravadas.Where(p => p.Regra is RegraId.R09 or RegraId.R19 or RegraId.R15).ShouldAllBe(p => p.Evidencias.Count == 0);

        var nomeFiscal = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == "fiscal@teste.local").Select(u => u.Nome).SingleAsync());
        r.ExecutadoPor.ShouldBe(nomeFiscal);

        // O detalhe passa a trazer este processamento; o status não muda ("processar" não é transição).
        var detalhe = await fiscal.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
        detalhe!.UltimoProcessamento!.Id.ShouldBe(r.Id);
        detalhe.Status.ShouldBe(StatusCompetencia.Rascunho);
        detalhe.Historico.Count.ShouldBe(1);

        var log = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .SingleAsync(l => l.EntidadeId == competenciaId.ToString() && l.Finalidade == "Processamento"));
        log.Acao.ShouldBe("POST /api/v1/competencias/{id:guid}/processar");
        log.StatusHttp.ShouldBe(StatusCodes.Status200OK);
        log.Detalhes.ShouldNotBeNull();
        log.Detalhes.ShouldContain(r.Id.ToString());
    }

    [FactSkipSemBanco]
    public async Task Erro_de_layout_responde_200_com_sucesso_false()
    {
        var mes = MesCompetencia.De(2091, 3);
        var (competenciaId, _) = await PrepararAsync(mes);
        await using var api = ApiComLeitor(new LeitorFixo(DadosProcessamento.Ponto(mes, 11), DadosProcessamento.PlanilhaSemCabecalho()));
        using var fiscal = await api.ClienteAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsync(Rota(competenciaId), null);

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var r = (await resposta.Content.ReadFromJsonAsync<ResultadoProcessamentoDto>(ApiFixture.Json))!;
        r.Sucesso.ShouldBeFalse();
        r.ErrosLayout.Single().Codigo.ShouldBe(CodigosAvisoPlanilha.CabecalhoNaoEncontrado);
        r.ErrosLayout.Single().Arquivo.ShouldBe(ArquivoErroImportacao.Planilha);
    }

    [FactSkipSemBanco]
    public async Task Sem_planilha_ou_sem_pdf_vigente_responde_422_dizendo_o_que_falta()
    {
        var (competenciaId, ids) = await PrepararAsync(MesCompetencia.De(2091, 5));
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // Sem a planilha (excluída) e sem o PDF (substituído por nenhum vigente).
        await fixture.NoBancoAsync(db => db.ArquivosImportados.Where(a => a.Id == ids.Planilha)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Excluido, true).SetProperty(a => a.Vigente, false)));
        var semPlanilha = await fiscal.PostAsync(Rota(competenciaId), null);
        semPlanilha.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problema = (await semPlanilha.Content.ReadFromJsonAsync<ProblemDetails>(ApiFixture.Json))!;
        problema.Detail.ShouldBe("Para processar, envie antes a planilha de medição.");

        await fixture.NoBancoAsync(db => db.ArquivosImportados.Where(a => a.Id == ids.Pdf)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Vigente, false)));
        var semNenhum = await fiscal.PostAsync(Rota(competenciaId), null);
        (await semNenhum.Content.ReadFromJsonAsync<ProblemDetails>(ApiFixture.Json))!.Detail
            .ShouldBe("Para processar, envie antes a planilha de medição e o PDF de ponto.");

        (await fixture.NoBancoAsync(db => db.Processamentos.CountAsync(p => p.CompetenciaId == competenciaId))).ShouldBe(0);
    }

    [FactSkipSemBanco]
    public async Task Fora_de_Rascunho_EmSaneamento_e_Respondida_responde_409()
    {
        var (competenciaId, _) = await PrepararAsync(MesCompetencia.De(2091, 7));
        await fixture.NoBancoAsync(db => db.Competencias.Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusCompetencia.EmConferencia)));
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsync(Rota(competenciaId), null);

        resposta.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [FactSkipSemBanco]
    public async Task Leitura_recebe_403_e_competencia_inexistente_404()
    {
        var (competenciaId, _) = await PrepararAsync(MesCompetencia.De(2091, 8));
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await leitura.PostAsync(Rota(competenciaId), null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PostAsync(Rota(Guid.NewGuid()), null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    /// <summary>solloOperaEnvio desligado (padrão): 403 para a Sollo. Ligado (Fase 3): a Sollo processa.</summary>
    [FactSkipSemBanco]
    public async Task Sollo_processa_so_com_solloOperaEnvio_ligado()
    {
        var mes = MesCompetencia.De(2091, 10);
        var (competenciaId, _) = await PrepararAsync(mes);
        await using var api = ApiComLeitor(Leitor(mes, 12));

        using (var solloDesligado = await api.ClienteAsync("sollo@teste.local"))
        {
            var proibido = await solloDesligado.PostAsync(Rota(competenciaId), null);
            proibido.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            proibido.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        }

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            using var sollo = await api.ClienteAsync("sollo@teste.local");
            var resposta = await sollo.PostAsync(Rota(competenciaId), null);
            resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await resposta.Content.ReadFromJsonAsync<ResultadoProcessamentoDto>(ApiFixture.Json))!.Sucesso.ShouldBeTrue();
        }

        (await fixture.NoBancoAsync(db => db.Processamentos.CountAsync(p => p.CompetenciaId == competenciaId))).ShouldBe(1);
    }

    /// <summary>Clique duplo: a trava da competência faz o segundo esperar o primeiro; nada é duplicado.</summary>
    [FactSkipSemBanco]
    public async Task Dois_processamentos_ao_mesmo_tempo_nao_duplicam_dados()
    {
        var mes = MesCompetencia.De(2091, 12);
        var (competenciaId, _) = await PrepararAsync(mes);
        await using var api = ApiComLeitor(Leitor(mes, 13));
        using var fiscal = await api.ClienteAsync("fiscal@teste.local");
        using var gestor = await api.ClienteAsync("gestor@teste.local");

        var respostas = await Task.WhenAll(fiscal.PostAsync(Rota(competenciaId), null), gestor.PostAsync(Rota(competenciaId), null));

        respostas.Select(r => r.StatusCode).ShouldAllBe(s => s == HttpStatusCode.OK);
        var (cpfAlfa, cpfBeta) = DadosProcessamento.Cpfs(13);
        await fixture.NoBancoAsync(async db =>
        {
            (await db.Processamentos.CountAsync(p => p.CompetenciaId == competenciaId && p.Sucesso)).ShouldBe(2);
            (await db.Colaboradores.CountAsync(c => c.Cpf == cpfAlfa || c.Cpf == cpfBeta)).ShouldBe(2);
            (await db.CartoesPonto.CountAsync(c => c.CompetenciaId == competenciaId)).ShouldBe(2);
            (await db.LancamentosPlanilha.CountAsync(l => l.CompetenciaId == competenciaId)).ShouldBe(1);
            (await db.PaginasAnexas.CountAsync(p => p.CompetenciaId == competenciaId)).ShouldBe(2);
            return 0;
        });
    }

    // ---------- Apoio ----------

    private static string Rota(Guid competenciaId) => $"/api/v1/competencias/{competenciaId}/processar";

    private static LeitorFixo Leitor(MesCompetencia mes, int n) =>
        new(DadosProcessamento.Ponto(mes, n), DadosProcessamento.Planilha(DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa)));

    private ApiComLeitorFixo ApiComLeitor(LeitorFixo leitor) => new(fixture, leitor);

    /// <summary>
    /// Competência criada pela API (como Fiscal) e os dois arquivos registrados direto no banco, vigentes. O conteúdo
    /// não importa: quem lê é o <see cref="LeitorFixo"/>. Na rota sem o leitor trocado, a leitura nem é alcançada.
    /// </summary>
    private async Task<(Guid CompetenciaId, (Guid Planilha, Guid Pdf) Arquivos)> PrepararAsync(MesCompetencia mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = mes.ToString() });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        return await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            // SHA-256 fictício e único por teste (as decisões de páginas são guardadas por contrato + SHA-256 + página).
            ArquivoImportado Arquivo(TipoArquivo tipo, string extensao, char preenchimento) => new()
            {
                CompetenciaId = competenciaId, Tipo = tipo, NomeOriginal = $"ficticio{extensao}",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio{extensao}", TamanhoBytes = 1,
                Sha256 = $"{mes.Ano}{mes.Mes:00}".PadRight(64, preenchimento), EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            var planilha = Arquivo(TipoArquivo.PlanilhaMedicao, ".xlsx", 'a');
            var pdf = Arquivo(TipoArquivo.PontoPdf, ".pdf", 'b');
            db.ArquivosImportados.AddRange(planilha, pdf);
            await db.SaveChangesAsync();
            return (competenciaId, (planilha.Id, pdf.Id));
        });
    }

    /// <summary>
    /// Cópia da API do teste com a leitura de arquivos trocada. O token vem do login na API principal: a chave do JWT é
    /// a mesma, então vale aqui também.
    /// </summary>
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
