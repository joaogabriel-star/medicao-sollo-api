using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-D (M3-a, passo 3): <c>GET /ponto/importacoes</c>, <c>/ponto/resumo</c> e <c>/ponto</c>. Mês 2078-08 (só
/// esta classe o usa); CPFs <c>CpfFicticio.Gerar("8204n000k")</c>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PontoConsultasApiTests(ApiFixture fixture)
{
    private const string Mes = "2078-08";

    private static MultipartFormDataContent Form(byte[] xlsx, string mes)
    {
        var arquivo = new ByteArrayContent(xlsx);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { arquivo, "arquivo", "ponto.xlsx" }, { new StringContent(mes), "mes" } };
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

    private static DateOnly D(int dia) => new(2078, 8, dia);

    [FactSkipSemBanco]
    public async Task Historico_resumo_e_dias_do_colaborador()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var gil = await ColaboradorAsync(preposta, "Gil M3A Consulta Teste", 4, 1, "M3A-0401");
        var hana = await ColaboradorAsync(preposta, "Hana M3A Consulta Teste", 4, 2, "M3A-0402");

        const string Gil = "Gil M3A Consulta Teste";
        const string Hana = "Hana M3A Consulta Teste";
        var importacao = await preposta.PostAsync("/api/v1/ponto/importar", Form(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado(Gil, "M3A-0401", D(1)),
            PlanilhaPonto.Dia(Gil, "M3A-0401", "02/08/2078", e1: "08:00", s1: "12:00", e2: "13:00", s2: "15:30",
                normais: "06:30", saldo: "-01:30", obs: "Observacao ficticia M3A consulta"),
            PlanilhaPonto.Dia(Gil, "M3A-0401", "03/08/2078", carga: "Folga Escala"),
            PlanilhaPonto.Dia(Gil, "M3A-0401", "05/08/2078"),                     // sem batida, antes do corte
            PlanilhaPonto.Dia(Gil, "M3A-0401", "06/08/2078", e1: "08:00"),        // exportação: só a entrada
            PlanilhaPonto.Dia(Gil, "M3A-0401", "07/08/2078"),                     // depois do corte
            PlanilhaPonto.Trabalhado(Hana, "M3A-0402", D(1)),
            PlanilhaPonto.Dia(Hana, "M3A-0402", "04/08/2078", carga: "Licenca Ficticia Consulta"),
        ]), Mes));
        importacao.StatusCode.ShouldBe(HttpStatusCode.OK);
        var importada = (await importacao.Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;

        // Histórico: quem, quando, contagens.
        var historico = (await gestor.GetFromJsonAsync<List<ImportacaoPontoDto>>($"/api/v1/ponto/importacoes?mes={Mes}", ApiFixture.Json))!;
        var item = historico.ShouldHaveSingleItem();
        item.Id.ShouldBe(importada.ImportacaoId);
        item.Mes.ShouldBe(Mes);
        item.DataCorte.ShouldBe(D(6));
        item.ImportadoPor.ShouldBe("Preposta RH (teste)");
        // Não reconhecidas: a Carga da Hana e a observação do dia 2 do Gil (4-D bis: a tabela vale para as duas).
        (item.Colaboradores, item.Dias, item.NaoVinculados, item.Rejeitadas, item.NaoReconhecidas).ShouldBe((2, 8, 0, 0, 2));
        (await gestor.GetFromJsonAsync<List<ImportacaoPontoDto>>("/api/v1/ponto/importacoes?mes=2078-09", ApiFixture.Json))!
            .ShouldBeEmpty();

        // Resumo: um por colaborador, por nome; Futuro não conta; saldo somado.
        var resumo = (await fiscal.GetFromJsonAsync<List<ResumoPontoColaboradorDto>>($"/api/v1/ponto/resumo?mes={Mes}", ApiFixture.Json))!;
        resumo.ShouldBe(
        [
            new ResumoPontoColaboradorDto(gil, Gil, "M3A-0401", 1, 1, 0, 1, 1, 1, -90),
            new ResumoPontoColaboradorDto(hana, Hana, "M3A-0402", 1, 0, 0, 0, 0, 1, 0),
        ]);
        (await fiscal.GetFromJsonAsync<List<ResumoPontoColaboradorDto>>("/api/v1/ponto/resumo?mes=2078-09", ApiFixture.Json))!
            .ShouldBeEmpty();

        // Dias: por data, horas "HH:mm", textos brutos, situação.
        var dias = (await preposta.GetFromJsonAsync<List<DiaPontoExcelDto>>($"/api/v1/ponto?mes={Mes}&colaboradorId={gil}", ApiFixture.Json))!;
        dias.Select(d => d.Data).ShouldBe([D(1), D(2), D(3), D(5), D(6), D(7)]);
        dias.Select(d => d.Situacao).ShouldBe(
        [
            // Dia 2: observação sem tradução vale mesmo com batidas (4-D bis, regra 6 b).
            SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.OcorrenciaNaoReconhecida, SituacaoDiaPonto.Folga,
            SituacaoDiaPonto.SemBatida, SituacaoDiaPonto.BatidaIncompleta, SituacaoDiaPonto.Futuro,
        ]);
        var dia2 = dias[1];
        (dia2.Entrada1, dia2.Saida1, dia2.Entrada2, dia2.Saida2).ShouldBe(("08:00", "12:00", "13:00", "15:30"));
        (dia2.CargaMinutos, dia2.NormaisMinutos, dia2.SaldoMinutos, dia2.TotalExtraMinutos).ShouldBe(((int?)480, 390, -90, 0));
        dia2.Observacao.ShouldBe("Observacao ficticia M3A consulta");
        dia2.DiaSemana.ShouldBe(new[] { "DOM", "SEG", "TER", "QUA", "QUI", "SEX", "SAB" }[(int)D(2).DayOfWeek]);
        dia2.Jornada.ShouldBe("REC - 08H00 ÀS 17H00");
        var folga = dias[2];
        folga.CargaMinutos.ShouldBeNull();
        folga.CargaTexto.ShouldBe("Folga Escala");
        folga.Entrada1.ShouldBeNull();
        var soEntrada = dias[4];
        soEntrada.Entrada1.ShouldBe("08:00");
        soEntrada.Saida1.ShouldBeNull();

        // Colaborador sem dia no mês: vazio.
        (await preposta.GetFromJsonAsync<List<DiaPontoExcelDto>>($"/api/v1/ponto?mes=2078-09&colaboradorId={gil}", ApiFixture.Json))!
            .ShouldBeEmpty();

        // Log: contagens e o id do colaborador; nunca nome, matrícula ou observação.
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "Colaborador" && l.StatusHttp == 200 && l.Detalhes != null)
            .Select(l => new { l.EntidadeId, l.Detalhes })
            .ToListAsync());
        var doMes = logs.Where(l => l.Detalhes!.Replace(" ", string.Empty).Contains($"\"mes\":\"{Mes}\"")).ToList();
        doMes.Count.ShouldBe(2); // resumo e dias
        doMes.ShouldContain(l => l.EntidadeId == gil.ToString() && l.Detalhes!.Replace(" ", string.Empty).Contains("\"dias\":6"));
        doMes.ShouldContain(l => l.EntidadeId == null && l.Detalhes!.Replace(" ", string.Empty).Contains("\"colaboradores\":2"));
        foreach (var log in doMes.Select(l => l.Detalhes!))
        {
            foreach (var proibido in new[] { "Gil", "Hana", "M3A-04", "Observacao", "Licenca" })
            {
                log.ShouldNotContain(proibido);
            }
        }
    }

    [FactSkipSemBanco]
    public async Task Erros_e_permissoes()
    {
        // Outro mês: os logs deste teste não entram na contagem do teste acima.
        const string Outro = "2078-10";
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var alguem = await ColaboradorAsync(preposta, "Ivo M3A Consulta Teste", 4, 3, "M3A-0403");

        foreach (var rota in new[] { "/api/v1/ponto/importacoes", "/api/v1/ponto/resumo", $"/api/v1/ponto?colaboradorId={alguem}" })
        {
            (await preposta.GetAsync(rota)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await preposta.GetAsync("/api/v1/ponto/resumo?mes=2078-8")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.GetAsync($"/api/v1/ponto?mes={Outro}")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.GetAsync($"/api/v1/ponto?mes={Outro}&colaboradorId=abc")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.GetAsync($"/api/v1/ponto?mes={Outro}&colaboradorId={Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // A F P leem; L e S não.
        var rotas = new[]
        {
            $"/api/v1/ponto/importacoes?mes={Outro}", $"/api/v1/ponto/resumo?mes={Outro}", $"/api/v1/ponto?mes={Outro}&colaboradorId={alguem}",
        };
        foreach (var email in new[] { "gestor@teste.local", "fiscal@teste.local", "operador@teste.local", "preposta@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            foreach (var rota in rotas)
            {
                (await cliente.GetAsync(rota)).StatusCode.ShouldBe(HttpStatusCode.OK);
            }
        }

        foreach (var email in new[] { "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            foreach (var rota in rotas)
            {
                (await cliente.GetAsync(rota)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            }
        }
    }
}
