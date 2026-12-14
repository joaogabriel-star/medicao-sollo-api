using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using MedicaoSollo.Api.Controllers;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Infrastructure.Pacote;
using MedicaoSollo.Tests.Pacote;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-B (M2): pacote do dia 28. Registros de maio de 2076 (nenhum outro teste usa 2076), colaboradores fictícios
/// com CPFs <c>CpfFicticio.Gerar("818nn000k")</c> e nomes "M2 Pacote". Arquivos sintéticos (<see cref="ArquivosFicticios"/>).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PacoteDia28ApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/pacote-dia-28";
    private const string Mes = "2076-05";

    private sealed record Arquivo(string Campo, string Nome, byte[] Conteudo);

    private static MultipartFormDataContent Form(Dictionary<string, string?> campos, params Arquivo[] arquivos)
    {
        var form = new MultipartFormDataContent();
        foreach (var (campo, valor) in campos.Where(c => c.Value is not null))
        {
            form.Add(new StringContent(valor!), campo);
        }

        foreach (var arquivo in arquivos)
        {
            var conteudo = new ByteArrayContent(arquivo.Conteudo);
            conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(conteudo, arquivo.Campo, arquivo.Nome);
        }

        return form;
    }

    private static async Task<Guid> ColaboradorAsync(HttpClient preposta, string nome, int k, string matricula)
    {
        var cargos = (await preposta.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var resposta = await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome, cpf = CpfFicticio.Gerar($"81801000{k}"), matricula, cargoId = cargos[0].Id, admissao = "2075-01-02",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.Id;
    }

    private static async Task<Guid> RegistrarAsync(HttpClient preposta, Guid colaboradorId, string inicio, string fim,
        string tipo, string fracao = "1", Guid? substitutoId = null, params Arquivo[] arquivos)
    {
        var resposta = await preposta.PostAsync("/api/v1/registros-ausencia", Form(new Dictionary<string, string?>
        {
            ["colaboradorId"] = colaboradorId.ToString(),
            ["dataInicio"] = inicio,
            ["dataFim"] = fim,
            ["fracao"] = fracao,
            ["tipoDocumento"] = tipo,
            ["houveCobertura"] = substitutoId is null ? "false" : "true",
            ["substitutoId"] = substitutoId?.ToString(),
        }, arquivos));
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created, await resposta.Content.ReadAsStringAsync());
        return (await resposta.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!.Id;
    }

    [FactSkipSemBanco]
    public async Task Previa_excel_e_pdf_do_mes()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var ana = await ColaboradorAsync(preposta, "Ana M2 Pacote Teste", 1, "M2P-01");
        var bruno = await ColaboradorAsync(preposta, "Bruno M2 Pacote Teste", 2, "M2P-02");
        var carla = await ColaboradorAsync(preposta, "Carla M2 Pacote Teste", 3, "M2P-03");
        var davi = await ColaboradorAsync(preposta, "Davi M2 Pacote Teste", 4, "M2P-04");

        // Maio de 2076: 01 é sexta. Dias = dias úteis dentro do mês × fração.
        // Meio de mês, cruzando um fim de semana (sexta 08 a terça 12: 3 úteis), com documentos e o e-mail da chefia
        // (que NÃO vai para o PDF).
        var r1 = await RegistrarAsync(preposta, ana, "2076-05-08", "2076-05-12", "AtestadoMedico", arquivos:
        [
            new Arquivo("arquivos", "atestado-ficticio.pdf", ArquivosFicticios.Pdf("DOC FICTICIO A1", "DOC FICTICIO A2")),
            new Arquivo("arquivos", "atestado-ficticio.png", ArquivosFicticios.Png(40, 20)),
            new Arquivo("arquivoDispensa", "email-ficticio.pdf", ArquivosFicticios.Pdf("EMAIL CHEFIA FICTICIO")),
        ]);
        // Vira o mês no início, com cobertura (em maio só a sexta 01: 1 útil).
        var r2 = await RegistrarAsync(preposta, bruno, "2076-04-29", "2076-05-02", "Comparecimento", substitutoId: davi,
            arquivos: [new Arquivo("arquivos", "comparecimento-ficticio.jpg", ArquivosFicticios.JpegCabecalho(30, 60))]);
        // Meio período numa quarta, sem documento.
        var r3 = await RegistrarAsync(preposta, carla, "2076-05-20", "2076-05-20", "Declaracao", fracao: "0.5");
        // Vira o mês no fim, sem documento (em maio, quinta 28 e sexta 29: 2 úteis).
        var r4 = await RegistrarAsync(preposta, carla, "2076-05-28", "2076-06-02", "Outro");
        // Fora: devolvido, de outro mês e excluído.
        var devolvido = await RegistrarAsync(preposta, ana, "2076-05-25", "2076-05-25", "AtestadoMedico");
        await fixture.NoBancoAsync(async db =>
        {
            var r = await db.RegistrosAusencia.SingleAsync(x => x.Id == devolvido);
            db.Entry(r).Property(x => x.Status).CurrentValue = StatusRegistroAusencia.Devolvido;
            return await db.SaveChangesAsync();
        });
        await RegistrarAsync(preposta, bruno, "2076-06-10", "2076-06-10", "AtestadoMedico");
        var excluido = await RegistrarAsync(preposta, davi, "2076-05-15", "2076-05-15", "AtestadoMedico");
        (await preposta.DeleteAsync($"/api/v1/registros-ausencia/{excluido}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // ------------------------------------------------------------------ prévia
        var respostaPrevia = await preposta.GetAsync($"{Rota}?mes={Mes}");
        respostaPrevia.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await respostaPrevia.Content.ReadAsStringAsync();
        var previa = (await respostaPrevia.Content.ReadFromJsonAsync<PacoteDia28Dto>(ApiFixture.Json))!;
        previa.Mes.ShouldBe(Mes);
        previa.PeriodoApuracao.ShouldBe(new PeriodoApuracaoDto(new DateOnly(2076, 5, 1), new DateOnly(2076, 5, 31)));
        previa.TotalRegistros.ShouldBe(4);
        previa.SemDocumento.ShouldBe(2);
        previa.Itens.Select(i => i.RegistroId).ShouldBe([r1, r2, r3, r4]);
        previa.Itens.Select(i => i.Dias).ShouldBe([3m, 1m, 0.5m, 2m]);
        previa.Itens.Select(i => i.ColaboradorNome)
            .ShouldBe(["Ana M2 Pacote Teste", "Bruno M2 Pacote Teste", "Carla M2 Pacote Teste", "Carla M2 Pacote Teste"]);
        previa.Itens.Select(i => i.SubstitutoNome).ShouldBe([null, "Davi M2 Pacote Teste", null, null]);
        previa.Itens.Select(i => i.TemDocumento).ShouldBe([true, true, false, false]);
        var item2 = previa.Itens[1];
        item2.ColaboradorId.ShouldBe(bruno);
        item2.Matricula.ShouldBe("M2P-02");
        item2.Cargo.ShouldNotBeNullOrWhiteSpace();
        item2.TipoDocumento.ShouldBe(TipoDocumentoAusencia.Comparecimento);
        item2.DataInicio.ShouldBe(new DateOnly(2076, 4, 29));
        item2.DataFim.ShouldBe(new DateOnly(2076, 5, 2));
        item2.HouveCobertura.ShouldBeTrue();
        item2.SubstitutoId.ShouldBe(davi);
        previa.Itens[0].SubstitutoId.ShouldBeNull();
        json.ShouldContain("\"tipoDocumento\":\"Comparecimento\"");
        json.ShouldContain("\"dias\":0.5");
        json.ShouldContain("\"colaboradorNome\":\"Ana M2 Pacote Teste\"");
        json.ShouldContain("\"substitutoNome\":null");

        foreach (var cliente in new[] { fiscal, gestor })
        {
            (await cliente.GetAsync($"{Rota}?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // ------------------------------------------------------------------ Excel
        var respostaExcel = await fiscal.GetAsync($"{Rota}/relatorio.xlsx?mes={Mes}");
        respostaExcel.StatusCode.ShouldBe(HttpStatusCode.OK);
        respostaExcel.Content.Headers.ContentType!.MediaType.ShouldBe(PacoteDia28Controller.TipoXlsx);
        respostaExcel.Content.Headers.ContentDisposition!.FileName!.Trim('"').ShouldBe("pacote-dia-28-2076-05-relatorio.xlsx");
        // 14/12: também filename*=UTF-8''... (o HttpClient já devolve o valor decodificado).
        respostaExcel.Content.Headers.ContentDisposition.FileNameStar.ShouldBe("pacote-dia-28-2076-05-relatorio.xlsx");
        respostaExcel.Content.Headers.GetValues("Content-Disposition").Single().ShouldContain("filename*=UTF-8''");
        respostaExcel.Headers.CacheControl!.NoStore.ShouldBeTrue();
        using (var livro = new XLWorkbook(new MemoryStream(await respostaExcel.Content.ReadAsByteArrayAsync())))
        {
            var aba = livro.Worksheet(RelatorioPacoteExcel.NomeAba);
            aba.Cell("A2").GetString().ShouldBe("Período de apuração: 01/05/2076 A 31/05/2076");
            aba.Cell("B5").GetString().ShouldBe("Ana M2 Pacote Teste");
            aba.Cell("D5").GetString().ShouldBe("Atestado médico");
            aba.Cell("E5").GetDateTime().ShouldBe(new DateTime(2076, 5, 8));
            aba.Cell("G5").IsEmpty().ShouldBeTrue();
            aba.Cell("K5").GetDouble().ShouldBe(3d);
            aba.Cell("B6").GetString().ShouldBe("Bruno M2 Pacote Teste");
            aba.Cell("G6").GetString().ShouldBe("Davi M2 Pacote Teste");
            aba.Cell("H6").GetString().ShouldBe("M2P-04");
            aba.Cell("I6").GetDateTime().ShouldBe(new DateTime(2076, 4, 29));
            aba.Cell("K6").GetDouble().ShouldBe(1d);
            aba.Cell("K7").GetDouble().ShouldBe(0.5d);
            aba.Cell("F8").GetDateTime().ShouldBe(new DateTime(2076, 6, 2));
            aba.Cell("K8").GetDouble().ShouldBe(2d);
            aba.Cell("L8").IsEmpty().ShouldBeTrue();
            aba.Row(9).IsEmpty().ShouldBeTrue();
        }

        // ------------------------------------------------------------------ PDF
        var respostaPdf = await preposta.GetAsync($"{Rota}/atestados.pdf?mes={Mes}");
        respostaPdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        respostaPdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        respostaPdf.Content.Headers.ContentDisposition!.FileName!.Trim('"').ShouldBe("pacote-dia-28-2076-05-atestados.pdf");
        respostaPdf.Content.Headers.ContentDisposition.FileNameStar.ShouldBe("pacote-dia-28-2076-05-atestados.pdf");
        respostaPdf.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var textos = ArquivosFicticios.TextosDasPaginas(await respostaPdf.Content.ReadAsByteArrayAsync());

        // Ana: rosto + 2 do PDF + 1 da imagem; Bruno: rosto + 1; Carla: dois rostos, sem documento.
        textos.Count.ShouldBe(8);
        textos[0].ShouldContain("AnaM2PacoteTeste");
        textos[1].ShouldContain("DOCFICTICIOA1");
        textos[2].ShouldContain("DOCFICTICIOA2");
        textos[4].ShouldContain("BrunoM2PacoteTeste");
        textos[6].ShouldContain("semdocumentoanexado");
        textos[7].ShouldContain("28/05/2076a02/06/2076");
        textos.ShouldAllBe(t => !t.Contains("EMAILCHEFIA")); // o e-mail da chefia não entra

        // ------------------------------------------------------------------ auditoria
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "PacoteDia28" && l.Detalhes != null)
            .ToListAsync());
        var doMes = logs.Where(l => l.Detalhes!.Contains(Mes)).ToList();
        doMes.Count.ShouldBeGreaterThanOrEqualTo(5); // 3 prévias, o Excel e o PDF
        doMes.Select(l => l.Acao).ShouldContain(a => a.EndsWith("relatorio.xlsx"));
        doMes.Select(l => l.Acao).ShouldContain(a => a.EndsWith("atestados.pdf"));
        foreach (var log in doMes)
        {
            using var detalhes = System.Text.Json.JsonDocument.Parse(log.Detalhes!);
            detalhes.RootElement.GetProperty("totalRegistros").GetInt32().ShouldBe(4);
            detalhes.RootElement.EnumerateObject().Select(p => p.Name).ShouldBe(["mes", "totalRegistros"], ignoreOrder: true);
            log.Detalhes!.ShouldNotContain("M2 Pacote");
            log.Detalhes!.ShouldNotContain("ficticio");
        }
    }

    [FactSkipSemBanco]
    public async Task Lista_sem_documento_bate_com_a_previa()
    {
        // Março de 2077 (só esta classe usa 2077).
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var eva = await ColaboradorAsync(preposta, "Eva M2 Pacote Teste", 5, "M2P-05");
        var fabio = await ColaboradorAsync(preposta, "Fabio M2 Pacote Teste", 6, "M2P-06");

        // Começa em fevereiro, sem documento: está no pacote de março, mas não na lista "pela data de início".
        var virada = await RegistrarAsync(preposta, eva, "2077-02-26", "2077-03-02", "AtestadoMedico");
        // Com documento: não conta.
        var comDocumento = await RegistrarAsync(preposta, fabio, "2077-03-10", "2077-03-10", "AtestadoMedico",
            arquivos: [new Arquivo("arquivos", "atestado-ficticio.pdf", ArquivosFicticios.Pdf("DOC FICTICIO"))]);
        // Só o e-mail da chefia: continua sem documento.
        var soDispensa = await RegistrarAsync(preposta, fabio, "2077-03-15", "2077-03-15", "AtestadoMedico",
            arquivos: [new Arquivo("arquivoDispensa", "email-ficticio.pdf", ArquivosFicticios.Pdf("EMAIL CHEFIA FICTICIO"))]);
        // Devolvido, sem documento: fora do pacote, então fora da lista também.
        var devolvido = await RegistrarAsync(preposta, eva, "2077-03-20", "2077-03-20", "AtestadoMedico");
        await fixture.NoBancoAsync(async db =>
        {
            var r = await db.RegistrosAusencia.SingleAsync(x => x.Id == devolvido);
            db.Entry(r).Property(x => x.Status).CurrentValue = StatusRegistroAusencia.Devolvido;
            return await db.SaveChangesAsync();
        });

        var previa = (await preposta.GetFromJsonAsync<PacoteDia28Dto>($"{Rota}?mes=2077-03", ApiFixture.Json))!;
        var lista = (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>(
            "/api/v1/registros-ausencia?mes=2077-03&semDocumento=true", ApiFixture.Json))!;

        previa.SemDocumento.ShouldBe(2);
        lista.Count.ShouldBe(previa.SemDocumento);
        lista.Select(r => r.Id).ShouldBe([virada, soDispensa], ignoreOrder: true);
        previa.Itens.Where(i => !i.TemDocumento).Select(i => i.RegistroId).ShouldBe([virada, soDispensa], ignoreOrder: true);

        // Sem o filtro, o mês continua sendo pela data de início (o de fevereiro não aparece; o devolvido, sim).
        var doMes = (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>(
            "/api/v1/registros-ausencia?mes=2077-03", ApiFixture.Json))!.Select(r => r.Id).ToList();
        doMes.ShouldBe([comDocumento, soDispensa, devolvido], ignoreOrder: true);
        (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>(
            "/api/v1/registros-ausencia?mes=2077-03&semDocumento=false", ApiFixture.Json))!.Count.ShouldBe(3);
    }

    [FactSkipSemBanco]
    public async Task Mes_obrigatorio_e_papeis()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        foreach (var rota in new[] { Rota, $"{Rota}/relatorio.xlsx", $"{Rota}/atestados.pdf" })
        {
            (await preposta.GetAsync(rota)).StatusCode.ShouldBe(HttpStatusCode.BadRequest, rota);
            (await preposta.GetAsync($"{rota}?mes=2076-13")).StatusCode.ShouldBe(HttpStatusCode.BadRequest, rota);
            (await preposta.GetAsync($"{rota}?mes=05/2076")).StatusCode.ShouldBe(HttpStatusCode.BadRequest, rota);

            foreach (var email in new[] { "leitura@teste.local", "sollo@teste.local" })
            {
                using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
                (await cliente.GetAsync($"{rota}?mes={Mes}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden, email);
            }
        }

        // Mês sem registros: prévia vazia, Excel só com o cabeçalho e PDF de uma página.
        var vazia = (await preposta.GetFromJsonAsync<PacoteDia28Dto>($"{Rota}?mes=2076-01", ApiFixture.Json))!;
        vazia.TotalRegistros.ShouldBe(0);
        vazia.Itens.ShouldBeEmpty();
        (await preposta.GetAsync($"{Rota}/relatorio.xlsx?mes=2076-01")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var pdf = await preposta.GetAsync($"{Rota}/atestados.pdf?mes=2076-01");
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        ArquivosFicticios.TextosDasPaginas(await pdf.Content.ReadAsByteArrayAsync()).Count.ShouldBe(1);
    }
}
