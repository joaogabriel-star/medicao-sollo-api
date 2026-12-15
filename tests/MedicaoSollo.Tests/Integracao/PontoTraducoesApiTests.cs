using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-D (M3-a, passo 2): <c>situacao</c> gravada na importação, <c>GET</c>/<c>PUT /ponto/traducoes</c> e o
/// recálculo. Meses 2078-06 e 2078-07; CPFs <c>CpfFicticio.Gerar("8203n000k")</c>. A tabela é do contrato (compartilhada
/// pela coleção): todo teste que a troca devolve a lista original no <c>finally</c>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PontoTraducoesApiTests(ApiFixture fixture)
{
    private const string RotaImportar = "/api/v1/ponto/importar";
    private const string RotaTraducoes = "/api/v1/ponto/traducoes";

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

    private static async Task<TraducoesPontoDto> TraducoesAsync(HttpClient cliente, string mes)
    {
        var resposta = await cliente.GetAsync($"{RotaTraducoes}?mes={mes}");
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<TraducoesPontoDto>(ApiFixture.Json))!;
    }

    private static async Task RestaurarAsync(HttpClient gestor, IReadOnlyList<TraducaoPontoDto> originais)
    {
        var resposta = await gestor.PutAsJsonAsync(RotaTraducoes, originais, ApiFixture.Json);
        resposta.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    private static DateOnly D(int dia) => new(2078, 6, dia);

    [FactSkipSemBanco]
    public async Task Importacao_classifica_e_o_put_substitui_a_lista_e_recalcula()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var fabi = await ColaboradorAsync(preposta, "Fabi M3A Ponto Teste", 3, 1, "M3A-0301");

        var importacao = await preposta.PostAsync(RotaImportar, Form(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado("Fabi M3A Ponto Teste", "M3A-0301", D(1)),
            PlanilhaPonto.Dia("Fabi M3A Ponto Teste", "M3A-0301", "02/06/2078", carga: "Folga Escala"),
            PlanilhaPonto.Dia("Fabi M3A Ponto Teste", "M3A-0301", "03/06/2078", carga: "Licenca Ficticia M3A"),
            PlanilhaPonto.Dia("Fabi M3A Ponto Teste", "M3A-0301", "04/06/2078",
                e1: "08:00", s1: "12:00", e2: "13:00", s2: "17:00", carga: "Texto Ignoravel M3A"),
            PlanilhaPonto.Dia("Fabi M3A Ponto Teste", "M3A-0301", "05/06/2078", e1: "08:00"), // exportação: só a entrada
            PlanilhaPonto.Dia("Fabi M3A Ponto Teste", "M3A-0301", "08/06/2078", carga: "LICENÇA  FICTÍCIA M3A"),
            PlanilhaPonto.Dia("Fabi M3A Ponto Teste", "M3A-0301", "09/06/2078"),                // depois do corte
        ]), "2078-06"));
        importacao.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await importacao.Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;
        dto.DataCorte.ShouldBe(D(5));
        dto.OcorrenciasNaoReconhecidas.ShouldBe(
        [
            new TextoQuantidadeDto("Licenca Ficticia M3A", 2),
            new TextoQuantidadeDto("Texto Ignoravel M3A", 1),
        ]);

        async Task<SituacaoDiaPonto[]> SituacoesAsync() => await fixture.NoBancoAsync(db => db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ColaboradorId == fabi).OrderBy(d => d.Data).Select(d => d.Situacao).ToArrayAsync());

        // A importação já usa a tabela do contrato (o seed traz "Folga Escala" → Folga).
        (await SituacoesAsync()).ShouldBe(
        [
            SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.Folga, SituacaoDiaPonto.OcorrenciaNaoReconhecida,
            SituacaoDiaPonto.OcorrenciaNaoReconhecida, SituacaoDiaPonto.BatidaIncompleta,
            SituacaoDiaPonto.OcorrenciaNaoReconhecida, SituacaoDiaPonto.Futuro,
        ]);

        // A Fiscalização vê a tabela e as não reconhecidas do mês.
        var antes = await TraducoesAsync(fiscal, "2078-06");
        antes.Traducoes.ShouldContain(new TraducaoPontoDto("Folga Escala", TipoTraducaoPonto.Folga));
        antes.NaoReconhecidas.ShouldBe(dto.OcorrenciasNaoReconhecidas);

        // Sem mês: as não reconhecidas de todos os meses importados (outras classes também importam: só "contém").
        var semMes = await fiscal.GetFromJsonAsync<TraducoesPontoDto>(RotaTraducoes, ApiFixture.Json);
        semMes!.NaoReconhecidas.ShouldContain(new TextoQuantidadeDto("Licenca Ficticia M3A", 2));

        try
        {
            var resposta = await gestor.PutAsJsonAsync(RotaTraducoes, new object[]
            {
                new { texto = "Texto Ignoravel M3A", tipo = "Ignorar" },
                new { texto = "  licença   fictícia m3a ", tipo = "Atestado" },
                new { texto = "Folga Escala", tipo = "Folga" },
            });

            resposta.StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await TraducoesAsync(fiscal, "2078-06")).Traducoes.ShouldBe(
            [
                new TraducaoPontoDto("Folga Escala", TipoTraducaoPonto.Folga),
                new TraducaoPontoDto("licença fictícia m3a", TipoTraducaoPonto.Atestado),
                new TraducaoPontoDto("Texto Ignoravel M3A", TipoTraducaoPonto.Ignorar),
            ]);

            // Recalculado: a licença vira ocorrência; o texto ignorado deixa o dia pelas batidas.
            (await SituacoesAsync()).ShouldBe(
            [
                SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.Folga, SituacaoDiaPonto.Ocorrencia,
                SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.BatidaIncompleta,
                SituacaoDiaPonto.Ocorrencia, SituacaoDiaPonto.Futuro,
            ]);
            (await TraducoesAsync(fiscal, "2078-06")).NaoReconhecidas.ShouldBeEmpty();

            // Log só com contagens: nenhum texto da tabela.
            var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
                .Where(l => l.Entidade == "TraducaoOcorrenciaPonto" && l.StatusHttp == 204)
                .Select(l => l.Detalhes)
                .ToListAsync());
            logs.ShouldNotBeEmpty();
            foreach (var log in logs.Select(l => l.ShouldNotBeNull().Replace(" ", string.Empty)))
            {
                log.ShouldContain("\"traducoes\":");
                log.ShouldContain("\"diasReclassificados\":");
                foreach (var proibido in new[] { "Folga", "licen", "Licen", "Ignoravel" })
                {
                    log.ShouldNotContain(proibido);
                }
            }
        }
        finally
        {
            await RestaurarAsync(gestor, antes.Traducoes);
        }

        // De volta à tabela original, os dias voltam a ser não reconhecidos.
        (await SituacoesAsync())[2].ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
    }

    /// <summary>
    /// 4-D bis (passo 2), em 2078-12: o seed com os textos do arquivo real, as formas do arquivo real classificadas na
    /// importação e o recálculo de um dia que só tem a observação.
    /// </summary>
    [FactSkipSemBanco]
    public async Task Formas_do_arquivo_real_seed_e_recalculo_pela_observacao()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        const string nome = "Gabi M3A Bis Teste";
        const string obsNova = "Observacao Ficticia M3A Bis";
        var gabi = await ColaboradorAsync(preposta, nome, 3, 2, "M3A-0302");
        static string Data(int dia) => $"{dia:00}/12/2078";

        var importacao = await preposta.PostAsync(RotaImportar, Form(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(1), e1: "08:00", s1: "10:00", e2: "11:00", s2: "17:00",
                obs: "Lanç. Operacional - MCID - DECLARAÇÃO COMP."),                                    // comparecimento com 4 batidas
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(2), e1: "''", s1: "''", e2: "''", s2: "''", obs: "''"), // falta pura
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(3), e1: "08:00", s1: "12:00", e2: "13:00", s2: "17:00",
                carga: "Folga Escala"),                                                                     // folga trabalhada
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(4), carga: "00:00"),                                  // carga 0:00
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(5), carga: "''"),                                     // carga vazia
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(6), e1: "08:00", s2: "17:00"),                        // parcial
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(7), obs: "FERIADO - FINADOS"),
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(8), obs: obsNova),                                    // sem tradução
            PlanilhaPonto.Trabalhado(nome, "M3A-0302", new DateOnly(2078, 12, 9)),                         // corte
            PlanilhaPonto.Dia(nome, "M3A-0302", Data(10)),                                                 // depois do corte
        ]), "2078-12"));
        importacao.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await importacao.Content.ReadFromJsonAsync<ImportacaoPontoResultadoDto>(ApiFixture.Json))!;
        dto.DataCorte.ShouldBe(new DateOnly(2078, 12, 9));
        dto.Rejeitadas.ShouldBeEmpty();
        dto.OcorrenciasNaoReconhecidas.ShouldBe([new TextoQuantidadeDto(obsNova, 1)]);

        async Task<SituacaoDiaPonto[]> SituacoesAsync() =>
            (await preposta.GetFromJsonAsync<List<DiaPontoExcelDto>>($"/api/v1/ponto?mes=2078-12&colaboradorId={gabi}", ApiFixture.Json))!
                .Select(d => d.Situacao).ToArray();

        (await SituacoesAsync()).ShouldBe(
        [
            SituacaoDiaPonto.Ocorrencia, SituacaoDiaPonto.SemBatida, SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.Folga,
            SituacaoDiaPonto.SemJornada, SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.Ocorrencia,
            SituacaoDiaPonto.OcorrenciaNaoReconhecida, SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.Futuro,
        ]);
        // 4-E: o tipo da ocorrência sai no dia (só com Ocorrencia).
        async Task<TipoTraducaoPonto?[]> TiposAsync() =>
            (await preposta.GetFromJsonAsync<List<DiaPontoExcelDto>>($"/api/v1/ponto?mes=2078-12&colaboradorId={gabi}", ApiFixture.Json))!
                .Select(d => d.OcorrenciaTipo).ToArray();
        (await TiposAsync()).ShouldBe(
        [
            TipoTraducaoPonto.Comparecimento, null, null, null, null, null, TipoTraducaoPonto.Feriado, null, null, null,
        ]);

        var folgaTrabalhada = await fixture.NoBancoAsync(db => db.DiasPontoExcel.AsNoTracking()
            .SingleAsync(d => d.ColaboradorId == gabi && d.Data == new DateOnly(2078, 12, 3)));
        folgaTrabalhada.CargaTexto.ShouldBe("Folga Escala");

        // O seed traz os 11 textos da 4-D bis.
        var antes = await TraducoesAsync(gestor, "2078-12");
        foreach (var (texto, tipo) in TraducaoOcorrenciaPonto.Seed)
        {
            antes.Traducoes.ShouldContain(new TraducaoPontoDto(texto, tipo));
        }

        antes.NaoReconhecidas.ShouldBe([new TextoQuantidadeDto(obsNova, 1)]);

        try
        {
            // Traduzir a observação recalcula o dia que só tem a observação (Carga em horas).
            var resposta = await gestor.PutAsJsonAsync(RotaTraducoes,
                antes.Traducoes.Append(new TraducaoPontoDto(obsNova, TipoTraducaoPonto.Falta)).ToList(), ApiFixture.Json);
            resposta.StatusCode.ShouldBe(HttpStatusCode.NoContent);

            (await SituacoesAsync())[7].ShouldBe(SituacaoDiaPonto.Ocorrencia);
            (await TiposAsync())[7].ShouldBe(TipoTraducaoPonto.Falta); // o PUT recalcula o tipo também
            (await TraducoesAsync(gestor, "2078-12")).NaoReconhecidas.ShouldBeEmpty();
        }
        finally
        {
            await RestaurarAsync(gestor, antes.Traducoes);
        }

        (await SituacoesAsync())[7].ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
        (await TiposAsync())[7].ShouldBeNull();
    }

    /// <summary>
    /// Seed que completa (aprovado em 15/12), em 2078-01: com a lista exatamente igual à do seed antigo (como a produção
    /// ficou na M3-a), o seed grava os 10 textos que faltam e recalcula os dias já importados; com uma lista do Admin,
    /// não toca em nada.
    /// </summary>
    [FactSkipSemBanco]
    public async Task Seed_completa_a_lista_antiga_e_recalcula_os_dias_mas_nao_toca_lista_do_admin()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        const string nome = "Hugo M3A Bis Teste";
        var hugo = await ColaboradorAsync(preposta, nome, 3, 3, "M3A-0303");
        var original = (await TraducoesAsync(gestor, "2078-01")).Traducoes;
        var antiga = new List<TraducaoPontoDto> { new("Folga Escala", TipoTraducaoPonto.Folga) };

        async Task<SituacaoDiaPonto> SituacaoAsync() => await fixture.NoBancoAsync(db => db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ColaboradorId == hugo).Select(d => d.Situacao).SingleAsync());

        try
        {
            (await gestor.PutAsJsonAsync(RotaTraducoes, antiga, ApiFixture.Json)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            (await preposta.PostAsync(RotaImportar, Form(PlanilhaPonto.Gerar(
            [
                PlanilhaPonto.Dia(nome, "M3A-0303", "04/01/2078", obs: "FALTA"),
            ]), "2078-01"))).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await SituacaoAsync()).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);

            await InicializacaoBanco.AplicarMigrationsESeedAsync(fixture.Fabrica.Services, ApiFixture.SenhaSeed);

            var completada = (await TraducoesAsync(gestor, "2078-01")).Traducoes;
            completada.Count.ShouldBe(TraducaoOcorrenciaPonto.Seed.Count);
            foreach (var (texto, tipo) in TraducaoOcorrenciaPonto.Seed)
            {
                completada.ShouldContain(new TraducaoPontoDto(texto, tipo));
            }

            (await SituacaoAsync()).ShouldBe(SituacaoDiaPonto.Ocorrencia);

            // Lista do Admin (não é a antiga): o seed não toca.
            var doAdmin = new List<TraducaoPontoDto> { new("Folga Escala", TipoTraducaoPonto.Folga), new("Texto Do Admin M3A", TipoTraducaoPonto.Outro) };
            (await gestor.PutAsJsonAsync(RotaTraducoes, doAdmin, ApiFixture.Json)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
            await InicializacaoBanco.AplicarMigrationsESeedAsync(fixture.Fabrica.Services, ApiFixture.SenhaSeed);
            (await TraducoesAsync(gestor, "2078-01")).Traducoes.ShouldBe(doAdmin);
        }
        finally
        {
            await RestaurarAsync(gestor, original);
        }
    }

    [FactSkipSemBanco]
    public async Task Put_invalido_nao_muda_nada_e_permissoes()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var original = (await TraducoesAsync(gestor, "2078-07")).Traducoes;

        object[][] invalidos =
        [
            [new { texto = "", tipo = "Folga" }],
            [new { texto = "Texto M3A" }],                                   // tipo ausente nunca vira Folga
            [new { texto = "Texto M3A", tipo = 99 }],                        // número fora do enum
            [new { texto = new string('x', TraducaoOcorrenciaPonto.TamanhoMaximoTexto + 1), tipo = "Outro" }],
            [new { texto = "Folga Escala", tipo = "Folga" }, new { texto = "FOLGA  escála", tipo = "Falta" }],
            [null!],
        ];
        foreach (var corpo in invalidos)
        {
            (await gestor.PutAsJsonAsync(RotaTraducoes, corpo)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        var repetido = await gestor.PutAsJsonAsync(RotaTraducoes, invalidos[4]);
        (await repetido.Content.ReadAsStringAsync()).ShouldContain("repetido");

        // Tipo desconhecido em texto: o JSON nem é aceito.
        using (var conteudo = new StringContent("""[{"texto":"Texto M3A","tipo":"Inexistente"}]""", System.Text.Encoding.UTF8, "application/json"))
        {
            (await gestor.PutAsync(RotaTraducoes, conteudo)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await TraducoesAsync(gestor, "2078-07")).Traducoes.ShouldBe(original);

        // GET: 400 com mês inválido; A e F leem; P, L e S não.
        (await gestor.GetAsync($"{RotaTraducoes}?mes=2078-7")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        foreach (var email in new[] { "fiscal@teste.local", "operador@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            (await TraducoesAsync(cliente, "2078-07")).NaoReconhecidas.ShouldBeEmpty();
            (await cliente.PutAsJsonAsync(RotaTraducoes, original, ApiFixture.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        foreach (var email in new[] { "preposta@teste.local", "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            (await cliente.GetAsync($"{RotaTraducoes}?mes=2078-07")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await cliente.PutAsJsonAsync(RotaTraducoes, original, ApiFixture.Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }
}
