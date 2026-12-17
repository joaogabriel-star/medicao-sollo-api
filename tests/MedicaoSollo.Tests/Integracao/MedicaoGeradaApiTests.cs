using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using MedicaoSollo.Api.Controllers;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Medicao;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using MedicaoSollo.Tests.Pacote;
using Microsoft.EntityFrameworkCore;
using UglyToad.PdfPig;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-F (M4): parâmetros do mês, prévia, planilha (bloqueio, Admin forçando, registro da geração) e PDF final.
/// Mês 2081-03 (31 dias), CPFs <c>CpfFicticio.Gerar("822nn000k")</c>. Valores do cargo fictícios (3.100 = 100 por dia).
/// O banco é compartilhado: a prévia traz também colaboradores ativos de outros testes, então as conferências filtram
/// pelos ids criados aqui.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class MedicaoGeradaApiTests(ApiFixture fixture)
{
    private const string Mes = "2081-03";
    private const string Rota = "/api/v1/medicao";

    private static MultipartFormDataContent FormPonto(byte[] xlsx)
    {
        var arquivo = new ByteArrayContent(xlsx);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { arquivo, "arquivo", "ponto.xlsx" }, { new StringContent(Mes), "mes" } };
    }

    private static async Task<Guid> ColaboradorAsync(HttpClient preposta, Guid cargoId, string nome, int n, string matricula)
    {
        var resposta = await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome, cpf = CpfFicticio.Gerar($"822{n:00}0001"), matricula, cargoId, admissao = "2080-01-02",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.Id;
    }

    private static async Task<MedicaoPreviaDto> PreviaAsync(HttpClient cliente)
    {
        var resposta = await cliente.GetAsync($"{Rota}/previa?mes={Mes}");
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<MedicaoPreviaDto>(ApiFixture.Json))!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage resposta)
    {
        var problema = await resposta.Content.ReadFromJsonAsync<Dictionary<string, object>>(ApiFixture.Json);
        return problema!.TryGetValue("codigo", out var codigo) ? codigo.ToString() : null;
    }

    [FactSkipSemBanco]
    public async Task Parametros_previa_planilha_e_pdf_final()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        // Valores fictícios no último cargo (o mesmo que o ValoresCargoApiTests usa), com o VA por dia (4-H).
        var cargos = (await gestor.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var cargo = cargos.Last();
        (await gestor.PutAsJsonAsync($"/api/v1/cargos/{cargo.Id}/valores", new { valorPosto = 3100m, remuneracao = 1550m, vaDia = 46.38m }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        const string ana = "Ana M4 Medicao Teste";
        const string bia = "Bia M4 Medicao Teste";
        var anaId = await ColaboradorAsync(preposta, cargo.Id, ana, 1, "M4-0101");
        var biaId = await ColaboradorAsync(preposta, cargo.Id, bia, 2, "M4-0102");

        // 4-H: o VT vem do cadastro (Ana optante, R$ 150 fictícios; Bia não optante).
        (await preposta.PutAsJsonAsync($"/api/v1/colaboradores/{anaId}", new
        {
            nome = ana, matricula = "M4-0101", cargoId = cargo.Id, admissao = "2080-01-02", optanteVt = true, vtGo = 150m,
        })).StatusCode.ShouldBe(HttpStatusCode.OK);

        // ---- Acesso ----
        (await leitura.GetAsync($"{Rota}/parametros?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"{Rota}/previa?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"{Rota}/atestados.pdf?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.GetAsync($"{Rota}/previa?mes=2081-3")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.GetAsync($"{Rota}/planilha.xlsx")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // ---- Parâmetros (OBSOLETOS desde a 4-H): continuam respondendo, com Deprecation, e não entram na medição ----
        var obsoleto = await preposta.GetAsync($"{Rota}/parametros?mes={Mes}");
        obsoleto.Headers.GetValues("Deprecation").ShouldBe(["true"]);
        var padrao = (await obsoleto.Content.ReadFromJsonAsync<ParametrosMedicaoDto>(ApiFixture.Json))!;
        (padrao.Va, padrao.VtPorColaborador.Count).ShouldBe(((decimal?)null, 0));
        (await leitura.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new { va = 46.38m })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new { va = (decimal?)null, vtPorColaborador = Array.Empty<object>() }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await preposta.GetFromJsonAsync<ParametrosMedicaoDto>($"{Rota}/parametros?mes={Mes}", ApiFixture.Json))!.Va.ShouldBeNull();
        (await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new { va = -1m })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new
        {
            va = 46.38m, vtPorColaborador = new[] { new { colaboradorId = anaId, vtGo = 1m }, new { colaboradorId = anaId, vtGo = 2m } },
        })).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // repetido
        (await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new
        {
            va = 46.38m, vtPorColaborador = new[] { new { colaboradorId = Guid.NewGuid(), vtGo = 1m } },
        })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        // Valores DIFERENTES dos do cargo e do cadastro: a medição abaixo mostra que eles não são usados.
        var gravado = await preposta.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new
        {
            va = 99m, vtPorColaborador = new[] { new { colaboradorId = anaId, vtGo = 999m }, new { colaboradorId = biaId, vtGo = 888m } },
        });
        gravado.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var parametros = (await preposta.GetFromJsonAsync<ParametrosMedicaoDto>($"{Rota}/parametros?mes={Mes}", ApiFixture.Json))!;
        parametros.Va.ShouldBe(99m);
        parametros.VtPorColaborador.Count.ShouldBe(2);

        // ---- Sem ponto: prévia com aviso, planilha bloqueada ----
        var semPonto = await PreviaAsync(fiscal);
        (semPonto.SemPonto, semPonto.PodeGerar, semPonto.DiasNoMes).ShouldBe((true, false, 31));
        semPonto.Avisos.ShouldContain(a => a.Codigo == CalculoMedicaoMes.AvisoMesSemPonto);
        var bloqueada = await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}");
        bloqueada.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(bloqueada)).ShouldBe(MedicaoGeradaController.CodigoSemPonto);
        (await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // ---- Ponto: Ana falta no dia 3; Bia trabalha e sai 1h10 mais cedo (saldo −01:10 = M 1, N 10). Registro da Bia
        // no dia 5, com cobertura e o ponto de quem cobriu ----
        (await preposta.PostAsync("/api/v1/ponto/importar", FormPonto(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia(ana, "M4-0101", "03/03/2081"),
            PlanilhaPonto.Trabalhado(ana, "M4-0101", new DateOnly(2081, 3, 4)),
            PlanilhaPonto.Dia(bia, "M4-0102", "03/03/2081", e1: "08:00", s1: "12:00", e2: "13:00", s2: "15:50",
                carga: "08:00", normais: "06:50", saldo: "-01:10", totalExtra: "00:00"),
        ])))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var pontoCobertura = new ByteArrayContent(ArquivosFicticios.Pdf("PONTO FICTICIO M4"));
        pontoCobertura.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var registroResposta = await preposta.PostAsync("/api/v1/registros-ausencia", new MultipartFormDataContent
        {
            { new StringContent(biaId.ToString()), "colaboradorId" },
            { new StringContent("2081-03-05"), "dataInicio" },
            { new StringContent("2081-03-05"), "dataFim" },
            { new StringContent("1"), "fracao" },
            { new StringContent("AtestadoMedico"), "tipoDocumento" },
            { new StringContent("true"), "houveCobertura" },
            { new StringContent("Pessoa Externa Ficticia M4"), "substitutoNome" },
            { pontoCobertura, "arquivoPontoCobertura", "ponto-cobertura-ficticio.pdf" },
        });
        registroResposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var registroBia = (await registroResposta.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!;

        // ---- Dois dias pendentes: só o Admin gera, forçando ----
        var pendente = await PreviaAsync(fiscal);
        (pendente.SemPonto, pendente.Pendentes, pendente.PodeGerar).ShouldBe((false, 2, false));
        pendente.Avisos[0].Codigo.ShouldBe(CalculoMedicaoMes.AvisoDiasPendentes);
        pendente.Avisos[0].Mensagem.ShouldStartWith("Faltam 2 dias para decidir");
        var comPendentes = await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}");
        comPendentes.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(comPendentes)).ShouldBe(MedicaoGeradaController.CodigoConferenciaPendente);
        (await comPendentes.Content.ReadAsStringAsync()).Replace(" ", string.Empty).ShouldContain("\"pendentes\":2");
        const string motivo = "Motivo ficticio de teste M4";
        (await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true&motivo={Uri.EscapeDataString(motivo)}"))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await gestor.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await gestor.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true&motivo=curto")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var forcada = await gestor.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true&motivo={Uri.EscapeDataString(motivo)}");
        forcada.StatusCode.ShouldBe(HttpStatusCode.OK);

        // ---- A fiscalização confirma os dois dias ----
        foreach (var (colaboradorId, data) in new[] { (anaId, "2081-03-03"), (biaId, "2081-03-05") })
        {
            (await fiscal.PutAsJsonAsync("/api/v1/conferencia/decisao", new { colaboradorId, data, status = "Confirmado" }))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var previa = await PreviaAsync(fiscal);
        (previa.Pendentes, previa.PodeGerar).ShouldBe((0, true));
        var postoAna = previa.Postos.Single(l => l.Colaborador.Id == anaId);
        var postoBia = previa.Postos.Single(l => l.Colaborador.Id == biaId);
        // Ana: 1 falta (100) e o VT 150 do CADASTRO somado uma vez (não o 999 dos parâmetros obsoletos).
        (postoAna.K, postoAna.L, postoAna.M, postoAna.N, postoAna.O, postoAna.P).ShouldBe((31m, 1m, 0m, 0m, 0m, (decimal?)3150m));
        postoAna.Colaborador.ShouldBe(new ColaboradorPostoDto(anaId, ana, "M4-0101", cargo.Nome));
        // Bia: atestado coberto = falta e cobertura no mesmo dia, sem glosa; o saldo −01:10 NÃO entra em M e N
        // (correção de 15/12: a Sollo não desconta atraso), então P = 3.100 cheio (não optante: o 888 dos parâmetros não entra).
        (postoBia.L, postoBia.M, postoBia.N, postoBia.O, postoBia.P).ShouldBe((1m, 0m, 0m, 1m, (decimal?)3100m));
        previa.Totais.P.ShouldNotBeNull();
        (previa.Totais.M, previa.Totais.N).ShouldBe((0m, 0m));
        previa.Avisos.ShouldNotContain(a => a.ColaboradorId == anaId || a.ColaboradorId == biaId);
        previa.Avisos.ShouldNotContain(a => a.Codigo == CalculoMedicaoMes.AvisoDiasPendentes);
        previa.Avisos.ShouldAllBe(a => !a.Mensagem.Contains(ana) && !a.Mensagem.Contains(bia));

        var json = await (await fiscal.GetAsync($"{Rota}/previa?mes={Mes}")).Content.ReadAsStringAsync();
        json.ShouldContain("\"postos\":[");
        json.ShouldContain("\"k\":31");
        json.ShouldContain("\"podeGerar\":true");
        json.ShouldNotContain("remuneracao", Case.Insensitive); // nada de salário na prévia
        json.ShouldNotContain("valorPosto", Case.Insensitive); // nem o valor do posto (E)

        // VA e VT: só no Excel (VA 46,38 × 21 úteis; março de 2081 começa num sábado).

        // ---- Planilha liberada (fiscalização) ----
        var planilha = await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}");
        planilha.StatusCode.ShouldBe(HttpStatusCode.OK);
        planilha.Content.Headers.ContentType!.MediaType.ShouldBe(PacoteDia28Controller.TipoXlsx);
        planilha.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe($"medicao-{Mes}.xlsx");
        planilha.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var bytes = await planilha.Content.ReadAsByteArrayAsync();
        var lida = LeitorPlanilha.Ler(new MemoryStream(bytes), MesCompetencia.De(2081, 3));
        lida.Sucesso.ShouldBeTrue();
        var anaNaPlanilha = lida.Linhas.Single(l => l.Nome == ana);
        (anaNaPlanilha.FaltaDias, anaNaPlanilha.Calculados.TotalPosto, anaNaPlanilha.Calculados.ValorVtGo)
            .ShouldBe(((decimal?)1m, (decimal?)3150m, (decimal?)150m));
        (anaNaPlanilha.Calculados.ValorVaDia, anaNaPlanilha.Calculados.DiasVa, anaNaPlanilha.Calculados.TotalVa)
            .ShouldBe(((decimal?)46.38m, (decimal?)21m, (decimal?)973.98m));
        var biaNaPlanilha = lida.Linhas.Single(l => l.Nome == bia);
        (biaNaPlanilha.FaltaHoras, biaNaPlanilha.FaltaMinutos, biaNaPlanilha.Calculados.TotalPosto)
            .ShouldBe(((decimal?)0m, (decimal?)0m, (decimal?)3100m));

        // Cada geração fica registrada (quem, quando, hash); a forçada com os pendentes e o motivo.
        var geracoes = await fixture.NoBancoAsync(db => db.GeracoesMedicao.AsNoTracking()
            .Where(g => g.Mes == new DateOnly(2081, 3, 1)).OrderByDescending(g => g.Forcada).ToListAsync());
        geracoes.Select(g => (g.Forcada, g.Pendentes, g.Motivo)).ShouldBe([(true, 2, motivo), (false, 0, (string?)null)]);
        geracoes[1].Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(bytes)));
        geracoes[1].Linhas.ShouldBe(previa.Postos.Count);

        // 4-H: a geração grava o VA (do cargo) e o VT (do cadastro) que usou.
        var usadoAna = geracoes[1].ValoresUsados.Single(v => v.ColaboradorId == anaId);
        (usadoAna.VaDia, usadoAna.DiasVa, usadoAna.VtGo).ShouldBe(((decimal?)46.38m, (decimal?)21m, (decimal?)150m));
        var usadoBia = geracoes[1].ValoresUsados.Single(v => v.ColaboradorId == biaId);
        (usadoBia.VaDia, usadoBia.VtGo).ShouldBe(((decimal?)46.38m, (decimal?)null));
        geracoes[1].ValoresUsados.Count.ShouldBe(previa.Postos.Count);

        // ---- PDF final: só Confirmado; a Bia ainda está Registrado ----
        using (var vazio = PdfDocument.Open(await (await fiscal.GetAsync($"{Rota}/atestados.pdf?mes={Mes}")).Content.ReadAsByteArrayAsync()))
        {
            vazio.NumberOfPages.ShouldBe(1); // "nenhum registro"
        }

        // ---- 4-H: PDF dos pontos das coberturas (A F; Registrado já entra): rosto e o ponto de quem cobriu ----
        (await preposta.GetAsync($"{Rota}/pontos-cobertura.pdf?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await leitura.GetAsync($"{Rota}/pontos-cobertura.pdf?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.GetAsync($"{Rota}/pontos-cobertura.pdf?mes=2081-3")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var pontos = await gestor.GetAsync($"{Rota}/pontos-cobertura.pdf?mes={Mes}");
        pontos.StatusCode.ShouldBe(HttpStatusCode.OK);
        pontos.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        pontos.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe($"medicao-{Mes}-pontos-cobertura.pdf");
        pontos.Headers.CacheControl!.NoStore.ShouldBeTrue();
        using (var documento = PdfDocument.Open(await pontos.Content.ReadAsByteArrayAsync()))
        {
            documento.NumberOfPages.ShouldBe(2); // rosto da cobertura e o ponto
            var rosto = ArquivosFicticios.TextoSemEspaco(documento.GetPage(1));
            rosto.ShouldContain("Pontodacobertura");
            rosto.ShouldContain("PessoaExternaFicticiaM4"); // quem cobriu
            rosto.ShouldNotContain("semdocumento", Case.Insensitive);
            ArquivosFicticios.TextoSemEspaco(documento.GetPage(2)).ShouldContain("PONTOFICTICIOM4");
        }

        using (var vazioPontos = PdfDocument.Open(await (await fiscal.GetAsync($"{Rota}/pontos-cobertura.pdf?mes=2081-04")).Content.ReadAsByteArrayAsync()))
        {
            vazioPontos.NumberOfPages.ShouldBe(1); // "nenhum ponto de cobertura"
        }

        (await fiscal.PostAsync($"/api/v1/registros-ausencia/{registroBia.Id}/confirmar", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var pdf = await fiscal.GetAsync($"{Rota}/atestados.pdf?mes={Mes}");
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        pdf.Content.Headers.ContentDisposition!.FileNameStar.ShouldBe($"medicao-{Mes}-atestados.pdf");
        pdf.Headers.CacheControl!.NoStore.ShouldBeTrue();
        using (var documento = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync()))
        {
            documento.NumberOfPages.ShouldBe(3); // rosto, separador e o ponto de quem cobriu
        }

        // ---- Auditoria: só contagens, mês e hash; nunca nome, matrícula ou valor de VT ----
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "GeracaoMedicao" || l.Entidade == "ParametrosMedicaoMes" || l.Acao.Contains("medicao/previa"))
            .Select(l => l.Detalhes)
            .ToListAsync());
        logs.ShouldNotBeEmpty();
        foreach (var log in logs.OfType<string>())
        {
            log.ShouldNotContain("M4 Medicao");
            log.ShouldNotContain("M4-01");
            log.ShouldNotContain("Externa");
            log.ShouldNotContain("Motivo ficticio");
        }

        logs.OfType<string>().ShouldContain(l => l.Replace(" ", string.Empty).Contains("\"forcada\":true"));
        logs.OfType<string>().ShouldContain(l => l.Replace(" ", string.Empty).Contains($"\"motivoTamanho\":{motivo.Length}"));
        logs.OfType<string>().ShouldContain(l => l.Replace(" ", string.Empty).Contains("\"vts\":2"));
        logs.OfType<string>().ShouldContain(l => l.Replace(" ", string.Empty).Contains("\"arquivo\":\"pontos-cobertura.pdf\""));
    }
}
