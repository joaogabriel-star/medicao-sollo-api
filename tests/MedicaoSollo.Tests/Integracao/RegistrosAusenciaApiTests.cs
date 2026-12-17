using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// D35 (docs/04 seção 4, M1): registro de ausência. Colaboradores fictícios criados pela própria preposta
/// (CPFs <c>CpfFicticio.Gerar("815nn000k")</c>), datas em 2075 (o banco é compartilhado pela coleção).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RegistrosAusenciaApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/registros-ausencia";

    private static byte[] Pdf() => [.. "%PDF-1.4\n"u8.ToArray(), .. Guid.NewGuid().ToByteArray()];

    private static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Guid.NewGuid().ToByteArray()];

    private sealed record Arquivo(string Campo, string Nome, byte[] Conteudo);

    private static MultipartFormDataContent Form(object campos, params Arquivo[] arquivos)
    {
        var form = new MultipartFormDataContent();
        foreach (var p in campos.GetType().GetProperties())
        {
            switch (p.GetValue(campos))
            {
                case null:
                    break;
                case IEnumerable<Guid> ids:
                    foreach (var id in ids)
                    {
                        form.Add(new StringContent(id.ToString()), p.Name);
                    }

                    break;
                case bool b:
                    form.Add(new StringContent(b ? "true" : "false"), p.Name);
                    break;
                case var valor:
                    form.Add(new StringContent(valor.ToString()!), p.Name);
                    break;
            }
        }

        foreach (var arquivo in arquivos)
        {
            var conteudo = new ByteArrayContent(arquivo.Conteudo);
            conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(conteudo, arquivo.Campo, arquivo.Nome);
        }

        return form;
    }

    private async Task<Guid> ColaboradorAsync(HttpClient preposta, int n, int k = 1)
    {
        var cargos = (await preposta.GetFromJsonAsync<List<CargoResumoDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var resposta = await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = $"Pessoa Registro M1 {n}-{k}", cpf = CpfFicticio.Gerar($"815{n:00}000{k}"), matricula = $"RA-{n:00}{k}",
            cargoId = cargos[0].Id, admissao = "2074-01-02",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.Id;
    }

    private static object Campos(Guid colaboradorId, string inicio, string? fim = null, string fracao = "1",
        string tipo = "AtestadoMedico", bool? houve = false, Guid? substitutoId = null, string? observacao = null) =>
        new
        {
            colaboradorId, dataInicio = inicio, dataFim = fim ?? inicio, fracao, tipoDocumento = tipo,
            houveCobertura = houve, substitutoId, observacao,
        };

    private static async Task<RegistroAusenciaDto> LerAsync(HttpResponseMessage resposta) =>
        (await resposta.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!;

    [FactSkipSemBanco]
    public async Task Preposta_registra_com_documentos_e_dispensa()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var colaboradorId = await ColaboradorAsync(preposta, 1);

        var resposta = await preposta.PostAsync(Rota, Form(
            Campos(colaboradorId, "2075-01-10", "2075-01-12", observacao: "texto ficticio"),
            new Arquivo("arquivos", "atestado-ficticio-1.pdf", Pdf()),
            new Arquivo("arquivos", "atestado-ficticio-2.png", Png()),
            new Arquivo("arquivoDispensa", "email-ficticio.pdf", Pdf())));

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await resposta.Content.ReadAsStringAsync();
        json.ShouldContain("\"cobertura\":{\"houve\":false,\"dispensa\":{\"arquivoId\":");
        json.ShouldNotContain("substituto");
        json.ShouldContain("\"fracao\":1,");
        var dto = (await LerAsync(resposta));
        dto.Colaborador.Id.ShouldBe(colaboradorId);
        dto.Colaborador.Matricula.ShouldBe("RA-011");
        dto.Colaborador.Cargo.ShouldNotBeNullOrWhiteSpace();
        json.ShouldContain("\"cargo\":\""); // docs/04: só o nome, string (não o objeto { id, nome })
        json.ShouldNotContain("\"cargo\":{");
        dto.DataInicio.ShouldBe(new DateOnly(2075, 1, 10));
        dto.DataFim.ShouldBe(new DateOnly(2075, 1, 12));
        dto.TipoDocumento.ShouldBe(TipoDocumentoAusencia.AtestadoMedico);
        dto.Arquivos.Select(a => a.Nome).ShouldBe(["atestado-ficticio-1.pdf", "atestado-ficticio-2.png"], ignoreOrder: true);
        dto.Cobertura.Houve.ShouldBeFalse();
        dto.Cobertura.Dispensa.ShouldNotBeNull();
        dto.Observacao.ShouldBe("texto ficticio");
        dto.Status.ShouldBe(StatusRegistroAusencia.Registrado);
        dto.AcoesPermitidas.ShouldBe([AcaoRegistroAusencia.Editar, AcaoRegistroAusencia.Excluir]);
        dto.RegistradoPor.ShouldBe("Preposta RH (teste)");
        dto.MotivoDevolucao.ShouldBeNull();
        json.ShouldContain("\"motivoDevolucao\":null");

        // A lista do mês traz o registro; a fiscalização não edita nem exclui, mas confirma e devolve (4-E).
        (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>($"{Rota}?mes=2075-01&colaboradorId={colaboradorId}", ApiFixture.Json))!
            .Single().Id.ShouldBe(dto.Id);
        (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>($"{Rota}?mes=2075-02&colaboradorId={colaboradorId}", ApiFixture.Json))!
            .ShouldBeEmpty();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        (await fiscal.GetFromJsonAsync<List<RegistroAusenciaDto>>($"{Rota}?mes=2075-01&colaboradorId={colaboradorId}", ApiFixture.Json))!
            .Single().AcoesPermitidas.ShouldBe([AcaoRegistroAusencia.Confirmar, AcaoRegistroAusencia.Devolver]);

        // Download: preposta e fiscalização baixam; Leitura e Sollo não.
        var documento = dto.Arquivos[0].Id;
        (await preposta.GetAsync($"/api/v1/arquivos/{documento}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await preposta.GetAsync($"/api/v1/arquivos/{dto.Cobertura.Dispensa!.ArquivoId}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fiscal.GetAsync($"/api/v1/arquivos/{documento}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
        foreach (var email in new[] { "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            (await cliente.GetAsync($"/api/v1/arquivos/{documento}/download")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await cliente.GetAsync(Rota)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // O log não leva nome de arquivo nem a observação.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == dto.Id.ToString())
            .Select(l => l.Detalhes)
            .ToListAsync());
        detalhes.ShouldNotBeEmpty();
        detalhes.ShouldAllBe(d => d == null || (!d.Contains("ficticio") && !d.Contains(".pdf")));
    }

    [FactSkipSemBanco]
    public async Task Com_cobertura_traz_o_substituto()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var titular = await ColaboradorAsync(preposta, 2, 1);
        var substituto = await ColaboradorAsync(preposta, 2, 2);

        var resposta = await preposta.PostAsync(Rota, Form(
            Campos(titular, "2075-03-05", fracao: "0.5", tipo: "Comparecimento", houve: true, substitutoId: substituto),
            new Arquivo("arquivos", "declaracao-ficticia.pdf", Pdf())));

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await resposta.Content.ReadAsStringAsync();
        json.ShouldContain("\"cobertura\":{\"houve\":true,\"substituto\":{\"id\":");
        json.ShouldNotContain("dispensa");
        json.ShouldContain("\"fracao\":0.5,");
        var dto = await LerAsync(resposta);
        dto.Cobertura.Substituto!.Id.ShouldBe(substituto);
        dto.Cobertura.Substituto.Nome.ShouldBe("Pessoa Registro M1 2-2");
    }

    private static object CamposExterno(Guid colaboradorId, string dia, string? nome, string? funcao = null, Guid? substitutoId = null) =>
        new
        {
            colaboradorId, dataInicio = dia, dataFim = dia, fracao = "1", tipoDocumento = "AtestadoMedico",
            houveCobertura = true, substitutoId, substitutoNome = nome, substitutoFuncao = funcao,
        };

    [FactSkipSemBanco]
    public async Task Cobertura_por_quem_nao_esta_na_lista()
    {
        // docs/04 4-C (14/12). Dezembro de 2075, colaboradores 9-x.
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var titular = await ColaboradorAsync(preposta, 9, 1);
        var colega = await ColaboradorAsync(preposta, 9, 2);
        const string externo = "Cobertura Externa Ficticia";

        var resposta = await preposta.PostAsync(Rota, Form(CamposExterno(titular, "2075-12-02", externo, "Recepcionista")));
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await resposta.Content.ReadAsStringAsync();
        json.ShouldContain("\"cobertura\":{\"houve\":true,\"substituto\":null,\"substitutoExterno\":{\"nome\":\"Cobertura Externa Ficticia\",\"funcao\":\"Recepcionista\"},\"arquivoPonto\":null}");
        var dto = await LerAsync(resposta);
        dto.Cobertura.Substituto.ShouldBeNull();
        dto.Cobertura.SubstitutoExterno.ShouldBe(new SubstitutoExternoDto(externo, "Recepcionista"));

        // Os dois casos de 400: nenhum dos dois, e os dois juntos.
        (await preposta.PostAsync(Rota, Form(CamposExterno(titular, "2075-12-03", null)))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form(CamposExterno(titular, "2075-12-03", externo, substitutoId: colega))))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form(CamposExterno(titular, "2075-12-03", new string('n', 121)))))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // PUT para um colaborador da lista: o externo some; e de volta, sem função.
        var rota = $"{Rota}/{dto.Id}";
        var comColega = await LerAsync(await preposta.PutAsync(rota, Form(CamposExterno(titular, "2075-12-02", null, substitutoId: colega))));
        comColega.Cobertura.Substituto!.Id.ShouldBe(colega);
        comColega.Cobertura.SubstitutoExterno.ShouldBeNull();
        var deVolta = await LerAsync(await preposta.PutAsync(rota, Form(CamposExterno(titular, "2075-12-02", externo))));
        deVolta.Cobertura.SubstitutoExterno.ShouldBe(new SubstitutoExternoDto(externo, null));

        // Pacote do dia 28: o nome na prévia e no Excel, sem id e sem matrícula.
        var item = (await preposta.GetFromJsonAsync<PacoteDia28Dto>("/api/v1/pacote-dia-28?mes=2075-12", ApiFixture.Json))!
            .Itens.Single(i => i.RegistroId == dto.Id);
        item.HouveCobertura.ShouldBeTrue();
        item.SubstitutoId.ShouldBeNull();
        item.SubstitutoNome.ShouldBe(externo);

        await using (var excel = await preposta.GetStreamAsync("/api/v1/pacote-dia-28/relatorio.xlsx?mes=2075-12"))
        using (var livro = new ClosedXML.Excel.XLWorkbook(excel))
        {
            var linha = livro.Worksheet(1).RowsUsed().Single(r => r.Cell(2).GetString() == "Pessoa Registro M1 9-1");
            linha.Cell(7).GetString().ShouldBe(externo);
            linha.Cell(8).GetString().ShouldBeEmpty();
        }

        // O nome de quem cobriu nunca vai para o log.
        // (Detalhes é jsonb: o filtro de texto fica na memória.)
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == dto.Id.ToString())
            .Select(l => l.Detalhes)
            .ToListAsync());
        detalhes.Count.ShouldBeGreaterThanOrEqualTo(3); // POST e os dois PUT
        detalhes.ShouldAllBe(d => d == null || !d.Contains("Externa Ficticia"));
        detalhes.ShouldContain(d => d != null && d.Replace(" ", "").Contains("\"substitutoExterno\":true"));
    }

    /// <summary>PDF fictício com exatamente <paramref name="megabytes"/> MB (cabeçalho válido, um Guid e zeros).</summary>
    private static byte[] PdfDeMegabytes(int megabytes)
    {
        var bytes = new byte[megabytes * 1024 * 1024];
        var cabecalho = Pdf(); // "%PDF-1.4\n" + Guid: cada arquivo com conteúdo (e SHA-256) diferente
        cabecalho.CopyTo(bytes, 0);
        return bytes;
    }

    /// <summary>
    /// Pedido de 17/12: cada anexo do registro (documentos e ponto da cobertura) até 100 MB. Vários arquivos grandes na
    /// mesma requisição passam (o teto de 500 MB da requisição é do Kestrel, que o servidor de testes não aplica).
    /// Acima de 100 MB, 413 com a mensagem citando "100 MB" e nada é gravado. Colaborador 11-x, agosto de 2075.
    /// </summary>
    [FactSkipSemBanco]
    public async Task Anexos_de_ate_100_MB_passam_e_acima_dao_413()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var titular = await ColaboradorAsync(preposta, 11, 1);

        // 99 MB no documento e 99 MB no ponto da cobertura, juntos.
        var aceito = await preposta.PostAsync(Rota, Form(
            CamposPonto(titular, "2075-08-04", true, substitutoNome: "Pessoa Externa Ficticia 100MB"),
            new Arquivo("arquivos", "atestado-escaneado-ficticio.pdf", PdfDeMegabytes(99)),
            new Arquivo("arquivoPontoCobertura", "ponto-cobertura-ficticio.pdf", PdfDeMegabytes(99))));
        aceito.StatusCode.ShouldBe(HttpStatusCode.Created);
        var dto = await LerAsync(aceito);
        dto.Arquivos.ShouldHaveSingleItem();
        dto.Cobertura.ArquivoPonto.ShouldNotBeNull();
        var tamanhos = await fixture.NoBancoAsync(db => db.ArquivosImportados.AsNoTracking()
            .Where(a => a.RegistroAusenciaId == dto.Id).Select(a => a.TamanhoBytes).ToListAsync());
        tamanhos.ShouldBe([99L * 1024 * 1024, 99L * 1024 * 1024]);

        // 101 MB: 413 no documento (POST e PUT) e no ponto, com a mensagem do limite; nenhum registro ou arquivo novo.
        async Task Recusado(HttpResponseMessage resposta, string campo)
        {
            resposta.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
            var corpo = await resposta.Content.ReadAsStringAsync();
            corpo.ShouldContain("100 MB");
            corpo.ShouldContain(campo);
        }

        var antes = await fixture.NoBancoAsync(db => db.ArquivosImportados.CountAsync(a => a.ColaboradorId == titular));
        await Recusado(await preposta.PostAsync(Rota, Form(Campos(titular, "2075-08-06"),
            new Arquivo("arquivos", "grande.pdf", PdfDeMegabytes(101)))), "arquivos[0]");
        await Recusado(await preposta.PostAsync(Rota, Form(
            CamposPonto(titular, "2075-08-07", true, substitutoNome: "Pessoa Externa Ficticia 100MB"),
            new Arquivo("arquivoPontoCobertura", "grande.pdf", PdfDeMegabytes(101)))), "arquivoPontoCobertura");
        await Recusado(await preposta.PutAsync($"{Rota}/{dto.Id}", Form(
            CamposPonto(titular, "2075-08-04", true, substitutoNome: "Pessoa Externa Ficticia 100MB"),
            new Arquivo("arquivos", "grande.pdf", PdfDeMegabytes(101)))), "arquivos[0]");
        (await fixture.NoBancoAsync(db => db.ArquivosImportados.CountAsync(a => a.ColaboradorId == titular))).ShouldBe(antes);
        (await fixture.NoBancoAsync(db => db.RegistrosAusencia.CountAsync(r => r.ColaboradorId == titular))).ShouldBe(1);
    }

    private static object CamposPonto(Guid colaboradorId, string dia, bool houve, Guid? substitutoId = null,
        string? substitutoNome = null, IEnumerable<Guid>? removerArquivoIds = null) =>
        new
        {
            colaboradorId, dataInicio = dia, dataFim = dia, fracao = "1", tipoDocumento = "AtestadoMedico",
            houveCobertura = houve, substitutoId, substitutoNome, removerArquivoIds,
        };

    [FactSkipSemBanco]
    public async Task Ponto_da_cobertura()
    {
        // docs/04 4-C (14/12). Dezembro de 2075 (dias 15 a 19), colaboradores 10-x.
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var titular = await ColaboradorAsync(preposta, 10, 1);
        var colega = await ColaboradorAsync(preposta, 10, 2);

        // Com documento e ponto: o ponto não entra em "arquivos".
        var resposta = await preposta.PostAsync(Rota, Form(CamposPonto(titular, "2075-12-15", true, substitutoId: colega),
            new Arquivo("arquivos", "atestado-ficticio.pdf", Pdf()),
            new Arquivo("arquivoPontoCobertura", "ponto-cobertura-ficticio.pdf", Pdf())));
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var dto = await LerAsync(resposta);
        dto.Arquivos.Select(a => a.Nome).ShouldBe(["atestado-ficticio.pdf"]);
        var ponto = dto.Cobertura.ArquivoPonto.ShouldNotBeNull();
        ponto.Nome.ShouldBe("ponto-cobertura-ficticio.pdf");
        (await resposta.Content.ReadAsStringAsync()).ShouldContain("\"arquivoPonto\":{\"id\":");

        // Mesmo controle de acesso dos demais anexos.
        (await preposta.GetAsync($"/api/v1/arquivos/{ponto.Id}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
        using (var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local"))
        {
            (await fiscal.GetAsync($"/api/v1/arquivos/{ponto.Id}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        foreach (var email in new[] { "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            (await cliente.GetAsync($"/api/v1/arquivos/{ponto.Id}/download")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // 400: sem cobertura, dois arquivos, extensão não aceita. 413: acima de 100 MB (17/12; o teste dos 100 MB é
        // Anexos_de_ate_100_MB_passam_e_acima_dao_413).
        (await preposta.PostAsync(Rota, Form(CamposPonto(titular, "2075-12-16", false),
            new Arquivo("arquivoPontoCobertura", "p.pdf", Pdf())))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form(CamposPonto(titular, "2075-12-16", true, substitutoId: colega),
            new Arquivo("arquivoPontoCobertura", "p1.pdf", Pdf()),
            new Arquivo("arquivoPontoCobertura", "p2.pdf", Pdf())))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form(CamposPonto(titular, "2075-12-16", true, substitutoId: colega),
            new Arquivo("arquivoPontoCobertura", "p.txt", Pdf())))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var grande = PdfDeMegabytes(101);
        (await preposta.PostAsync(Rota, Form(CamposPonto(titular, "2075-12-16", true, substitutoId: colega),
            new Arquivo("arquivoPontoCobertura", "p.pdf", grande)))).StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);

        // Pacote: com o ponto, não está pendente.
        async Task<ItemPacoteDia28Dto> ItemAsync(Guid id) =>
            (await preposta.GetFromJsonAsync<PacoteDia28Dto>("/api/v1/pacote-dia-28?mes=2075-12", ApiFixture.Json))!
            .Itens.Single(i => i.RegistroId == id);
        var item = await ItemAsync(dto.Id);
        item.TemDocumento.ShouldBeTrue();
        item.PontoCoberturaPendente.ShouldBeFalse();

        // PUT com ponto novo: substitui o anterior.
        var rota = $"{Rota}/{dto.Id}";
        var trocado = await LerAsync(await preposta.PutAsync(rota, Form(CamposPonto(titular, "2075-12-15", true, substitutoId: colega),
            new Arquivo("arquivoPontoCobertura", "ponto-novo.png", Png()))));
        trocado.Cobertura.ArquivoPonto!.Nome.ShouldBe("ponto-novo.png");
        trocado.Arquivos.Count.ShouldBe(1);
        (await fixture.NoBancoAsync(db => db.ArquivosImportados.AsNoTracking().SingleAsync(a => a.Id == ponto.Id))).Excluido.ShouldBeTrue();

        // removerArquivoIds com o id do ponto: só remove; o pacote passa a marcar a pendência.
        var semPonto = await LerAsync(await preposta.PutAsync(rota, Form(CamposPonto(titular, "2075-12-15", true, substitutoId: colega,
            removerArquivoIds: [trocado.Cobertura.ArquivoPonto.Id]))));
        semPonto.Cobertura.ArquivoPonto.ShouldBeNull();
        semPonto.Arquivos.Count.ShouldBe(1);
        (await ItemAsync(dto.Id)).PontoCoberturaPendente.ShouldBeTrue();

        // Cobertura de fora, só com o ponto: o ponto não conta como documento (semDocumento, pacote).
        var externo = await LerAsync(await preposta.PostAsync(Rota, Form(
            CamposPonto(titular, "2075-12-17", true, substitutoNome: "Cobertura Ponto Ficticia"),
            new Arquivo("arquivoPontoCobertura", "ponto-externo.pdf", Pdf()))));
        externo.Cobertura.SubstitutoExterno.ShouldNotBeNull();
        externo.Cobertura.ArquivoPonto.ShouldNotBeNull();
        externo.Arquivos.ShouldBeEmpty();
        var itemExterno = await ItemAsync(externo.Id);
        itemExterno.TemDocumento.ShouldBeFalse();
        itemExterno.PontoCoberturaPendente.ShouldBeFalse();
        (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>($"{Rota}?mes=2075-12&semDocumento=true&colaboradorId={titular}",
            ApiFixture.Json))!.Select(r => r.Id).ShouldBe([externo.Id]);

        // Sem cobertura no PUT: o ponto sai junto.
        var semCobertura = await LerAsync(await preposta.PutAsync($"{Rota}/{externo.Id}",
            Form(CamposPonto(titular, "2075-12-17", false))));
        semCobertura.Cobertura.Houve.ShouldBeFalse();
        (await fixture.NoBancoAsync(db => db.ArquivosImportados.AsNoTracking().SingleAsync(a => a.Id == externo.Cobertura.ArquivoPonto!.Id)))
            .Excluido.ShouldBeTrue();

        // Log sem nome de arquivo.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == dto.Id.ToString() || l.EntidadeId == externo.Id.ToString())
            .Select(l => l.Detalhes)
            .ToListAsync());
        detalhes.ShouldAllBe(d => d == null || (!d.Contains("ponto-") && !d.Contains(".pdf") && !d.Contains(".png")));
    }

    [FactSkipSemBanco]
    public async Task Validacoes_400_422_e_sobreposicao_409()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var colaborador = await ColaboradorAsync(preposta, 3, 1);
        var outro = await ColaboradorAsync(preposta, 3, 2);

        async Task<HttpStatusCode> Post(object campos, params Arquivo[] arquivos) =>
            (await preposta.PostAsync(Rota, Form(campos, arquivos))).StatusCode;

        (await Post(Campos(colaborador, "2075-04-10", "2075-04-09"))).ShouldBe(HttpStatusCode.BadRequest);              // datas invertidas
        (await Post(Campos(colaborador, "2075-04-10", "2075-04-11", fracao: "0.5"))).ShouldBe(HttpStatusCode.BadRequest); // meio período com 2 dias
        (await Post(Campos(colaborador, "2075-04-10", fracao: "2"))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10", fracao: "0,5"))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10", houve: true))).ShouldBe(HttpStatusCode.BadRequest);                 // cobertura sem substituto
        (await Post(Campos(colaborador, "2075-04-10", houve: true, substitutoId: colaborador))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10", tipo: "Ferias"))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10", tipo: "1"))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "10/04/2075"))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10", houve: null))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10"), new Arquivo("arquivos", "x.txt", Pdf()))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10"), new Arquivo("arquivos", "x.pdf", Png()))).ShouldBe(HttpStatusCode.BadRequest);
        (await Post(Campos(colaborador, "2075-04-10", houve: true, substitutoId: outro), new Arquivo("arquivoDispensa", "e.pdf", Pdf())))
            .ShouldBe(HttpStatusCode.BadRequest); // dispensa só sem cobertura
        (await Post(Campos(colaborador, "2075-04-10"), Enumerable.Range(0, 6).Select(i => new Arquivo("arquivos", $"a{i}.pdf", Pdf())).ToArray()))
            .ShouldBe(HttpStatusCode.BadRequest); // mais de 5 documentos

        // 422: colaborador ou substituto inexistente.
        (await Post(Campos(Guid.NewGuid(), "2075-04-10"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Post(Campos(colaborador, "2075-04-10", houve: true, substitutoId: Guid.NewGuid()))).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // 409: sobreposição com outro registro do mesmo colaborador (os extremos contam).
        (await Post(Campos(colaborador, "2075-04-10", "2075-04-12"))).ShouldBe(HttpStatusCode.Created);
        var sobreposto = await preposta.PostAsync(Rota, Form(Campos(colaborador, "2075-04-12", "2075-04-13")));
        sobreposto.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await sobreposto.Content.ReadAsStringAsync()).ShouldContain("\"codigo\":\"SOBREPOSICAO\"");
        (await Post(Campos(colaborador, "2075-04-13", "2075-04-14"))).ShouldBe(HttpStatusCode.Created);
        (await Post(Campos(outro, "2075-04-12"))).ShouldBe(HttpStatusCode.Created); // outro colaborador, mesmo dia

        // Item 15 (11/12): dois meios períodos no mesmo dia somam 1 e passam; o terceiro, ou um dia inteiro, não.
        (await Post(Campos(colaborador, "2075-04-20", fracao: "0.5"))).ShouldBe(HttpStatusCode.Created);
        (await Post(Campos(colaborador, "2075-04-20", fracao: "0.5"))).ShouldBe(HttpStatusCode.Created);
        (await Post(Campos(colaborador, "2075-04-20", fracao: "0.5"))).ShouldBe(HttpStatusCode.Conflict);
        (await Post(Campos(colaborador, "2075-04-21", fracao: "0.5"))).ShouldBe(HttpStatusCode.Created);
        (await Post(Campos(colaborador, "2075-04-21"))).ShouldBe(HttpStatusCode.Conflict);

        // 422: desligado antes do fim do período.
        (await preposta.PutAsJsonAsync($"/api/v1/colaboradores/{outro}", new
        {
            nome = "Pessoa Registro M1 3-2", admissao = "2074-01-02", desligamento = "2075-05-02",
        })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Post(Campos(outro, "2075-05-01", "2075-05-03"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Post(Campos(outro, "2075-05-01", "2075-05-02"))).ShouldBe(HttpStatusCode.Created);
        (await Post(Campos(colaborador, "2075-05-20", houve: true, substitutoId: outro))).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [FactSkipSemBanco]
    public async Task Put_edita_dados_e_arquivos()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var colaborador = await ColaboradorAsync(preposta, 4, 1);
        var substituto = await ColaboradorAsync(preposta, 4, 2);
        var criado = await LerAsync(await preposta.PostAsync(Rota, Form(
            Campos(colaborador, "2075-06-10"),
            new Arquivo("arquivos", "doc-a.pdf", Pdf()),
            new Arquivo("arquivos", "doc-b.pdf", Pdf()),
            new Arquivo("arquivoDispensa", "email.pdf", Pdf()))));
        var rota = $"{Rota}/{criado.Id}";
        var docA = criado.Arquivos.Single(a => a.Nome == "doc-a.pdf").Id;
        var dispensa = criado.Cobertura.Dispensa!.ArquivoId;

        // Muda as datas e o tipo, tira um documento, acrescenta outro e tira a dispensa (item 12: pelo removerArquivoIds).
        var resposta = await preposta.PutAsync(rota, Form(
            new
            {
                dataInicio = "2075-06-11", dataFim = "2075-06-12", fracao = "1", tipoDocumento = "Declaracao",
                houveCobertura = false, removerArquivoIds = new[] { docA, dispensa },
            },
            new Arquivo("arquivos", "doc-c.png", Png())));

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = await LerAsync(resposta);
        dto.DataInicio.ShouldBe(new DateOnly(2075, 6, 11));
        dto.TipoDocumento.ShouldBe(TipoDocumentoAusencia.Declaracao);
        dto.Arquivos.Select(a => a.Nome).ShouldBe(["doc-b.pdf", "doc-c.png"], ignoreOrder: true);
        dto.Cobertura.Dispensa.ShouldBeNull();
        (await preposta.GetAsync($"/api/v1/arquivos/{docA}/download")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await preposta.GetAsync($"/api/v1/arquivos/{dispensa}/download")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Passa a ter cobertura.
        var comCobertura = await LerAsync(await preposta.PutAsync(rota, Form(new
        {
            dataInicio = "2075-06-11", dataFim = "2075-06-12", fracao = "1", tipoDocumento = "Declaracao",
            houveCobertura = true, substitutoId = substituto,
        })));
        comCobertura.Cobertura.Substituto!.Id.ShouldBe(substituto);
        comCobertura.Arquivos.Count.ShouldBe(2);

        // Erros do PUT: outro colaborador (400), arquivo de outro registro (400), 404.
        (await preposta.PutAsync(rota, Form(Campos(substituto, "2075-06-11")))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PutAsync(rota, Form(new
        {
            dataInicio = "2075-06-11", fracao = "1", tipoDocumento = "Outro", houveCobertura = false, dataFim = "2075-06-11",
            removerArquivoIds = new[] { Guid.NewGuid() },
        }))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PutAsync($"{Rota}/{Guid.NewGuid()}", Form(Campos(colaborador, "2075-06-11")))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [FactSkipSemBanco]
    public async Task Status_limita_editar_e_excluir()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var colaborador = await ColaboradorAsync(preposta, 5, 1);
        async Task<RegistroAusenciaDto> Criar(string dia) =>
            await LerAsync(await preposta.PostAsync(Rota, Form(Campos(colaborador, dia), new Arquivo("arquivos", "d.pdf", Pdf()))));
        Task DefinirStatus(Guid id, string status) =>
            fixture.NoBancoAsync(db => db.Database.ExecuteSqlAsync($"UPDATE registro_ausencia SET status = {status} WHERE id = {id}"));

        // Confirmado: nem edita nem exclui.
        var confirmado = await Criar("2075-07-01");
        await DefinirStatus(confirmado.Id, "Confirmado");
        var put = await preposta.PutAsync($"{Rota}/{confirmado.Id}", Form(Campos(colaborador, "2075-07-01")));
        put.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await put.Content.ReadAsStringAsync()).ShouldContain("\"codigo\":\"STATUS_INVALIDO\"");
        (await preposta.DeleteAsync($"{Rota}/{confirmado.Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Devolvido: não exclui; edita, e a correção o volta a Registrado (4-E, M3-b).
        var devolvido = await Criar("2075-07-02");
        await DefinirStatus(devolvido.Id, "Devolvido");
        (await preposta.DeleteAsync($"{Rota}/{devolvido.Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var corrigido = await preposta.PutAsync($"{Rota}/{devolvido.Id}", Form(Campos(colaborador, "2075-07-03")));
        corrigido.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LerAsync(corrigido)).Status.ShouldBe(StatusRegistroAusencia.Registrado);

        // Registrado: exclui; some da lista e o arquivo deixa de baixar.
        var registrado = await Criar("2075-07-10");
        (await preposta.DeleteAsync($"{Rota}/{registrado.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>($"{Rota}?colaboradorId={colaborador}", ApiFixture.Json))!
            .Select(r => r.Id).ShouldNotContain(registrado.Id);
        (await preposta.GetAsync($"/api/v1/arquivos/{registrado.Arquivos[0].Id}/download")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await preposta.DeleteAsync($"{Rota}/{registrado.Id}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // O dia excluído fica livre para outro registro.
        (await preposta.PostAsync(Rota, Form(Campos(colaborador, "2075-07-10")))).StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [FactSkipSemBanco]
    public async Task Campo_de_arquivo_desconhecido_da_400_e_nada_e_gravado()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var colaborador = await ColaboradorAsync(preposta, 7, 1);

        // O nome antigo "dispensa" e qualquer outro nome são recusados (o arquivo não pode sumir sem aviso).
        foreach (var campo in new[] { "dispensa", "anexo" })
        {
            var resposta = await preposta.PostAsync(Rota, Form(Campos(colaborador, "2075-10-01"),
                new Arquivo("arquivos", "doc.pdf", Pdf()), new Arquivo(campo, "outro.pdf", Pdf())));
            resposta.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await resposta.Content.ReadAsStringAsync()).ShouldContain(campo);
        }

        // Dois e-mails da chefia: 400 (o binder ficaria só com o primeiro).
        (await preposta.PostAsync(Rota, Form(Campos(colaborador, "2075-10-01"),
                new Arquivo("arquivoDispensa", "a.pdf", Pdf()), new Arquivo("arquivoDispensa", "b.pdf", Pdf()))))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await preposta.GetFromJsonAsync<List<RegistroAusenciaDto>>($"{Rota}?colaboradorId={colaborador}", ApiFixture.Json))!
            .ShouldBeEmpty();

        // No PUT também.
        var criado = await LerAsync(await preposta.PostAsync(Rota, Form(Campos(colaborador, "2075-10-02"))));
        (await preposta.PutAsync($"{Rota}/{criado.Id}", Form(Campos(colaborador, "2075-10-02"), new Arquivo("dispensa", "e.pdf", Pdf()))))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PutAsync($"{Rota}/{criado.Id}", Form(Campos(colaborador, "2075-10-02"), new Arquivo("arquivoDispensa", "e.pdf", Pdf()))))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Observacao_ate_mil_caracteres()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var colaborador = await ColaboradorAsync(preposta, 8, 1);

        (await preposta.PostAsync(Rota, Form(Campos(colaborador, "2075-11-03", observacao: new string('x', 1001)))))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var criado = await preposta.PostAsync(Rota, Form(Campos(colaborador, "2075-11-03", observacao: new string('x', 1000))));
        criado.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await LerAsync(criado)).Observacao!.Length.ShouldBe(1000);
    }

    [FactSkipSemBanco]
    public async Task Preposta_nao_baixa_arquivo_de_competencia()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var contratoId = await fixture.ContratoSeedIdAsync();
        var competencia = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2075-09" });
        competencia.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await competencia.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
        var envio = await fiscal.PostAsync($"/api/v1/competencias/{competenciaId}/arquivos/ponto", Form(new { }, new Arquivo("arquivo", "ponto.pdf", Pdf())));
        envio.StatusCode.ShouldBe(HttpStatusCode.Created);
        var arquivoId = (await envio.Content.ReadFromJsonAsync<ArquivoDto>(ApiFixture.Json))!.Id;

        (await fiscal.GetAsync($"/api/v1/arquivos/{arquivoId}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await preposta.GetAsync($"/api/v1/arquivos/{arquivoId}/download")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [FactSkipSemBanco]
    public async Task Permissoes_por_papel()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var colaborador = await ColaboradorAsync(preposta, 6, 1);

        (await fiscal.GetAsync(Rota)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fiscal.PostAsync(Rota, Form(Campos(colaborador, "2075-08-01")))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var doGestor = await gestor.PostAsync(Rota, Form(Campos(colaborador, "2075-08-01")));
        doGestor.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await LerAsync(doGestor)).Id;
        (await fiscal.DeleteAsync($"{Rota}/{id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.DeleteAsync($"{Rota}/{id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }
}
