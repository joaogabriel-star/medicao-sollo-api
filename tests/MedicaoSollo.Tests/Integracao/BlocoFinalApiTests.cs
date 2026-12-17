using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Controllers;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Saidas;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-G (bloco final): competência criada pelo mês, pendências do fluxo novo (geração, reconciliação, resposta da
/// Sollo, decisão, reabrir, lote, manual), painel (e o tempo), ofício e relatório em .docx, fechamento e auditoria.
/// Meses 2083-05 (31 dias) e 2083-06; CPFs <c>CpfFicticio.Gerar("823nn000k")</c>. Valores fictícios no último cargo
/// (3.100 = 100 por dia, os mesmos da M4).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class BlocoFinalApiTests(ApiFixture fixture, ITestOutputHelper saida)
{
    private const string Mes = "2083-05";
    private const string Carla = "Carla BF Teste";
    private const string Davi = "Davi BF Teste";
    private const string AnotacaoTexto = "Anotacao ficticia BF para o oficio";
    private const string RespostaTexto = "Resposta ficticia BF da Sollo";
    private const string JustificativaTexto = "Justificativa ficticia BF";
    private const string MotivoFechar = "Motivo ficticio BF de fechamento";
    private const string AtestadoNoPonto = "Lanç. Operacional - MCID - ATEST ACOMP"; // tradução do seed → Atestado

    private static MultipartFormDataContent FormPonto(byte[] xlsx, string mes = Mes)
    {
        var arquivo = new ByteArrayContent(xlsx);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { arquivo, "arquivo", "ponto.xlsx" }, { new StringContent(mes), "mes" } };
    }

    private static MultipartFormDataContent FormRegistro(
        Guid colaboradorId, string inicio, string fim, string tipo, bool houve = false, string? substitutoNome = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(colaboradorId.ToString()), "colaboradorId" },
            { new StringContent(inicio), "dataInicio" },
            { new StringContent(fim), "dataFim" },
            { new StringContent("1"), "fracao" },
            { new StringContent(tipo), "tipoDocumento" },
            { new StringContent(houve ? "true" : "false"), "houveCobertura" },
        };
        if (substitutoNome is not null)
        {
            form.Add(new StringContent(substitutoNome), "substitutoNome");
        }

        return form;
    }

    private static byte[] Ponto(bool carlaTrabalhaNoDia6) => PlanilhaPonto.Gerar(
    [
        PlanilhaPonto.Dia(Carla, "BF-0101", "03/05/2083"),
        carlaTrabalhaNoDia6
            ? PlanilhaPonto.Trabalhado(Carla, "BF-0101", new DateOnly(2083, 5, 6))
            : PlanilhaPonto.Dia(Carla, "BF-0101", "06/05/2083", obs: AtestadoNoPonto),
        PlanilhaPonto.Trabalhado(Carla, "BF-0101", new DateOnly(2083, 5, 20)),
        PlanilhaPonto.Trabalhado(Davi, "BF-0102", new DateOnly(2083, 5, 20)),
    ]);

    private static async Task<Guid> ColaboradorAsync(HttpClient preposta, Guid cargoId, string nome, int n, string matricula)
    {
        var resposta = await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome, cpf = CpfFicticio.Gerar($"823{n:00}0001"), matricula, cargoId, admissao = "2080-01-02",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.Id;
    }

    private static async Task<PainelMesDto> PainelAsync(HttpClient cliente, string mes = Mes)
    {
        var resposta = await cliente.GetAsync($"/api/v1/painel?mes={mes}");
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<PainelMesDto>(ApiFixture.Json))!;
    }

    private static async Task<List<PendenciaDto>> PendenciasAsync(HttpClient cliente, Guid competenciaId) =>
        (await cliente.GetFromJsonAsync<List<PendenciaDto>>($"/api/v1/competencias/{competenciaId}/pendencias?fluxo=novo", ApiFixture.Json))!;

    private static async Task<string?> CodigoAsync(HttpResponseMessage resposta)
    {
        var problema = await resposta.Content.ReadFromJsonAsync<Dictionary<string, object>>(ApiFixture.Json);
        return problema!.TryGetValue("codigo", out var codigo) ? codigo.ToString() : null;
    }

    private async Task<byte[]> BaixarAsync(HttpClient cliente, Guid arquivoId)
    {
        var link = await cliente.GetFromJsonAsync<UrlDownloadDto>($"/api/v1/arquivos/{arquivoId}/download", ApiFixture.Json);
        using var anonimo = fixture.CriarCliente();
        var resposta = await anonimo.GetAsync(link!.Url);
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        resposta.Content.Headers.ContentType!.MediaType.ShouldBe(DocxSaidas.TipoConteudo);
        return await resposta.Content.ReadAsByteArrayAsync();
    }

    private static Task<HttpResponseMessage> DecidirDiaAsync(
        HttpClient fiscal, Guid colaboradorId, string data, string status, string? anotacao = null, bool paraOficio = false) =>
        fiscal.PutAsJsonAsync("/api/v1/conferencia/decisao", new { colaboradorId, data, status, anotacao, paraOficio });

    [FactSkipSemBanco]
    public async Task Fluxo_do_mes_do_ponto_ao_fechamento()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var cargos = (await gestor.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var cargo = cargos.Last();
        (await gestor.PutAsJsonAsync($"/api/v1/cargos/{cargo.Id}/valores", new { valorPosto = 3100m, remuneracao = 1550m }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var carlaId = await ColaboradorAsync(preposta, cargo.Id, Carla, 1, "BF-0101");
        var daviId = await ColaboradorAsync(preposta, cargo.Id, Davi, 2, "BF-0102");

        // ---- Painel antes de tudo: sem competência, sem ponto ----
        (await preposta.GetAsync($"/api/v1/painel?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await leitura.GetAsync($"/api/v1/painel?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.GetAsync("/api/v1/painel?mes=2083-5")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var vazio = await PainelAsync(fiscal);
        vazio.Competencia.ShouldBeNull();
        vazio.Fechamento.Bloqueios.ShouldBe(["SEM_PONTO", "MEDICAO_NAO_GERADA"]);
        (vazio.Etapas.Ponto.ImportadoEm, vazio.Etapas.Ponto.Dias).ShouldBe(((DateTimeOffset?)null, 0));

        // ---- Importar o ponto cria a competência do mês (Rascunho) e a pendência da ocorrência sem registro ----
        (await preposta.PostAsync("/api/v1/ponto/importar", FormPonto(Ponto(carlaTrabalhaNoDia6: false)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var painel = await PainelAsync(fiscal);
        var competencia = painel.Competencia.ShouldNotBeNull();
        competencia.Status.ShouldBe(StatusCompetencia.Rascunho);
        competencia.AcoesPermitidas.ShouldBeEmpty(); // fiscal não fecha
        (await PainelAsync(gestor)).Competencia!.AcoesPermitidas.ShouldBe(["fechar"]);
        painel.Etapas.Ponto.Dias.ShouldBe(4);
        painel.Etapas.Ponto.ImportadoEm.ShouldNotBeNull();
        var id = competencia.Id;
        (await fiscal.GetFromJsonAsync<PainelMesDto>($"/api/v1/competencias/{id}/painel", ApiFixture.Json))!.Mes.ShouldBe(Mes);

        var depoisDoPonto = await PendenciasAsync(fiscal, id);
        var ocorrencia = depoisDoPonto.ShouldHaveSingleItem(); // a falta do dia 3 ainda não foi decidida
        (ocorrencia.Regra, ocorrencia.SecaoOficio, ocorrencia.Datas.Single()).ShouldBe((RegraId.OcorrenciaSemRegistro, 2, new DateOnly(2083, 5, 6)));
        ocorrencia.Texto.ShouldNotContain(Carla);
        (await fiscal.GetAsync($"/api/v1/competencias/{id}/pendencias?fluxo=x")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // ---- Decisões da conferência: a falta confirmada vira glosa (seção 3); a anotação "para o ofício" vira pendência ----
        (await DecidirDiaAsync(fiscal, carlaId, "2083-05-03", "Confirmado")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await DecidirDiaAsync(fiscal, carlaId, "2083-05-06", "Devolvido", AnotacaoTexto, paraOficio: true)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // ---- Registros do Davi: um devolvido (Declaração, sem glosa) e um coberto sem o ponto de quem cobriu ----
        var devolvido = await preposta.PostAsync("/api/v1/registros-ausencia", FormRegistro(daviId, "2083-05-10", "2083-05-11", "Declaracao"));
        devolvido.StatusCode.ShouldBe(HttpStatusCode.Created);
        var devolvidoId = (await devolvido.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!.Id;
        (await fiscal.PostAsJsonAsync($"/api/v1/registros-ausencia/{devolvidoId}/devolver", new { motivo = "Motivo ficticio BF devolucao" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await preposta.PostAsync("/api/v1/registros-ausencia",
                FormRegistro(daviId, "2083-05-12", "2083-05-12", "Declaracao", houve: true, substitutoNome: "Pessoa Externa BF")))
            .StatusCode.ShouldBe(HttpStatusCode.Created);

        var pendencias = await PendenciasAsync(fiscal, id);
        pendencias.Select(p => p.Regra).Order().ShouldBe(
        [
            RegraId.OcorrenciaSemRegistro, RegraId.RegistroDevolvido, RegraId.PontoCoberturaPendente, RegraId.FaltaSemJustificativa,
            RegraId.AnotacaoConferencia,
        ]);
        var falta = pendencias.Single(p => p.Regra == RegraId.FaltaSemJustificativa);
        (falta.SecaoOficio, falta.GlosaSugerida, falta.Natureza).ShouldBe((3, (decimal?)100m, NaturezaPendencia.Comprovada));
        var anotacao = pendencias.Single(p => p.Regra == RegraId.AnotacaoConferencia);
        (anotacao.SecaoOficio, anotacao.Texto).ShouldBe((2, $"Em 06/05/2083: {AnotacaoTexto}"));
        pendencias.Single(p => p.Regra == RegraId.RegistroDevolvido).Datas.ShouldBe([new DateOnly(2083, 5, 10), new DateOnly(2083, 5, 11)]);
        var pontoCobertura = pendencias.Single(p => p.Regra == RegraId.PontoCoberturaPendente);

        // ---- Pendência manual (A F): validação, colaborador de fora, 201 ----
        var rotaManual = $"/api/v1/competencias/{id}/pendencias";
        (await preposta.PostAsJsonAsync(rotaManual, new { titulo = "x", texto = "y", secaoOficio = 1, natureza = "Indicio" }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PostAsJsonAsync(rotaManual, new { titulo = "Título", texto = "Texto", secaoOficio = 5, natureza = "Indicio" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PostAsJsonAsync(rotaManual, new { titulo = "Título", texto = "Texto", secaoOficio = 1 }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PostAsJsonAsync(rotaManual, new { colaboradorId = Guid.NewGuid(), titulo = "Título", texto = "Texto", secaoOficio = 1, natureza = "Indicio" }))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var manualResposta = await fiscal.PostAsJsonAsync(rotaManual, new
        {
            colaboradorId = daviId, datas = new[] { "2083-05-12" }, titulo = "Substituto sem o requisito do cargo",
            texto = "Texto manual ficticio BF.", secaoOficio = 1, natureza = "Indicio",
        });
        manualResposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var manual = (await manualResposta.Content.ReadFromJsonAsync<PendenciaDto>(ApiFixture.Json))!;
        (manual.Regra, manual.SecaoOficio, manual.Status, manual.Natureza).ShouldBe((RegraId.Manual, 1, StatusPendencia.Aberta, NaturezaPendencia.Indicio));

        // ---- Prévia do ofício: seções 1, 2 e 3, com nome e matrícula no item ----
        (await preposta.GetAsync($"/api/v1/competencias/{id}/oficio/previa")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var previa = (await fiscal.GetFromJsonAsync<OficioPreviaDto>($"/api/v1/competencias/{id}/oficio/previa", ApiFixture.Json))!;
        previa.Secoes.Select(s => s.Numero).ShouldBe([1, 2, 3]);
        previa.TotalItens.ShouldBe(6);
        var itemFalta = previa.Secoes.Single(s => s.Numero == 3).Itens.ShouldHaveSingleItem();
        itemFalta.Colaborador.ShouldBe(new ColaboradorOficioDto(carlaId, Carla, "BF-0101"));
        itemFalta.PendenciaIds.ShouldBe([falta.Id]);

        // ---- Ofício e relatório em .docx (A F), baixados pela URL temporária ----
        var rotaOficio = $"/api/v1/competencias/{id}/saidas/oficio";
        (await preposta.PostAsJsonAsync(rotaOficio, new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PostAsJsonAsync(rotaOficio, new { prazoRespostaDias = 0 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var oficioResposta = await fiscal.PostAsJsonAsync(rotaOficio, new { prazoRespostaDias = 10 });
        oficioResposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var oficio = (await oficioResposta.Content.ReadFromJsonAsync<ArquivoDto>(ApiFixture.Json))!;
        (oficio.Tipo, oficio.NomeOriginal, oficio.Versao, oficio.Vigente).ShouldBe((TipoArquivo.SaidaGerada, $"oficio-{Mes}.docx", 1, true));
        var paragrafos = DocxSaidas.Paragrafos(await BaixarAsync(fiscal, oficio.Id));
        paragrafos.ShouldContain("1. Desvio de função / requisito na cobertura");
        paragrafos.ShouldContain("2. Complementação de documentação comprobatória");
        paragrafos.ShouldContain("3. Ausência de cobertura nos postos");
        paragrafos.ShouldNotContain(p => p.StartsWith("4. ", StringComparison.Ordinal));
        paragrafos.ShouldContain($"3.1. {Carla} (matrícula BF-0101) – Falta sem justificativa");
        paragrafos.ShouldContain(p => p.Contains("no prazo de 10 dias úteis", StringComparison.Ordinal));

        var segunda = (await (await fiscal.PostAsJsonAsync(rotaOficio, new { })).Content.ReadFromJsonAsync<ArquivoDto>(ApiFixture.Json))!;
        segunda.Versao.ShouldBe(2); // sem prazo: o padrão
        DocxSaidas.Paragrafos(await BaixarAsync(gestor, segunda.Id)).ShouldContain(p => p.Contains("no prazo de 5 dias úteis", StringComparison.Ordinal));

        var relatorioResposta = await fiscal.PostAsync($"/api/v1/competencias/{id}/saidas/relatorio-pendencias", null);
        relatorioResposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var relatorio = (await relatorioResposta.Content.ReadFromJsonAsync<ArquivoDto>(ApiFixture.Json))!;
        relatorio.NomeOriginal.ShouldBe($"relatorio-pendencias-{Mes}.docx");
        var linhasRelatorio = DocxSaidas.Paragrafos(await BaixarAsync(fiscal, relatorio.Id));
        linhasRelatorio.ShouldContain("Relação de pendências – 05/2083");
        linhasRelatorio.ShouldContain(p => p.StartsWith($"{Carla} – matrícula BF-0101", StringComparison.Ordinal));
        linhasRelatorio.ShouldContain(p => p.StartsWith($"{Davi} – matrícula BF-0102", StringComparison.Ordinal));
        (await preposta.GetAsync($"/api/v1/arquivos/{relatorio.Id}/download")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        painel = await PainelAsync(fiscal);
        (painel.Etapas.Oficio.PendenciasAbertas, painel.Etapas.Oficio.MinutaGeradaEm is not null, painel.Etapas.Oficio.RelatorioGeradoEm is not null)
            .ShouldBe((6, true, true));
        // 4-H: os campos que o front lê no topo e nas etapas.
        (painel.Etapas.Oficio.MinutaGerada, painel.Etapas.Oficio.Aviso).ShouldBe((true, (string?)null));
        (painel.CompetenciaId, painel.Status, painel.ValoresRestritos).ShouldBe(((Guid?)id, (StatusCompetencia?)StatusCompetencia.Rascunho, false));
        painel.Historico.Select(h => h.Para).ShouldBe([StatusCompetencia.Rascunho]);
        painel.Etapas.Registros.Aviso.ShouldBe("1 registro devolvido aguardando correção da preposta.");
        painel.Etapas.Ponto.Aviso.ShouldBeNull();
        painel.Distribuicoes.OcorrenciasPontoPorTipo.ShouldBe([new ContagemPainelDto("Atestado", 1)]); // o dia 6 da Carla

        // ---- Resposta da Sollo (registrada pela fiscalização), decisão, reabrir ----
        var rotaFalta = $"/api/v1/pendencias/{falta.Id}";
        (await preposta.PostAsJsonAsync($"{rotaFalta}/resposta-sollo", new { texto = "x", recebidaEm = "2083-06-05" }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PostAsJsonAsync($"{rotaFalta}/resposta-sollo", new { texto = RespostaTexto })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var respondida = await fiscal.PostAsJsonAsync($"{rotaFalta}/resposta-sollo", new { texto = RespostaTexto, recebidaEm = "2083-06-05", origem = "E-mail" });
        respondida.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dtoRespondida = (await respondida.Content.ReadFromJsonAsync<PendenciaDto>(ApiFixture.Json))!;
        dtoRespondida.Status.ShouldBe(StatusPendencia.Respondida);
        var interacao = dtoRespondida.Interacoes.ShouldHaveSingleItem();
        (interacao.Tipo, interacao.RecebidaEm, interacao.Origem, interacao.Texto)
            .ShouldBe((TipoInteracaoPendencia.RespostaSollo, (DateOnly?)new DateOnly(2083, 6, 5), "E-mail", RespostaTexto));

        (await fiscal.PostAsJsonAsync($"{rotaFalta}/decisao", new { decisao = "Mantida" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PostAsJsonAsync($"{rotaFalta}/decisao", new { decisao = "Aberta", justificativa = "x" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var mantida = await fiscal.PostAsJsonAsync($"{rotaFalta}/decisao", new { decisao = "Mantida", justificativa = JustificativaTexto });
        mantida.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await mantida.Content.ReadFromJsonAsync<PendenciaDto>(ApiFixture.Json))!.Status.ShouldBe(StatusPendencia.Mantida);
        var deNovo = await fiscal.PostAsJsonAsync($"{rotaFalta}/decisao", new { decisao = "Sanada" });
        deNovo.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(deNovo)).ShouldBe(PendenciasController.CodigoStatusInvalido);
        (await fiscal.PostAsJsonAsync($"{rotaFalta}/resposta-sollo", new { texto = "x", recebidaEm = "2083-06-05" }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await fiscal.PostAsJsonAsync($"{rotaFalta}/reabrir", new { })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var reaberta = await gestor.PostAsJsonAsync($"{rotaFalta}/reabrir", new { justificativa = JustificativaTexto });
        reaberta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dtoReaberta = (await reaberta.Content.ReadFromJsonAsync<PendenciaDto>(ApiFixture.Json))!;
        dtoReaberta.Status.ShouldBe(StatusPendencia.Aberta);
        dtoReaberta.Interacoes.Select(i => i.Tipo).ShouldBe(
            [TipoInteracaoPendencia.RespostaSollo, TipoInteracaoPendencia.Decisao, TipoInteracaoPendencia.Reabertura]);
        (await fiscal.PostAsJsonAsync($"/api/v1/pendencias/{Guid.NewGuid()}/decisao", new { decisao = "Sanada" }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // ---- Decisão em lote: tudo ou nada ----
        var rotaLote = $"/api/v1/competencias/{id}/pendencias/decisao-lote";
        (await fiscal.PostAsJsonAsync(rotaLote, new { pendenciaIds = new[] { falta.Id, Guid.NewGuid() }, decisao = "Sanada" }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var lote = await fiscal.PostAsJsonAsync(rotaLote, new { pendenciaIds = new[] { falta.Id, pontoCobertura.Id }, decisao = "AceitaPelaFiscalizacao", justificativa = JustificativaTexto });
        lote.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await lote.Content.ReadFromJsonAsync<DecisaoLoteDto>(ApiFixture.Json))!.Decididas.ShouldBe(2);
        var loteRepetido = await fiscal.PostAsJsonAsync(rotaLote, new { pendenciaIds = new[] { falta.Id, manual.Id }, decisao = "Sanada" });
        loteRepetido.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await fixture.NoBancoAsync(db => db.Pendencias.AsNoTracking().SingleAsync(p => p.Id == manual.Id))).Status.ShouldBe(StatusPendencia.Aberta);

        // ---- Reconciliação: reimportar o ponto (dia 6 trabalhado) e corrigir o registro devolvido ----
        (await preposta.PostAsync("/api/v1/ponto/importar", FormPonto(Ponto(carlaTrabalhaNoDia6: true)))).StatusCode.ShouldBe(HttpStatusCode.OK);
        var editado = await preposta.PutAsync($"/api/v1/registros-ausencia/{devolvidoId}", FormRegistro(daviId, "2083-05-10", "2083-05-11", "Declaracao"));
        editado.StatusCode.ShouldBe(HttpStatusCode.OK);

        var reconciliadas = await fixture.NoBancoAsync(db => db.Pendencias.AsNoTracking().Where(p => p.CompetenciaId == id).ToListAsync());
        reconciliadas.Single(p => p.Regra == RegraId.OcorrenciaSemRegistro).Status.ShouldBe(StatusPendencia.ResolvidaPorReprocessamento);
        reconciliadas.Single(p => p.Regra == RegraId.AnotacaoConferencia).Status.ShouldBe(StatusPendencia.ResolvidaPorReprocessamento);
        reconciliadas.Single(p => p.Regra == RegraId.RegistroDevolvido).Status.ShouldBe(StatusPendencia.ResolvidaPorReprocessamento);
        reconciliadas.Single(p => p.Regra == RegraId.FaltaSemJustificativa).Status.ShouldBe(StatusPendencia.AceitaPelaFiscalizacao);
        reconciliadas.Single(p => p.Regra == RegraId.PontoCoberturaPendente).Status.ShouldBe(StatusPendencia.AceitaPelaFiscalizacao);
        reconciliadas.Single(p => p.Id == manual.Id).Status.ShouldBe(StatusPendencia.Aberta); // a manual não muda

        // ---- Fechar: só o Admin; bloqueado pela conferência e pela medição ----
        var rotaFechar = $"/api/v1/competencias/{id}/fechar";
        (await fiscal.PostAsJsonAsync(rotaFechar, new { })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var bloqueado = await gestor.PostAsJsonAsync(rotaFechar, new { });
        bloqueado.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(bloqueado)).ShouldBe(CompetenciasController.CodigoFechamentoBloqueado);
        var corpoBloqueado = (await bloqueado.Content.ReadAsStringAsync()).Replace(" ", string.Empty);
        corpoBloqueado.ShouldContain("\"bloqueios\":[\"CONFERENCIA_PENDENTE\",\"MEDICAO_NAO_GERADA\"]");
        (await gestor.PostAsJsonAsync(rotaFechar, new { forcar = true, motivo = "curto" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Decide os dias do Davi e gera a medição: a prévia traz a glosa total (1 falta = 100).
        foreach (var data in new[] { "2083-05-10", "2083-05-11", "2083-05-12" })
        {
            (await DecidirDiaAsync(fiscal, daviId, data, "Confirmado")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var previaMedicao = (await fiscal.GetFromJsonAsync<MedicaoPreviaDto>($"/api/v1/medicao/previa?mes={Mes}", ApiFixture.Json))!;
        (previaMedicao.Pendentes, previaMedicao.PodeGerar, previaMedicao.Totais.GlosaTotal).ShouldBe((0, true, (decimal?)100m));
        (await fiscal.GetAsync($"/api/v1/medicao/planilha.xlsx?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        painel = await PainelAsync(gestor);
        (painel.Fechamento.PodeFechar, painel.Fechamento.Bloqueios.Count).ShouldBe((true, 0));
        (painel.Etapas.Medicao.GeradaPor is not null, painel.Etapas.Medicao.Forcada, painel.Etapas.Medicao.GlosaTotal)
            .ShouldBe((true, (bool?)false, (decimal?)100m));
        (painel.Etapas.Conferencia.Pendentes, painel.Etapas.Conferencia.Decididos).ShouldBe((0, painel.Etapas.Conferencia.Total));
        painel.Etapas.Registros.ShouldBe(new RegistrosPainelDto(2, 0));

        // 4-H: distribuições (só contagens maiores que zero) e o total de P dos 6 meses até o do painel.
        var distribuicoes = painel.Distribuicoes;
        distribuicoes.GlosasPorMotivo.ShouldBe([new ContagemPainelDto(ConferenciaDiaPonto.MotivoFaltaSemJustificativa, 1)]);
        distribuicoes.OcorrenciasPontoPorTipo.ShouldBeEmpty(); // o dia 6 virou trabalhado na reimportação
        distribuicoes.RegistrosPorTipo.ShouldBe([new ContagemPainelDto("Declaracao", 2)]);
        distribuicoes.TotalPUltimosMeses.Select(t => t.Mes).ShouldBe(["2082-12", "2083-01", "2083-02", "2083-03", "2083-04", "2083-05"]);
        distribuicoes.TotalPUltimosMeses[^1].TotalP.ShouldBe(previaMedicao.Totais.P);
        distribuicoes.TotalPUltimosMeses.SkipLast(1).ShouldAllBe(t => t.TotalP == null);

        // Tempo do painel (meta da 4-G: menos de 2 s).
        var relogio = Stopwatch.StartNew();
        await PainelAsync(gestor);
        relogio.Stop();
        saida.WriteLine($"Painel do mês: {relogio.ElapsedMilliseconds} ms");
        relogio.ElapsedMilliseconds.ShouldBeLessThan(2000);

        var fechada = await gestor.PostAsJsonAsync(rotaFechar, new { });
        fechada.StatusCode.ShouldBe(HttpStatusCode.OK);
        var painelFechado = (await fechada.Content.ReadFromJsonAsync<PainelMesDto>(ApiFixture.Json))!;
        painelFechado.Competencia!.Status.ShouldBe(StatusCompetencia.Fechada);
        painelFechado.Competencia.AcoesPermitidas.ShouldBeEmpty();
        painelFechado.Competencia.Historico.Select(h => h.Para).ShouldBe([StatusCompetencia.Rascunho, StatusCompetencia.Fechada]);
        var deNovoFechar = await gestor.PostAsJsonAsync(rotaFechar, new { });
        deNovoFechar.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(deNovoFechar)).ShouldBe(CompetenciasController.CodigoStatusInvalido);
        var depoisDeFechar = await fiscal.PostAsJsonAsync(rotaManual, new { titulo = "Título", texto = "Texto", secaoOficio = 2, natureza = "Indicio" });
        depoisDeFechar.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(depoisDeFechar)).ShouldBe(PendenciasController.CodigoCompetenciaFechada);
        (await fiscal.PostAsJsonAsync($"/api/v1/pendencias/{manual.Id}/decisao", new { decisao = "Sanada" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // ---- Fechar forçado (2083-06: o registro cria a competência; sem ponto nem medição) ----
        (await preposta.PostAsync("/api/v1/registros-ausencia", FormRegistro(carlaId, "2083-06-10", "2083-06-10", "Declaracao")))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        var junho = await PainelAsync(gestor, "2083-06");
        junho.Fechamento.PodeFechar.ShouldBeFalse();
        junho.Fechamento.Bloqueios.ShouldBe(["SEM_PONTO", "MEDICAO_NAO_GERADA"]);
        var forcada = await gestor.PostAsJsonAsync($"/api/v1/competencias/{junho.Competencia!.Id}/fechar", new { forcar = true, motivo = MotivoFechar });
        forcada.StatusCode.ShouldBe(HttpStatusCode.OK);
        var historico = await fixture.NoBancoAsync(db => db.Competencias.AsNoTracking()
            .Where(c => c.Id == junho.Competencia.Id).SelectMany(c => c.Historico).Where(h => h.Para == StatusCompetencia.Fechada).SingleAsync());
        (historico.Forcado, historico.Motivo).ShouldBe((true, MotivoFechar));

        // ---- Auditoria: ação legível por evento; nunca nome, matrícula, anotação, resposta, justificativa ou motivo ----
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Acao.Contains("pendencias") || l.Acao.Contains("saidas/") || l.Acao.Contains("/fechar")
                        || l.Acao.Contains("registros-ausencia") || l.Acao.Contains("conferencia/decisao") || l.Acao.Contains("ponto/importar")
                        || l.Acao.Contains("oficio/previa"))
            .Select(l => new { l.Acao, l.Detalhes })
            .ToListAsync());
        foreach (var log in logs)
        {
            foreach (var proibido in new[] { "BF Teste", "BF-01", AnotacaoTexto, RespostaTexto, JustificativaTexto, MotivoFechar, "Externa BF", "Motivo ficticio" })
            {
                log.Acao.ShouldNotContain(proibido);
                (log.Detalhes ?? string.Empty).ShouldNotContain(proibido);
            }
        }

        var acoes = logs.Select(l => l.Acao).ToHashSet();
        acoes.ShouldContain("Ponto: importação (POST /api/v1/ponto/importar)");
        acoes.ShouldContain("Conferência: decisão do dia (PUT /api/v1/conferencia/decisao)");
        acoes.ShouldContain("Registro de ausência: criar (POST /api/v1/registros-ausencia)");
        acoes.ShouldContain("Registro de ausência: editar (PUT /api/v1/registros-ausencia/{registroId:guid})");
        acoes.ShouldContain("Registro de ausência: devolver (POST /api/v1/registros-ausencia/{registroId:guid}/devolver)");
        acoes.ShouldContain("Pendência: criar manual (POST /api/v1/competencias/{id:guid}/pendencias)");
        acoes.ShouldContain("Pendência: resposta da Sollo (POST /api/v1/pendencias/{pendenciaId:guid}/resposta-sollo)");
        acoes.ShouldContain("Pendência: decisão (POST /api/v1/pendencias/{pendenciaId:guid}/decisao)");
        acoes.ShouldContain("Pendência: reabrir (POST /api/v1/pendencias/{pendenciaId:guid}/reabrir)");
        acoes.ShouldContain("Pendências: decisão em lote (POST /api/v1/competencias/{id:guid}/pendencias/decisao-lote)");
        acoes.ShouldContain("Ofício: geração da minuta (POST /api/v1/competencias/{id:guid}/saidas/oficio)");
        acoes.ShouldContain("Relatório de pendências: geração (POST /api/v1/competencias/{id:guid}/saidas/relatorio-pendencias)");
        acoes.ShouldContain("Competência: fechar o mês (POST /api/v1/competencias/{id:guid}/fechar)");
        acoes.ShouldContain("Competência: fechar o mês (forçado, motivo registrado no histórico) (POST /api/v1/competencias/{id:guid}/fechar)");
        logs.ShouldContain(l => l.Acao.Contains("/fechar") && l.Detalhes != null
                                && l.Detalhes.Replace(" ", string.Empty).Contains($"\"motivoTamanho\":{MotivoFechar.Length}"));

        var login = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking().AnyAsync(l => l.Acao == AcoesLegiveis.Login));
        login.ShouldBeTrue();
    }
}
