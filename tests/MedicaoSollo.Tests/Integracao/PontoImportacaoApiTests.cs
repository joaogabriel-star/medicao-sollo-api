using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-D (M3-a): <c>POST /ponto/importar</c>. Excel sintético gerado no teste (<see cref="PlanilhaPonto"/>),
/// colaboradores fictícios com CPFs <c>CpfFicticio.Gerar("820nn000k")</c>, meses de 2078 (o banco é compartilhado).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PontoImportacaoApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/ponto/importar";

    private static MultipartFormDataContent Form(byte[]? xlsx, string? mes, string nomeArquivo = "ponto.xlsx")
    {
        var form = new MultipartFormDataContent();
        if (xlsx is not null)
        {
            var arquivo = new ByteArrayContent(xlsx);
            arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(arquivo, "arquivo", nomeArquivo);
        }

        if (mes is not null)
        {
            form.Add(new StringContent(mes), "mes");
        }

        return form;
    }

    private static async Task<Guid> ColaboradorAsync(HttpClient preposta, string nome, int n, int k, string matricula)
    {
        var cargos = (await preposta.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var resposta = await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome, cpf = CpfFicticio.Gerar($"820{n:00}000{k}"), matricula, cargoId = cargos[0].Id, admissao = "2077-01-04",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.Id;
    }

    private static DateOnly D(int mes, int dia) => new(2078, mes, dia);

    [FactSkipSemBanco]
    public async Task Importa_vincula_rejeita_e_nao_loga_dados_pessoais()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var ana = await ColaboradorAsync(preposta, "Ana M3A Ponto Teste", 1, 1, "8201001");
        var bia = await ColaboradorAsync(preposta, "Bia M3A Ponto Teste", 1, 2, "M3A-0102");
        var caio = await ColaboradorAsync(preposta, "Caio M3A Ponto Teste", 1, 3, "M3A-0103");

        var xlsx = PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado("Ana M3A Ponto Teste", 8201001, D(3, 2)),               // 2: matrícula em número
            PlanilhaPonto.Trabalhado("Bia M3A Ponto Teste", "M3A-0102", D(3, 2)),            // 3: matrícula em texto
            PlanilhaPonto.Dia("Bia M3A Ponto Teste", "M3A-0102", "03/03/2078", e1: "08:02"), // 4: só a entrada
            [],                                                                                // 5: em branco
            PlanilhaPonto.Titulos.Cast<object?>().ToArray(),                                  // 6: cabeçalho repetido
            PlanilhaPonto.Dia("Caio M3A Ponto Teste", "XX-999", "02/03/2078",                 // 7: vinculado pelo nome
                carga: "Ocorrencia Ficticia M3A", obs: "Texto ficticio da observacao M3A"),
            PlanilhaPonto.Trabalhado("Fora M3A Ponto Teste", "M3A-9999", D(3, 2)),           // 8: não vinculado
            PlanilhaPonto.Trabalhado("Ana M3A Ponto Teste", 8201001, D(4, 1)),               // 9: fora do mês
            PlanilhaPonto.Trabalhado("Ana M3A Ponto Teste", 8201001, D(3, 2)),               // 10: repetido
        ]);

        var resposta = await preposta.PostAsync(Rota, Form(xlsx, "2078-03"));

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await resposta.Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;
        dto.Mes.ShouldBe("2078-03");
        dto.DataCorte.ShouldBe(D(3, 3));
        dto.Colaboradores.ShouldBe(3);
        dto.Dias.ShouldBe(4);
        dto.NaoVinculados.ShouldBe([new NaoVinculadoPontoDto("M3A-9999", "Fora M3A Ponto Teste")]);
        dto.Rejeitadas.ShouldBe(
        [
            new LinhaRejeitadaDto(9, MotivosRejeicaoPonto.DataForaDoMes),
            new LinhaRejeitadaDto(10, MotivosRejeicaoPonto.DiaRepetido),
        ]);
        // 4-D bis: a observação sem tradução também é não reconhecida.
        dto.OcorrenciasNaoReconhecidas.ShouldBe(
            [new TextoQuantidadeDto("Ocorrencia Ficticia M3A", 1), new TextoQuantidadeDto("Texto ficticio da observacao M3A", 1)]);

        // Gravado como veio: horas em minutos, textos brutos.
        var dias = await fixture.NoBancoAsync(db => db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ColaboradorId == ana || d.ColaboradorId == bia || d.ColaboradorId == caio)
            .OrderBy(d => d.Data).ToListAsync());
        dias.Count.ShouldBe(4);
        dias.ShouldAllBe(d => d.ImportacaoId == dto.ImportacaoId);
        var doCaio = dias.Single(d => d.ColaboradorId == caio);
        doCaio.CargaTexto.ShouldBe("Ocorrencia Ficticia M3A");
        doCaio.CargaMinutos.ShouldBeNull();
        doCaio.Observacao.ShouldBe("Texto ficticio da observacao M3A");
        var soEntrada = dias.Single(d => d.ColaboradorId == bia && d.Data == D(3, 3));
        soEntrada.Entrada1.ShouldBe(482);
        soEntrada.Saida1.ShouldBeNull();

        // O histórico guarda só hash e contagens.
        var importacao = await fixture.NoBancoAsync(db => db.ImportacoesPonto.AsNoTracking().SingleAsync(i => i.Id == dto.ImportacaoId));
        (importacao.Colaboradores, importacao.Dias, importacao.NaoVinculados, importacao.Rejeitadas).ShouldBe((3, 4, 1, 2));
        importacao.Sha256.Length.ShouldBe(64);

        // Log: só { mes, colaboradores, dias }; nunca nome, matrícula ou observação.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == dto.ImportacaoId.ToString())
            .Select(l => l.Detalhes)
            .ToListAsync());
        var log = detalhes.ShouldHaveSingleItem().ShouldNotBeNull().Replace(" ", string.Empty);
        log.ShouldContain("\"mes\":\"2078-03\"");
        log.ShouldContain("\"colaboradores\":3");
        log.ShouldContain("\"dias\":4");
        foreach (var proibido in new[] { "M3APonto", "8201001", "M3A-0102", "M3A-9999", "Ocorrencia", "observacao" })
        {
            log.ShouldNotContain(proibido);
        }
    }

    [FactSkipSemBanco]
    public async Task Reimportacao_substitui_so_os_colaboradores_presentes()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var dani = await ColaboradorAsync(preposta, "Dani M3A Ponto Teste", 2, 1, "M3A-0201");
        var edu = await ColaboradorAsync(preposta, "Edu M3A Ponto Teste", 2, 2, "M3A-0202");

        var primeira = await preposta.PostAsync(Rota, Form(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado("Dani M3A Ponto Teste", "M3A-0201", D(4, 2)),
            PlanilhaPonto.Trabalhado("Dani M3A Ponto Teste", "M3A-0201", D(4, 3)),
            PlanilhaPonto.Trabalhado("Edu M3A Ponto Teste", "M3A-0202", D(4, 2)),
            PlanilhaPonto.Trabalhado("Edu M3A Ponto Teste", "M3A-0202", D(4, 3)),
        ]), "2078-04"));
        primeira.StatusCode.ShouldBe(HttpStatusCode.OK);

        // De novo o mesmo mês, só com a Dani: os dias dela são trocados; os do Edu ficam.
        var segunda = await preposta.PostAsync(Rota, Form(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado("Dani M3A Ponto Teste", "M3A-0201", D(4, 4)),
        ]), "2078-04"));
        segunda.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await segunda.Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;

        var dias = await fixture.NoBancoAsync(db => db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ColaboradorId == dani || d.ColaboradorId == edu)
            .Select(d => new { d.ColaboradorId, d.Data, d.ImportacaoId })
            .ToListAsync());
        dias.Where(d => d.ColaboradorId == dani).Select(d => d.Data).ShouldBe([D(4, 4)]);
        dias.Where(d => d.ColaboradorId == dani).ShouldAllBe(d => d.ImportacaoId == dto.ImportacaoId);
        dias.Where(d => d.ColaboradorId == edu).Select(d => d.Data).OrderBy(d => d).ShouldBe([D(4, 2), D(4, 3)]);
        dias.Where(d => d.ColaboradorId == edu).ShouldAllBe(d => d.ImportacaoId != dto.ImportacaoId);
    }

    [FactSkipSemBanco]
    public async Task Formas_do_arquivo_real_27_colunas_asterisco_vazios_e_matricula_curta()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var lia = await ColaboradorAsync(preposta, "Lia M3A Bis Teste", 5, 1, "1");
        var mel = await ColaboradorAsync(preposta, "Mel M3A Bis Teste", 5, 2, "8205002000");

        var xlsx = PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Lia M3A Bis Teste", 1, "02/11/2078", e1: "08:00*", s1: "12:00", e2: "13:00", s2: "17:00",
                e3: "''", s3: "''", origem: "Editado", jornada: "MCID - COMPENSAÇÃO"),
            PlanilhaPonto.Dia("Lia M3A Bis Teste", 1, "03/11/2078", e1: "''", s1: "''", e2: "''", s2: "''", e3: "''", s3: "''",
                carga: "''", normais: "''", saldo: "''", totalExtra: "''", obs: "''"),
            PlanilhaPonto.Dia("Desconhecido M3A Bis", 1, "02/11/2078"),          // "1" não vincula sozinho
            PlanilhaPonto.Dia("Mel M3A Bis Teste", 8205002000L, "02/11/2078",
                e1: "08:00", s1: "12:00", e2: "13:00", s2: "17:00", e3: "18:00", s3: "19:00"),
        ]);

        var resposta = await preposta.PostAsync(Rota, Form(xlsx, "2078-11"));

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await resposta.Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;
        (dto.Colaboradores, dto.Dias).ShouldBe((2, 3));
        dto.Rejeitadas.ShouldBeEmpty();
        dto.NaoVinculados.ShouldBe([new NaoVinculadoPontoDto("1", "Desconhecido M3A Bis")]);

        var dias = await fixture.NoBancoAsync(db => db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ColaboradorId == lia || d.ColaboradorId == mel)
            .OrderBy(d => d.ColaboradorId == mel).ThenBy(d => d.Data).ToListAsync());
        var (editado, vazio, comTerceiroPar) = (dias[0], dias[1], dias[2]);
        (editado.ColaboradorId, editado.Entrada1, editado.BatidaEditada).ShouldBe((lia, (int?)480, true));
        editado.Jornada.ShouldBe("MCID - COMPENSAÇÃO");
        (vazio.Entrada1, vazio.CargaMinutos, vazio.CargaTexto, vazio.Observacao, vazio.BatidaEditada)
            .ShouldBe(((int?)null, (int?)null, (string?)null, (string?)null, false));
        vazio.Jornada.ShouldBe(PlanilhaPonto.JornadaPadrao);
        (comTerceiroPar.ColaboradorId, comTerceiroPar.Entrada3, comTerceiroPar.Saida3).ShouldBe((mel, (int?)1080, (int?)1140));

        // O dia sai com a marca de batida editada.
        var dto2 = (await preposta.GetFromJsonAsync<List<DiaPontoExcelDto>>($"/api/v1/ponto?mes=2078-11&colaboradorId={lia}", ApiFixture.Json))!;
        dto2.Select(d => d.BatidaEditada).ShouldBe([true, false]);
        dto2.ShouldAllBe(d => d.Entrada3 == null && d.Saida3 == null); // '' = vazio

        // O terceiro par sai como "HH:mm" (4-D bis, item 12).
        var daMel = (await preposta.GetFromJsonAsync<List<DiaPontoExcelDto>>($"/api/v1/ponto?mes=2078-11&colaboradorId={mel}", ApiFixture.Json))!;
        (daMel.ShouldHaveSingleItem().Entrada3, daMel[0].Saida3).ShouldBe(("18:00", "19:00"));
    }

    [FactSkipSemBanco]
    public async Task Erros_400_e_quem_pode_importar()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var valido = PlanilhaPonto.Gerar([PlanilhaPonto.Trabalhado("Ninguem M3A Ponto Teste", "M3A-0000", D(5, 2))]);

        (await preposta.PostAsync(Rota, Form(valido, null))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form(valido, "2078-5"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form(null, "2078-05"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form(valido, "2078-05", "ponto.csv"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var semCarga = PlanilhaPonto.Gerar(PlanilhaPonto.Titulos.Where(t => t != "Carga").ToList(), [["x"]]);
        var resposta = await preposta.PostAsync(Rota, Form(semCarga, "2078-05"));
        resposta.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await resposta.Content.ReadAsStringAsync()).ShouldContain("Carga");

        // Sem ninguém vinculado: 200 com zeros (e o histórico registra a tentativa).
        var vazio = (await (await preposta.PostAsync(Rota, Form(valido, "2078-05")))
            .Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;
        (vazio.Colaboradores, vazio.Dias).ShouldBe((0, 0));
        vazio.DataCorte.ShouldBeNull();
        vazio.NaoVinculados.ShouldHaveSingleItem();

        // Importar é de Admin e Preposta.
        foreach (var email in new[] { "fiscal@teste.local", "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            (await cliente.PostAsync(Rota, Form(valido, "2078-05"))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }
}
