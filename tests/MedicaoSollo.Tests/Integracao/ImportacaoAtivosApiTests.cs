using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Controllers;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Importacao.Cadastro;
using MedicaoSollo.Tests.Importacao.Cadastro;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-B (Q41): <c>POST /colaboradores/importar-ativos</c>. Planilhas sintéticas geradas no teste, CPFs de
/// <c>CpfFicticio.Gerar("817nn000k")</c>, nomes com "M2 ATIVOS" (o banco é compartilhado pela coleção).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ImportacaoAtivosApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/colaboradores/importar-ativos";
    private const double SalarioFicticio = 87654.32;
    private const string SalarioFicticioTexto = "R$ 76.543,21";

    private static string CpfDo(int n, int k) => CpfFicticio.Gerar($"817{n:00}000{k}");

    private static MultipartFormDataContent Form(byte[] conteudo, string nomeArquivo = "ativos.xlsx")
    {
        var arquivo = new ByteArrayContent(conteudo);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { arquivo, "arquivo", nomeArquivo } };
    }

    private static async Task<List<CargoValoresDto>> CargosAsync(HttpClient cliente) =>
        (await cliente.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;

    private static async Task<ColaboradorAtivoDto> AdmitirAsync(HttpClient cliente, string nome, string cpf, string? matricula, Guid cargoId)
    {
        var resposta = await cliente.PostAsJsonAsync("/api/v1/colaboradores", new { nome, cpf, matricula, cargoId, admissao = "2026-01-05" });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
    }

    private static async Task<ColaboradorAtivoDto> BuscarAsync(HttpClient cliente, string q) =>
        (await cliente.GetFromJsonAsync<List<ColaboradorAtivoDto>>($"/api/v1/colaboradores?q={Uri.EscapeDataString(q)}", ApiFixture.Json))!.Single();

    [FactSkipSemBanco]
    public async Task Cria_atualiza_rejeita_e_lista_ausentes_sem_desligar()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargos = await CargosAsync(preposta);
        var ana = await AdmitirAsync(preposta, "Ana M2 Ativos Teste", CpfDo(1, 1), "M2A-0001", cargos[0].Id);
        var bia = await AdmitirAsync(preposta, "Bia M2 Ativos Teste", CpfDo(1, 2), null, cargos[0].Id);

        // Ordem de colunas trocada, coluna extra e SALARIO; cabeçalho na linha 2.
        var xlsx = LeitorAtivosTests.Planilha("ATIVOS", ["NOME", "OBS", "CPF", "SALARIO", "CARGO", "ADMISSÃO", "MAT"],
        [
            ["ANA OUTRO NOME M2", "x", CpfFicticio.SoDigitos(CpfDo(1, 1)), SalarioFicticio, cargos[1].Nome.ToUpperInvariant(), new DateTime(2026, 1, 6), "M2A-0011"],
            ["Caio M2 Ativos Teste", null, CpfDo(1, 3), SalarioFicticio, cargos[0].Nome, new DateTime(2026, 2, 1), "M2A-0003"],
            ["Dora M2 Ativos Teste", null, CpfFicticio.ComDigitoErrado(CpfDo(1, 4)), SalarioFicticio, cargos[0].Nome, new DateTime(2026, 2, 1), "M2A-0004"],
            ["Eli M2 Ativos Teste", null, CpfDo(1, 5), SalarioFicticio, "ASTRONAUTA", new DateTime(2026, 2, 1), "M2A-0005"],
            ["Caio Repetido M2", null, CpfDo(1, 3), SalarioFicticio, cargos[0].Nome, new DateTime(2026, 2, 1), "M2A-0006"],
        ],
        linhaCabecalho: 2);

        var resposta = await preposta.PostAsync(Rota, Form(xlsx));

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await resposta.Content.ReadAsStringAsync();
        var resultado = (await resposta.Content.ReadFromJsonAsync<ImportacaoAtivosDto>(ApiFixture.Json))!;
        resultado.Criados.ShouldBe(1);
        resultado.Atualizados.ShouldBe(1);
        resultado.SemMudanca.ShouldBe(0);
        resultado.Rejeitadas.ShouldBe(
        [
            new LinhaRejeitadaDto(5, MotivosRejeicaoAtivos.CpfInvalido),
            new LinhaRejeitadaDto(6, MotivosRejeicaoAtivos.CargoDesconhecido),
            new LinhaRejeitadaDto(7, MotivosRejeicaoAtivos.LinhaRepetida),
        ]);
        resultado.AusentesDaPlanilha.ShouldContain(new AusenteDaPlanilhaDto(bia.Id, "Bia M2 Ativos Teste", null));
        resultado.AusentesDaPlanilha.Select(a => a.Id).ShouldNotContain(ana.Id);

        // Os ausentes trazem o nome do cadastro (14/12); as linhas lidas (criadas, rejeitadas) não, nem CPF algum.
        // (Nomes completos: a lista de ausentes tem colaboradores de outras classes de teste.)
        json.ShouldNotContain("Caio M2 Ativos");
        json.ShouldNotContain("Dora M2 Ativos");
        json.ShouldNotContain("Eli M2 Ativos");
        json.ShouldNotContain("ANA OUTRO");
        json.ShouldNotContain(CpfFicticio.SoDigitos(CpfDo(1, 3)));
        json.ShouldNotContain(CpfDo(1, 3));

        // Ana: matrícula, cargo e admissão mudam; o nome e o status não.
        var anaDepois = await BuscarAsync(preposta, "Ana M2 Ativos");
        anaDepois.Id.ShouldBe(ana.Id);
        anaDepois.Nome.ShouldBe("Ana M2 Ativos Teste");
        anaDepois.Matricula.ShouldBe("M2A-0011");
        anaDepois.Cargo!.Id.ShouldBe(cargos[1].Id);
        anaDepois.Admissao.ShouldBe(new DateOnly(2026, 1, 6));
        anaDepois.Ativo.ShouldBeTrue();

        // Caio criado, ativo; Bia (ausente) continua ativa.
        var caio = await BuscarAsync(preposta, "Caio M2 Ativos");
        caio.Matricula.ShouldBe("M2A-0003");
        caio.Cargo!.Id.ShouldBe(cargos[0].Id);
        caio.Admissao.ShouldBe(new DateOnly(2026, 2, 1));
        caio.Ativo.ShouldBeTrue();
        (await BuscarAsync(preposta, "Bia M2 Ativos")).Ativo.ShouldBeTrue();

        // Log do criado: linha, operação e nomes de campos, sem nome nem CPF.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == caio.Id.ToString() && l.Finalidade == ColaboradoresAtivosController.FinalidadeImportacaoAtivos)
            .Select(l => l.Detalhes)
            .SingleAsync()) ?? string.Empty;
        using (var doc = System.Text.Json.JsonDocument.Parse(detalhes))
        {
            doc.RootElement.GetProperty("linhaPlanilha").GetInt32().ShouldBe(4);
            doc.RootElement.GetProperty("operacao").GetString().ShouldBe("criado");
        }

        detalhes.ShouldNotContain("Caio");
        detalhes.ShouldNotContain(CpfFicticio.SoDigitos(CpfDo(1, 3))[..9]);

        // A mesma planilha de novo: nada a criar nem a mudar.
        var segunda = (await (await preposta.PostAsync(Rota, Form(xlsx))).Content.ReadFromJsonAsync<ImportacaoAtivosDto>(ApiFixture.Json))!;
        segunda.Criados.ShouldBe(0);
        segunda.Atualizados.ShouldBe(0);
        segunda.SemMudanca.ShouldBe(2);
    }

    [FactSkipSemBanco]
    public async Task Salario_nao_aparece_na_resposta_no_log_nem_no_banco()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargos = await CargosAsync(preposta);
        var xlsx = LeitorAtivosTests.Planilha("Ativos", ["MAT", "NOME", "CARGO", "ADMISSAO", "SALARIO", "CPF"],
        [
            ["M2S-0001", "Fabi M2 Ativos Salario", cargos[0].Nome, new DateTime(2026, 3, 2), SalarioFicticio, CpfDo(2, 1)],
            ["M2S-0002", "Gabi M2 Ativos Salario", cargos[0].Nome, new DateTime(2026, 3, 2), SalarioFicticioTexto, CpfDo(2, 2)],
            ["M2S-0003", "Hugo M2 Ativos Salario", "ASTRONAUTA", new DateTime(2026, 3, 2), SalarioFicticio, CpfDo(2, 3)],
        ]);

        var resposta = await preposta.PostAsync(Rota, Form(xlsx));
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await resposta.Content.ReadAsStringAsync();
        (await resposta.Content.ReadFromJsonAsync<ImportacaoAtivosDto>(ApiFixture.Json))!.Criados.ShouldBe(2);

        // Sempre com o separador: só dígitos poderiam aparecer por acaso dentro de um UUID.
        string[] marcas = ["87654.32", "87654,32", "87.654,32", "76543.21", "76543,21", "76.543,21"];
        foreach (var marca in marcas)
        {
            json.ShouldNotContain(marca);
        }

        // Linhas inteiras (todas as colunas) das tabelas que a importação toca.
        foreach (var tabela in new[] { "colaborador", "log_acesso", "cargo", "valor_cargo" })
        {
            // Nome de tabela fixo, da lista acima (não vem de entrada).
            var sql = "SELECT row_to_json(t)::text AS \"Value\" FROM " + tabela + " t";
            var linhas = await fixture.NoBancoAsync(db => db.Database.SqlQueryRaw<string>(sql).ToListAsync());
            foreach (var marca in marcas)
            {
                linhas.ShouldNotContain(l => l.Contains(marca), $"{tabela} contém {marca}");
            }
        }
    }

    [FactSkipSemBanco]
    public async Task Valida_arquivo_layout_e_papeis()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        (await preposta.PostAsync(Rota, Form("a;b"u8.ToArray(), "ativos.csv"))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsync(Rota, Form("não é zip"u8.ToArray()))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var semAba = await preposta.PostAsync(Rota, Form(LeitorAtivosTests.Planilha("VAGAS", ["MAT"], [], outraAba: null)));
        semAba.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await semAba.Content.ReadAsStringAsync()).ShouldContain("ATIVOS");

        var semColuna = await preposta.PostAsync(Rota, Form(LeitorAtivosTests.Planilha("ATIVOS", ["MAT", "NOME", "CARGO", "ADMISSÃO"], [])));
        semColuna.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await semColuna.Content.ReadAsStringAsync()).ShouldContain("CPF");

        var vazia = LeitorAtivosTests.Planilha("ATIVOS", ["MAT", "NOME", "CARGO", "ADMISSÃO", "CPF"], []);
        foreach (var email in new[] { "fiscal@teste.local", "operador@teste.local", "leitura@teste.local", "sollo@teste.local" })
        {
            using var outro = await fixture.CriarClienteAutenticadoAsync(email);
            (await outro.PostAsync(Rota, Form(vazia))).StatusCode.ShouldBe(HttpStatusCode.Forbidden, email);
        }

        var resposta = await gestor.PostAsync(Rota, Form(vazia));
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var resultado = (await resposta.Content.ReadFromJsonAsync<ImportacaoAtivosDto>(ApiFixture.Json))!;
        resultado.Criados.ShouldBe(0);
        resultado.Rejeitadas.ShouldBeEmpty();
    }
}
