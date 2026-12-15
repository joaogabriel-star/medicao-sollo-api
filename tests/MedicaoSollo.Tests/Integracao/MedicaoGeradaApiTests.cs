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

        // Valores fictícios no último cargo (o mesmo que o ValoresCargoApiTests usa).
        var cargos = (await gestor.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var cargo = cargos.Last();
        (await gestor.PutAsJsonAsync($"/api/v1/cargos/{cargo.Id}/valores", new { valorPosto = 3100m, remuneracao = 1550m }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        const string ana = "Ana M4 Medicao Teste";
        const string bia = "Bia M4 Medicao Teste";
        var anaId = await ColaboradorAsync(preposta, cargo.Id, ana, 1, "M4-0101");
        var biaId = await ColaboradorAsync(preposta, cargo.Id, bia, 2, "M4-0102");

        // ---- Acesso ----
        (await leitura.GetAsync($"{Rota}/parametros?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"{Rota}/previa?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"{Rota}/atestados.pdf?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.GetAsync($"{Rota}/previa?mes=2081-3")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.GetAsync($"{Rota}/planilha.xlsx")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // ---- Parâmetros: padrão vazio; a preposta lê, só A F gravam ----
        var padrao = (await preposta.GetFromJsonAsync<ParametrosMedicaoDto>($"{Rota}/parametros?mes={Mes}", ApiFixture.Json))!;
        (padrao.Va, padrao.VtPorColaborador.Count).ShouldBe((0m, 0));
        (await preposta.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new { va = 46.38m, vtPorColaborador = Array.Empty<object>() }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new { va = -1m })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new { vtPorColaborador = Array.Empty<object>() }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // va ausente
        (await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new
        {
            va = 46.38m, vtPorColaborador = new[] { new { colaboradorId = anaId, vtGo = 1m }, new { colaboradorId = anaId, vtGo = 2m } },
        })).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // repetido
        (await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new
        {
            va = 46.38m, vtPorColaborador = new[] { new { colaboradorId = Guid.NewGuid(), vtGo = 1m } },
        })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var gravado = await fiscal.PutAsJsonAsync($"{Rota}/parametros?mes={Mes}", new
        {
            va = 46.38m, vtPorColaborador = new[] { new { colaboradorId = anaId, vtGo = 150m } },
        });
        gravado.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var parametros = (await preposta.GetFromJsonAsync<ParametrosMedicaoDto>($"{Rota}/parametros?mes={Mes}", ApiFixture.Json))!;
        parametros.Va.ShouldBe(46.38m);
        parametros.VtPorColaborador.ShouldBe([new VtColaboradorDto(anaId, 150m)]);

        // ---- Sem ponto: prévia com aviso, planilha bloqueada ----
        var semPonto = await PreviaAsync(fiscal);
        (semPonto.SemPonto, semPonto.PodeGerar, semPonto.DiasNoMes).ShouldBe((true, false, 31));
        semPonto.Avisos.ShouldContain(a => a.Codigo == CalculoMedicaoMes.AvisoMesSemPonto);
        var bloqueada = await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}");
        bloqueada.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(bloqueada)).ShouldBe(MedicaoGeradaController.CodigoSemPonto);
        (await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // ---- Ponto: Ana falta no dia 3; Bia trabalha. Registro da Bia no dia 5, com cobertura e o ponto de quem cobriu ----
        (await preposta.PostAsync("/api/v1/ponto/importar", FormPonto(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia(ana, "M4-0101", "03/03/2081"),
            PlanilhaPonto.Trabalhado(ana, "M4-0101", new DateOnly(2081, 3, 4)),
            PlanilhaPonto.Trabalhado(bia, "M4-0102", new DateOnly(2081, 3, 3)),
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
        var comPendentes = await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}");
        comPendentes.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodigoAsync(comPendentes)).ShouldBe(MedicaoGeradaController.CodigoConferenciaPendente);
        (await fiscal.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var forcada = await gestor.GetAsync($"{Rota}/planilha.xlsx?mes={Mes}&forcar=true");
        forcada.StatusCode.ShouldBe(HttpStatusCode.OK);

        // ---- A fiscalização confirma os dois dias ----
        foreach (var (colaboradorId, data) in new[] { (anaId, "2081-03-03"), (biaId, "2081-03-05") })
        {
            (await fiscal.PutAsJsonAsync("/api/v1/conferencia/decisao", new { colaboradorId, data, status = "Confirmado" }))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var previa = await PreviaAsync(fiscal);
        (previa.Pendentes, previa.PodeGerar).ShouldBe((0, true));
        var linhaAna = previa.Linhas.Single(l => l.ColaboradorId == anaId);
        var linhaBia = previa.Linhas.Single(l => l.ColaboradorId == biaId);
        // Ana: 1 falta (100) e VT 150; VA 46,38 × 21 úteis (março de 2081 começa num sábado).
        (linhaAna.K, linhaAna.L, linhaAna.M, linhaAna.N, linhaAna.O, linhaAna.P).ShouldBe((31m, 1m, 0m, 0m, 0m, (decimal?)3150m));
        (linhaAna.VaDia, linhaAna.VaDias, linhaAna.VaTotal, linhaAna.VtGo).ShouldBe(((decimal?)46.38m, (decimal?)21m, (decimal?)973.98m, (decimal?)150m));
        (linhaAna.Nome, linhaAna.Matricula, linhaAna.Cargo, linhaAna.ValorPosto).ShouldBe((ana, "M4-0101", cargo.Nome, (decimal?)3100m));
        // Bia: atestado coberto = falta e cobertura no mesmo dia, sem glosa.
        (linhaBia.L, linhaBia.O, linhaBia.P, linhaBia.VtGo).ShouldBe((1m, 1m, (decimal?)3100m, (decimal?)null));
        previa.Avisos.ShouldNotContain(a => a.ColaboradorId == anaId || a.ColaboradorId == biaId);
        previa.Avisos.ShouldAllBe(a => !a.Mensagem.Contains(ana) && !a.Mensagem.Contains(bia));

        var json = await (await fiscal.GetAsync($"{Rota}/previa?mes={Mes}")).Content.ReadAsStringAsync();
        json.ShouldContain("\"k\":31");
        json.ShouldContain("\"podeGerar\":true");
        json.ShouldNotContain("remuneracao", Case.Insensitive); // só valores do cargo; nada de salário na prévia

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

        // Cada geração fica registrada (quem, quando, hash); a forçada com os pendentes.
        var geracoes = await fixture.NoBancoAsync(db => db.GeracoesMedicao.AsNoTracking()
            .Where(g => g.Mes == new DateOnly(2081, 3, 1)).OrderByDescending(g => g.Forcada).ToListAsync());
        geracoes.Select(g => (g.Forcada, g.Pendentes)).ShouldBe([(true, 2), (false, 0)]);
        geracoes[1].Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(bytes)));
        geracoes[1].Linhas.ShouldBe(previa.Linhas.Count);

        // ---- PDF final: só Confirmado; a Bia ainda está Registrado ----
        using (var vazio = PdfDocument.Open(await (await fiscal.GetAsync($"{Rota}/atestados.pdf?mes={Mes}")).Content.ReadAsByteArrayAsync()))
        {
            vazio.NumberOfPages.ShouldBe(1); // "nenhum registro"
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
        }

        logs.OfType<string>().ShouldContain(l => l.Replace(" ", string.Empty).Contains("\"forcada\":true"));
        logs.OfType<string>().ShouldContain(l => l.Replace(" ", string.Empty).Contains("\"vts\":1"));
    }
}
