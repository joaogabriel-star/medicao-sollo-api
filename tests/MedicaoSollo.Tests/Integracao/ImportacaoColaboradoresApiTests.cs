using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using ClosedXML.Excel;
using MedicaoSollo.Api.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// D35 (docs/04 seção 4): <c>POST /colaboradores/importar-planilha</c>. Planilha fictícia gerada no teste (layout D18,
/// sem CPF). CPFs de <c>CpfFicticio.Gerar("814nn000k")</c>, nomes e matrículas com "M1 IMPORT"/"M1I-" (a importação
/// olha o contrato inteiro, e o banco é compartilhado pela coleção).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ImportacaoColaboradoresApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/colaboradores/importar-planilha";

    private static readonly string[] Titulos =
    [
        "NOME", "CARGO", "MATRÍCULA", "DATA DE ADMISSÃO", "DATA DE DEMISSÃO", "FALTA (DIA)", "FALTA (HORA)",
        "FALTA (MINUTO)", "COBERTURA", "OPTANTE DE VT (SIM OU NÃO)",
    ];

    private sealed record LinhaTeste(string Nome, string? Matricula = null, string? Cargo = null, DateTime? Admissao = null, DateTime? Demissao = null);

    private static byte[] Planilha(params LinhaTeste[] linhas)
    {
        using var livro = new XLWorkbook();
        var aba = livro.AddWorksheet("Medição Teste");
        aba.Cell(1, 1).Value = "MEDIÇÃO FICTÍCIA";
        for (var i = 0; i < Titulos.Length; i++)
        {
            aba.Cell(2, i + 1).Value = Titulos[i];
        }

        for (var i = 0; i < linhas.Length; i++)
        {
            var l = linhas[i];
            var r = i + 3;
            aba.Cell(r, 1).Value = l.Nome;
            if (l.Cargo is not null) aba.Cell(r, 2).Value = l.Cargo;
            if (l.Matricula is not null) aba.Cell(r, 3).Value = l.Matricula;
            if (l.Admissao is { } admissao) aba.Cell(r, 4).Value = admissao;
            if (l.Demissao is { } demissao) aba.Cell(r, 5).Value = demissao;
            aba.Cell(r, 10).Value = "NÃO OPTANTE";
        }

        using var fluxo = new MemoryStream();
        livro.SaveAs(fluxo);
        return fluxo.ToArray();
    }

    private static MultipartFormDataContent Form(byte[] conteudo, string nomeArquivo = "colaboradores.xlsx")
    {
        var arquivo = new ByteArrayContent(conteudo);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { arquivo, "arquivo", nomeArquivo } };
    }

    private static async Task<ColaboradorAtivoDto> AdmitirAsync(HttpClient cliente, string nome, int k, string? matricula, Guid cargoId)
    {
        var resposta = await cliente.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome, cpf = CpfFicticio.Gerar($"81401000{k}"), matricula, cargoId, admissao = "2026-01-05",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
    }

    [FactSkipSemBanco]
    public async Task Atualiza_quem_existe_lista_sem_cpf_e_ausentes_sem_desligar()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargos = (await preposta.GetFromJsonAsync<List<CargoResumoDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var ana = await AdmitirAsync(preposta, "Ana M1 Import Teste", 1, "M1I-0001", cargos[0].Id);
        var bruno = await AdmitirAsync(preposta, "Bruno M1 Import Teste", 2, null, cargos[0].Id);
        var carla = await AdmitirAsync(preposta, "Carla M1 Import Teste", 3, "M1I-0003", cargos[0].Id);

        var planilha = Planilha(
            new LinhaTeste("ANA M1 IMPORT ABREVIADA", "M1I-0001", cargos[1].Nome.ToUpperInvariant(), new DateTime(2026, 1, 6)),
            new LinhaTeste("BRUNO M1 IMPORT TESTE", "M1I-0002", Demissao: new DateTime(2026, 12, 31)),
            new LinhaTeste("NOVA M1 IMPORT SEM CADASTRO", "M1I-0099", "RECEPCIONISTA"));

        var resposta = await preposta.PostAsync(Rota, Form(planilha));

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var resultado = (await resposta.Content.ReadFromJsonAsync<ImportacaoColaboradoresDto>(ApiFixture.Json))!;
        resultado.Atualizados.ShouldBe(2);
        resultado.SemCpf.ShouldBe([new LinhaSemCpfDto(5, "NOVA M1 IMPORT SEM CADASTRO", "M1I-0099", "RECEPCIONISTA")]);
        resultado.AusentesDaPlanilha.Select(c => c.Id).ShouldContain(carla.Id);
        resultado.AusentesDaPlanilha.Select(c => c.Id).ShouldNotContain(ana.Id);
        resultado.AusentesDaPlanilha.Select(c => c.Id).ShouldNotContain(bruno.Id);
        resultado.AusentesDaPlanilha.ShouldAllBe(c => c.CpfMascarado.EndsWith("XX"));

        async Task<ColaboradorAtivoDto> Buscar(string q) =>
            (await preposta.GetFromJsonAsync<List<ColaboradorAtivoDto>>($"/api/v1/colaboradores?q={Uri.EscapeDataString(q)}", ApiFixture.Json))!.Single();

        // Ana achada pela matrícula: cargo e admissão mudam, o nome não.
        var anaDepois = await Buscar("M1I-0001");
        anaDepois.Id.ShouldBe(ana.Id);
        anaDepois.Nome.ShouldBe("Ana M1 Import Teste");
        anaDepois.Cargo!.Id.ShouldBe(cargos[1].Id);
        anaDepois.Admissao.ShouldBe(new DateOnly(2026, 1, 6));

        // Bruno achado pelo nome: ganha a matrícula e o desligamento.
        var brunoDepois = await Buscar("Bruno M1 Import");
        brunoDepois.Matricula.ShouldBe("M1I-0002");
        brunoDepois.Desligamento.ShouldBe(new DateOnly(2026, 12, 31));

        // Carla não estava na planilha e continua ativa.
        (await Buscar("Carla M1 Import")).Desligamento.ShouldBeNull();

        // Um log por colaborador alterado, só com a linha e os nomes dos campos.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == ana.Id.ToString() && l.Finalidade == "Importação da planilha")
            .Select(l => l.Detalhes)
            .SingleAsync()) ?? string.Empty;
        // jsonb: o Postgres devolve o JSON reformatado, então compara pelos valores, não pelo texto.
        using var json = System.Text.Json.JsonDocument.Parse(detalhes);
        json.RootElement.GetProperty("linhaPlanilha").GetInt32().ShouldBe(3);
        json.RootElement.GetProperty("camposAlterados").EnumerateArray().Select(c => c.GetString())
            .ShouldBe(["cargo", "admissao"]);
        detalhes.ShouldNotContain("ABREVIADA");
        detalhes.ShouldNotContain("M1I-0001");
    }

    [FactSkipSemBanco]
    public async Task Valida_o_arquivo_e_o_layout()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");

        (await preposta.PostAsync(Rota, new MultipartFormDataContent { { new StringContent("x"), "outro" } }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // sem arquivo
        (await preposta.PostAsync(Rota, Form("a;b"u8.ToArray(), "colaboradores.csv")))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // extensão
        (await preposta.PostAsync(Rota, Form("não é zip"u8.ToArray())))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // conteúdo não é xlsx
        (await preposta.PostAsync(Rota, Form([0x50, 0x4B, 0x03, 0x04, 1, 2, 3])))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity); // zip quebrado

        // xlsx sem a linha de cabeçalho do layout.
        using var livro = new XLWorkbook();
        livro.AddWorksheet("Outra").Cell(1, 1).Value = "NADA AQUI";
        using var fluxo = new MemoryStream();
        livro.SaveAs(fluxo);
        var semCabecalho = await preposta.PostAsync(Rota, Form(fluxo.ToArray()));
        semCabecalho.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await semCabecalho.Content.ReadAsStringAsync()).ShouldContain("cabeçalho");
    }

    [FactSkipSemBanco]
    public async Task So_admin_e_preposta_importam()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        var vazia = Planilha();

        foreach (var cliente in new[] { fiscal, leitura, sollo })
        {
            (await cliente.PostAsync(Rota, Form(vazia))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await gestor.PostAsync(Rota, Form(vazia))).StatusCode.ShouldBe(HttpStatusCode.OK);
    }
}
