using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-H (ajustes v2): atualização de colaboradores pelo ponto, conferência por colaborador, alertas da preposta e
/// o tempo do painel e da conferência por colaborador num mês cheio. Meses 2084-03 (fluxo) e 2084-11 (mês cheio); CPFs
/// <c>CpfFicticio.Gerar("824nn000k")</c> e <c>"8249nnnnn"</c>. Só dados fictícios.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AjustesV2ApiTests(ApiFixture fixture, ITestOutputHelper saida)
{
    private const string Mes = "2084-03";
    private const string Gil = "Gil AV2 Teste";
    private const string Hana = "Hana AV2 Teste";
    private const string Igor = "Igor AV2 Teste";
    private const string Fora = "Pessoa Fora Do Cadastro AV2";
    private const string MotivoDevolucao = "Motivo ficticio AV2 de devolucao";

    private static MultipartFormDataContent FormPonto(byte[] xlsx, string mes = Mes)
    {
        var arquivo = new ByteArrayContent(xlsx);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { arquivo, "arquivo", "ponto.xlsx" }, { new StringContent(mes), "mes" } };
    }

    private static MultipartFormDataContent FormRegistro(Guid colaboradorId, string inicio, string fim, string tipo)
    {
        return new MultipartFormDataContent
        {
            { new StringContent(colaboradorId.ToString()), "colaboradorId" },
            { new StringContent(inicio), "dataInicio" },
            { new StringContent(fim), "dataFim" },
            { new StringContent("1"), "fracao" },
            { new StringContent(tipo), "tipoDocumento" },
            { new StringContent("false"), "houveCobertura" },
        };
    }

    private static async Task<Guid> ColaboradorAsync(HttpClient preposta, string nome, int n, string matricula)
    {
        var cargos = (await preposta.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var resposta = await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome, cpf = CpfFicticio.Gerar($"824{n:00}0001"), matricula, cargoId = cargos[0].Id, admissao = "2083-01-03",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.Id;
    }

    [FactSkipSemBanco]
    public async Task Atualizacao_conferencia_por_colaborador_e_alertas_do_mes()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var gilId = await ColaboradorAsync(preposta, Gil, 1, "AV2-0101");
        var hanaId = await ColaboradorAsync(preposta, Hana, 2, "AV2-0102");
        var igorId = await ColaboradorAsync(preposta, Igor, 3, "AV2-0103"); // ativo, fora do ponto

        // ---- Importar: Gil falta dia 6 e trabalha dia 7 (a data de corte); Hana trabalha dia 7; alguém fora do cadastro ----
        var importar = await preposta.PostAsync("/api/v1/ponto/importar", FormPonto(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia(Gil, "AV2-0101", "06/03/2084", carga: "08:00", saldo: "-08:00"),
            PlanilhaPonto.Trabalhado(Gil, "AV2-0101", new DateOnly(2084, 3, 7)),
            PlanilhaPonto.Trabalhado(Hana, "AV2-0102", new DateOnly(2084, 3, 7)),
            PlanilhaPonto.Trabalhado(Fora, "AV2-0999", new DateOnly(2084, 3, 7)),
        ])));
        importar.StatusCode.ShouldBe(HttpStatusCode.OK);
        var resultado = (await importar.Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;
        resultado.AtualizacaoColaboradores.SemCadastro.ShouldBe([new PessoaSemCadastroDto(Fora, "AV2-0999")]);
        resultado.AtualizacaoColaboradores.AtivosSemPonto.ShouldContain(new AtivoSemPontoDto(igorId, Igor, "AV2-0103"));
        resultado.AtualizacaoColaboradores.AtivosSemPonto.ShouldNotContain(a => a.Id == gilId || a.Id == hanaId);

        // ---- GET da atualização (A F P): o mesmo resumo; admitir quem faltava tira da lista ----
        const string rotaAtualizacao = $"/api/v1/ponto/atualizacao-colaboradores?mes={Mes}";
        (await leitura.GetAsync(rotaAtualizacao)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync("/api/v1/ponto/atualizacao-colaboradores?mes=2084-3")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var atualizacao = (await fiscal.GetFromJsonAsync<AtualizacaoColaboradoresDto>(rotaAtualizacao, ApiFixture.Json))!;
        atualizacao.SemCadastro.ShouldBe(resultado.AtualizacaoColaboradores.SemCadastro);
        await ColaboradorAsync(preposta, Fora, 4, "AV2-0999");
        (await preposta.GetFromJsonAsync<AtualizacaoColaboradoresDto>(rotaAtualizacao, ApiFixture.Json))!.SemCadastro.ShouldBeEmpty();

        // ---- Conferência por colaborador (A F P) ----
        const string rotaFaixa = $"/api/v1/conferencia/colaboradores?mes={Mes}";
        (await leitura.GetAsync(rotaFaixa)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.GetAsync("/api/v1/conferencia/colaboradores?mes=x")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var faixa = (await preposta.GetFromJsonAsync<List<ConferenciaColaboradorDto>>(rotaFaixa, ApiFixture.Json))!;
        var gil = faixa.Single(f => f.Colaborador.Id == gilId);
        gil.Colaborador.Nome.ShouldBe(Gil);
        gil.Contagens.ShouldBe(new ContagensConferenciaColaboradorDto(Trabalhados: 1, Faltas: 1, Justificados: 0, Glosas: 1, Pendentes: 1, Devolvidos: 0));
        gil.SaldoMinutos.ShouldBe(-480);
        gil.Dias.Select(d => (d.Data, d.Situacao, d.Resultado, d.Decisao)).ShouldBe(
        [
            (new DateOnly(2084, 3, 6), (SituacaoDiaPonto?)SituacaoDiaPonto.SemBatida, ResultadoConferencia.FaltaSemRegistro, (StatusConferencia?)StatusConferencia.Pendente),
            (new DateOnly(2084, 3, 7), SituacaoDiaPonto.Trabalhado, ResultadoConferencia.SemOcorrencia, null),
        ]);
        faixa.Single(f => f.Colaborador.Id == hanaId).Contagens.Pendentes.ShouldBe(0);
        var nomes = faixa.Select(f => TextoNormalizado.Normalizar(f.Colaborador.Nome)).ToList();
        nomes.ShouldBe(nomes.Order(StringComparer.Ordinal).ToList());

        // ?pendentes=true só traz quem tem dia sem decisão; decidir tira da lista.
        var comPendentes = (await fiscal.GetFromJsonAsync<List<ConferenciaColaboradorDto>>($"{rotaFaixa}&pendentes=true", ApiFixture.Json))!;
        comPendentes.ShouldContain(f => f.Colaborador.Id == gilId);
        comPendentes.ShouldNotContain(f => f.Colaborador.Id == hanaId);
        (await fiscal.PutAsJsonAsync("/api/v1/conferencia/decisao", new { colaboradorId = gilId, data = "2084-03-06", status = "Confirmado" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var semPendentes = (await fiscal.GetFromJsonAsync<List<ConferenciaColaboradorDto>>($"{rotaFaixa}&pendentes=false", ApiFixture.Json))!;
        semPendentes.Single(f => f.Colaborador.Id == gilId).Dias[0].Decisao.ShouldBe(StatusConferencia.Confirmado);

        // ---- Alertas (A F P): devolvido com o motivo, sem documento e pendência aberta da seção 2 ----
        var devolver = await preposta.PostAsync("/api/v1/registros-ausencia", FormRegistro(hanaId, "2084-03-12", "2084-03-13", "Declaracao"));
        devolver.StatusCode.ShouldBe(HttpStatusCode.Created);
        var devolvidoId = (await devolver.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!.Id;
        (await fiscal.PostAsJsonAsync($"/api/v1/registros-ausencia/{devolvidoId}/devolver", new { motivo = MotivoDevolucao }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var semDoc = await preposta.PostAsync("/api/v1/registros-ausencia", FormRegistro(igorId, "2084-03-20", "2084-03-20", "AtestadoMedico"));
        semDoc.StatusCode.ShouldBe(HttpStatusCode.Created);
        var semDocId = (await semDoc.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!.Id;

        (await preposta.GetAsync("/api/v1/alertas?mes=2084-3")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        foreach (var cliente in new[] { preposta, fiscal, gestor })
        {
            (await cliente.GetAsync($"/api/v1/alertas?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // Coordenação, 17/12: Leitura e Sollo ficam fora (403, mesmo com o mês inválido: a autorização vem antes).
        foreach (var cliente in new[] { leitura, sollo })
        {
            (await cliente.GetAsync($"/api/v1/alertas?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await cliente.GetAsync("/api/v1/alertas?mes=x")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        var alertas = (await preposta.GetFromJsonAsync<AlertasDto>($"/api/v1/alertas?mes={Mes}", ApiFixture.Json))!;
        alertas.Mes.ShouldBe(Mes);
        var devolvido = alertas.Devolvidos.Itens.Single(d => d.RegistroId == devolvidoId);
        devolvido.ShouldBe(new RegistroDevolvidoAlertaDto(
            devolvidoId, new ColaboradorAlertaDto(hanaId, Hana), new DateOnly(2084, 3, 12), new DateOnly(2084, 3, 13),
            TipoDocumentoAusencia.Declaracao, MotivoDevolucao));
        alertas.SemDocumento.Itens.ShouldContain(s => s.RegistroId == semDocId && s.Colaborador.Id == igorId);
        alertas.SemDocumento.Itens.ShouldNotContain(s => s.RegistroId == devolvidoId); // o devolvido só aparece uma vez
        var registroDevolvido = alertas.PendenciasSecao2.Itens.Single(p => p.Regra == RegraId.RegistroDevolvido && p.Colaborador!.Id == hanaId);
        registroDevolvido.Datas.ShouldBe([new DateOnly(2084, 3, 12), new DateOnly(2084, 3, 13)]);
        registroDevolvido.Titulo.ShouldNotContain(Hana);
        alertas.Total.ShouldBe(alertas.Devolvidos.Total + alertas.PendenciasSecao2.Total + alertas.SemDocumento.Total);
        (alertas.Devolvidos.Total, alertas.SemDocumento.Total, alertas.PendenciasSecao2.Total)
            .ShouldBe((alertas.Devolvidos.Itens.Count, alertas.SemDocumento.Itens.Count, alertas.PendenciasSecao2.Itens.Count));
        var json = await preposta.GetStringAsync($"/api/v1/alertas?mes={Mes}");
        json.ShouldNotContain("cpf", Case.Insensitive);
        json.ShouldNotContain("AV2-01"); // sem matrícula

        var vazio = (await preposta.GetFromJsonAsync<AlertasDto>("/api/v1/alertas?mes=2084-08", ApiFixture.Json))!;
        (vazio.Total, vazio.Devolvidos.Itens.Count, vazio.PendenciasSecao2.Itens.Count, vazio.SemDocumento.Itens.Count).ShouldBe((0, 0, 0, 0));

        // ---- Auditoria: só contagens; nunca nome, matrícula ou motivo ----
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Acao.Contains("/alertas") || l.Acao.Contains("atualizacao-colaboradores") || l.Acao.Contains("conferencia/colaboradores")
                        || l.Acao.Contains("ponto/importar"))
            .Select(l => new { l.Acao, l.Detalhes })
            .ToListAsync());
        logs.ShouldContain(l => l.Acao.Contains("/alertas"));
        logs.ShouldContain(l => l.Acao.Contains("atualizacao-colaboradores"));
        logs.ShouldContain(l => l.Acao.Contains("conferencia/colaboradores"));
        foreach (var log in logs)
        {
            foreach (var proibido in new[] { "AV2 Teste", "Fora Do Cadastro", "AV2-0", MotivoDevolucao })
            {
                (log.Detalhes ?? string.Empty).ShouldNotContain(proibido);
            }
        }

        // A importação guardou os não vinculados (para o GET), e o log dela só tem contagens.
        logs.ShouldContain(l => l.Acao.Contains("ponto/importar") && l.Detalhes != null && l.Detalhes.Replace(" ", string.Empty).Contains("\"semCadastro\":1"));
    }

    /// <summary>
    /// 4-H: painel e conferência por colaborador abaixo de 2 s num mês cheio (267 × 30, como novembro), com a mesma folga de
    /// rede do <c>ConferenciaApiTests</c> (2 s mais <see cref="IdasEVoltasPermitidas"/> vezes a latência medida na hora).
    /// Colaboradores fictícios já desligados, gravados direto no banco.
    /// </summary>
    [FactSkipSemBanco]
    public async Task Painel_e_conferencia_por_colaborador_num_mes_cheio_em_menos_de_2_segundos()
    {
        const int pessoas = 267;
        const string mesCheio = "2084-11";
        var mes = MesCompetencia.De(2084, 11);
        await fixture.NoBancoAsync(async db =>
        {
            var gestor = await db.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "gestor@teste.local");
            var contratoId = await db.UsuariosContratos.AsNoTracking().Where(u => u.UsuarioId == gestor.Id).Select(u => u.ContratoId).FirstAsync();
            var colaboradores = Enumerable.Range(1, pessoas).Select(i =>
            {
                var c = new Colaborador(contratoId, CpfFicticio.Gerar($"8249{i:00000}"), $"Pessoa Mes Cheio AV2 {i:000}", new DateOnly(2019, 1, 2));
                c.DefinirAdmissaoEDemissao(new DateOnly(2019, 1, 2), new DateOnly(2019, 12, 31));
                return c;
            }).ToList();
            db.Colaboradores.AddRange(colaboradores);
            var importacao = new ImportacaoPonto(contratoId, mes, mes.UltimoDia, new string('1', 64),
                new ContagensImportacaoPonto(pessoas, pessoas * 30, 0, 0, 0), gestor.Id, DateTimeOffset.UtcNow);
            db.ImportacoesPonto.Add(importacao);
            db.DiasPontoExcel.AddRange(colaboradores.SelectMany((c, i) => Enumerable.Range(1, 30).Select(d =>
            {
                var falta = (i + d) % 9 == 0;
                var dados = new DadosDiaPontoExcel(new DateOnly(2084, 11, d), null, null,
                    falta ? null : 480, falta ? null : 720, falta ? null : 780, falta ? null : 1020,
                    480, null, null, falta ? -480 : 0, null, "Observacao ficticia AV2");
                return new DiaPontoExcel(contratoId, importacao.Id, c.Id, dados, falta ? SituacaoDiaPonto.SemBatida : SituacaoDiaPonto.Trabalhado);
            })));
            db.RegistrosAusencia.AddRange(colaboradores.Where((_, i) => i % 3 == 0).Select((c, i) => new RegistroAusencia(contratoId, c.Id,
                new DadosRegistroAusencia(new DateOnly(2084, 11, 1 + i % 25), new DateOnly(2084, 11, 3 + i % 25), 1m,
                    TipoDocumentoAusencia.AtestadoMedico, false, null, null), gestor.Id, DateTimeOffset.UtcNow)));
            await db.SaveChangesAsync();
            return 0;
        });

        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        (await fiscal.GetAsync("/api/v1/painel?mes=2084-10")).StatusCode.ShouldBe(HttpStatusCode.OK); // aquece (JIT, conexões)
        (await fiscal.GetAsync("/api/v1/conferencia/colaboradores?mes=2084-10")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var latencia = await LatenciaDoBancoAsync();

        var cronometro = Stopwatch.StartNew();
        var painelResposta = await fiscal.GetAsync($"/api/v1/painel?mes={mesCheio}");
        var tempoPainel = cronometro.Elapsed;
        painelResposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        cronometro.Restart();
        var faixaResposta = await fiscal.GetAsync($"/api/v1/conferencia/colaboradores?mes={mesCheio}");
        var tempoFaixa = cronometro.Elapsed;
        faixaResposta.StatusCode.ShouldBe(HttpStatusCode.OK);

        var painel = (await painelResposta.Content.ReadFromJsonAsync<PainelMesDto>(ApiFixture.Json))!;
        var faixa = (await faixaResposta.Content.ReadFromJsonAsync<List<ConferenciaColaboradorDto>>(ApiFixture.Json))!;
        var limite = TimeSpan.FromSeconds(2) + latencia * IdasEVoltasPermitidas;
        saida.WriteLine($"Latência do banco de testes (média de 10 SELECT 1): {latencia.TotalMilliseconds:0} ms; limite: {limite.TotalMilliseconds:0} ms");
        saida.WriteLine($"GET /painel ({pessoas * 30} dias do ponto): {tempoPainel.TotalMilliseconds:0} ms");
        saida.WriteLine($"GET /conferencia/colaboradores ({faixa.Count} colaboradores): {tempoFaixa.TotalMilliseconds:0} ms");

        // O painel conta igual à faixa: cada dia da conferência entra uma vez.
        painel.Etapas.Ponto.Dias.ShouldBe(pessoas * 30);
        var doMes = faixa.Where(f => f.Colaborador.Nome.StartsWith("Pessoa Mes Cheio AV2", StringComparison.Ordinal)).ToList();
        doMes.Count.ShouldBe(pessoas);
        doMes.ShouldAllBe(f => f.Dias.Count == 30);
        painel.Etapas.Conferencia.Total.ShouldBe(faixa.Sum(f => f.Dias.Count(d => d.Resultado != ResultadoConferencia.SemOcorrencia)));
        painel.Etapas.Conferencia.Glosas.ShouldBe(faixa.Sum(f => f.Contagens.Glosas));
        tempoPainel.ShouldBeLessThan(limite);
        tempoFaixa.ShouldBeLessThan(limite);
    }

    /// <summary>A mesma folga do <c>ConferenciaApiTests</c>: as consultas da rota, a trava de senha, a auditoria e margem.</summary>
    private const int IdasEVoltasPermitidas = 15;

    private async Task<TimeSpan> LatenciaDoBancoAsync() => await fixture.NoBancoAsync(async db =>
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT 1");
            var cronometro = Stopwatch.StartNew();
            for (var i = 0; i < 10; i++)
            {
                await db.Database.ExecuteSqlRawAsync("SELECT 1");
            }

            return cronometro.Elapsed / 10;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    });
}
