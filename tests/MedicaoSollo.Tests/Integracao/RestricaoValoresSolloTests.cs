using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Pendencias;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Restrição de valores para a Sollo (docs/02 seção 3.7, v0.6). Ela só existe quando o contrato tem
/// <c>restringirValoresSollo = true</c> (padrão <c>false</c>, D24). Ligada: antes de Fechada, o BACKEND envia
/// totais e imr como null e /medicao/totais responde 403; a partir de Fechada, a Sollo vê tudo.
/// Desligada: a Sollo recebe os mesmos valores que a fiscalização e valoresRestritos vem false.
/// Os testes que ligam o parâmetro o desligam no fim, porque o banco é compartilhado pela coleção.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class RestricaoValoresSolloTests(ApiFixture fixture)
{
    private static readonly string[] TodosOsPerfis =
        ["sollo@teste.local", "operador@teste.local", "fiscal@teste.local", "gestor@teste.local", "leitura@teste.local"];

    // ---------- Parâmetro ligado (comportamento de restrição) ----------

    [FactSkipSemBanco]
    public async Task Sollo_nao_recebe_imr_nem_totais_antes_de_fechada_mas_os_outros_perfis_recebem_o_imr()
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync("2031-01");

        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        // Sollo: imr e totais nulos no JSON. O que o navegador recebe é o que conta, então confere o texto.
        var jsonSollo = await sollo.GetStringAsync($"/api/v1/competencias/{competenciaId}");
        jsonSollo.ShouldContain("\"imr\":null");
        jsonSollo.ShouldContain("\"totais\":null");

        // Gestor e Leitura veem o IMR: 2 ocorrências × 6 pontos = 12 pontos, faixa 0–25 = 0%.
        foreach (var cliente in new[] { gestor, leitura })
        {
            var detalhe = await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
            detalhe!.Imr.ShouldNotBeNull();
            detalhe.Imr.Pontos.ShouldBe(12);
            detalhe.Imr.DescontoPercentual.ShouldBe(0m);
        }
    }

    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", "2032-01", HttpStatusCode.Forbidden)]
    [InlineData("operador@teste.local", "2032-02", HttpStatusCode.OK)]
    [InlineData("fiscal@teste.local", "2032-03", HttpStatusCode.OK)]
    [InlineData("gestor@teste.local", "2032-04", HttpStatusCode.OK)]
    [InlineData("leitura@teste.local", "2032-05", HttpStatusCode.OK)]
    public async Task Medicao_totais_e_403_so_para_a_sollo_antes_de_fechada_com_o_parametro_ligado(string email, string mes, HttpStatusCode esperado)
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync(mes);

        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
        var resposta = await cliente.GetAsync($"/api/v1/competencias/{competenciaId}/medicao/totais");

        resposta.StatusCode.ShouldBe(esperado);
        if (esperado == HttpStatusCode.Forbidden)
        {
            resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        }
    }

    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", "2039-01", HttpStatusCode.Forbidden)]
    [InlineData("operador@teste.local", "2039-02", HttpStatusCode.OK)]
    [InlineData("fiscal@teste.local", "2039-03", HttpStatusCode.OK)]
    [InlineData("gestor@teste.local", "2039-04", HttpStatusCode.OK)]
    [InlineData("leitura@teste.local", "2039-05", HttpStatusCode.OK)]
    public async Task Imr_e_403_so_para_a_sollo_antes_de_fechada_com_o_parametro_ligado(string email, string mes, HttpStatusCode esperado)
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync(mes);

        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
        var resposta = await cliente.GetAsync($"/api/v1/competencias/{competenciaId}/imr");

        resposta.StatusCode.ShouldBe(esperado);
        if (esperado == HttpStatusCode.Forbidden)
        {
            resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
            (await resposta.Content.ReadAsStringAsync()).ShouldNotContain("pontosTotal");
        }
        else
        {
            (await resposta.Content.ReadFromJsonAsync<ImrDto>(ApiFixture.Json))!.PontosTotal.ShouldBe(12);
        }
    }

    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", "2039-06", true)]
    [InlineData("operador@teste.local", "2039-07", false)]
    [InlineData("fiscal@teste.local", "2039-08", false)]
    [InlineData("gestor@teste.local", "2039-09", false)]
    [InlineData("leitura@teste.local", "2039-10", false)]
    public async Task Pendencias_sem_pontos_imr_nem_glosa_sugerida_so_para_a_sollo_antes_de_fechada_com_o_parametro_ligado(
        string email, string mes, bool restrito)
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync(mes);
        var pendenciaId = await GravarPendenciaComValoresAsync(competenciaId);
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

        var lista = (await cliente.GetFromJsonAsync<List<PendenciaDto>>($"/api/v1/competencias/{competenciaId}/pendencias", ApiFixture.Json))!;
        var detalhe = (await cliente.GetFromJsonAsync<PendenciaDto>($"/api/v1/pendencias/{pendenciaId}", ApiFixture.Json))!;

        foreach (var dto in new[] { lista.Single(p => p.Id == pendenciaId), detalhe })
        {
            (dto.PontosImr, dto.GlosaSugerida)
                .ShouldBe(restrito ? ((int?)null, (decimal?)null) : ((int?)5, (decimal?)193.55m), email);
            dto.IndicadorImr.ShouldBe(IndicadorImr.Cobertura); // o fato (qual indicador) continua visível
        }

        if (restrito)
        {
            var json = await cliente.GetStringAsync($"/api/v1/pendencias/{pendenciaId}");
            json.ShouldContain("\"pontosImr\":null");
            json.ShouldContain("\"glosaSugerida\":null");
        }
    }

    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", "2036-02", true)]
    [InlineData("operador@teste.local", "2036-03", false)]
    [InlineData("fiscal@teste.local", "2036-04", false)]
    [InlineData("gestor@teste.local", "2036-05", false)]
    [InlineData("leitura@teste.local", "2036-06", false)]
    public async Task Linhas_da_medicao_sem_total_nem_glosa_so_para_a_sollo_antes_de_fechada_com_o_parametro_ligado(
        string email, string mes, bool restrito)
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync(mes);
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

        var linha = (await cliente.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>($"/api/v1/competencias/{competenciaId}/medicao", ApiFixture.Json))!
            .Items.ShouldHaveSingleItem();

        (linha.TotalPosto, linha.Glosa).ShouldBe(restrito ? ((decimal?)null, (decimal?)null) : ((decimal?)900m, (decimal?)100m), email);
        linha.ValorPosto.ShouldBe(1000m); // o valor contratual do posto é fato: a Sollo vê
        if (restrito)
        {
            var json = await cliente.GetStringAsync($"/api/v1/competencias/{competenciaId}/medicao");
            json.ShouldContain("\"totalPosto\":null");
            json.ShouldContain("\"glosa\":null");
        }
    }

    [TheorySkipSemBanco]
    [InlineData("?comGlosa=true", HttpStatusCode.Forbidden)]
    [InlineData("?sort=-glosa", HttpStatusCode.Forbidden)]
    [InlineData("?sort=totalPosto", HttpStatusCode.Forbidden)]
    [InlineData("?sort=nome", HttpStatusCode.OK)]
    [InlineData("?comPendencia=true", HttpStatusCode.OK)]
    public async Task Sollo_restrita_nao_filtra_nem_ordena_a_medicao_por_glosa_ou_total(string consulta, HttpStatusCode esperado)
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync("2036-07"); // reaproveitada entre os casos
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        (await sollo.GetAsync($"/api/v1/competencias/{competenciaId}/medicao{consulta}")).StatusCode.ShouldBe(esperado);
    }

    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", "2036-09", true, true)]
    [InlineData("fiscal@teste.local", "2036-10", true, false)]
    [InlineData("leitura@teste.local", "2036-11", true, false)]
    [InlineData("sollo@teste.local", "2036-12", false, false)]
    public async Task Visao_do_colaborador_sem_total_nem_glosa_so_para_a_sollo_restrita(
        string email, string mes, bool ligarParametro, bool restrito)
    {
        await using var restricao = ligarParametro ? await LigarRestricaoAsync() : new RestricaoTemporaria(() => Task.CompletedTask);
        var competenciaId = await CriarCompetenciaComImrAsync(mes);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var colaboradorId = (await fiscal.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{competenciaId}/medicao", ApiFixture.Json))!.Items.Single().Colaborador.Id;
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

        var dto = (await cliente.GetFromJsonAsync<ColaboradorCompetenciaDto>(
            $"/api/v1/competencias/{competenciaId}/colaboradores/{colaboradorId}", ApiFixture.Json))!;

        var linha = dto.Linha.ShouldNotBeNull();
        (linha.TotalPosto, linha.Glosa)
            .ShouldBe(restrito ? ((decimal?)null, (decimal?)null) : ((decimal?)900m, (decimal?)100m), $"{email}, parâmetro {ligarParametro}");
        linha.ValorPosto.ShouldBe(1000m);
    }

    /// <summary>v0.8: <c>AusenciaDiaDto.valorGlosa</c> segue o <c>valoresRestritos</c>; o resultado e a explicação não.</summary>
    [TheorySkipSemBanco]
    [InlineData("sollo@teste.local", "2030-01", true, true)]
    [InlineData("fiscal@teste.local", "2030-02", true, false)]
    [InlineData("sollo@teste.local", "2030-03", false, false)]
    public async Task Ausencias_sem_valor_da_glosa_so_para_a_sollo_restrita(string email, string mes, bool ligarParametro, bool restrito)
    {
        await using var restricao = ligarParametro ? await LigarRestricaoAsync() : new RestricaoTemporaria(() => Task.CompletedTask);
        var competenciaId = await CriarCompetenciaComImrAsync(mes);
        var (ano, numeroMes) = (int.Parse(mes[..4]), int.Parse(mes[5..]));
        var colaboradorId = await fixture.NoBancoAsync(async db =>
        {
            var linha = await db.LinhasMedicao.SingleAsync(l => l.CompetenciaId == competenciaId);
            db.AusenciasDia.Add(new AusenciaDia
            {
                CompetenciaId = competenciaId, ColaboradorId = linha.ColaboradorId, Data = new DateOnly(ano, numeroMes, 6),
                Origem = OrigemAusenciaDia.Ocorrencia, Motivo = TipoOcorrencia.FaltaInjustificada, Tratamento = Tratamento.SemCobertura,
            });
            await db.SaveChangesAsync();
            return linha.ColaboradorId;
        });
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
        var esperado = restrito ? (decimal?)null : Math.Round(1000m / DateTime.DaysInMonth(ano, numeroMes), 2, MidpointRounding.AwayFromZero);

        var dia = (await cliente.GetFromJsonAsync<List<AusenciaDiaDto>>($"/api/v1/competencias/{competenciaId}/ausencias", ApiFixture.Json))!
            .ShouldHaveSingleItem();
        dia.Resultado.ShouldBe(ResultadoAusencia.Glosa);
        dia.Explicacao.ShouldBe("Ausência sem cobertura (R01): glosa do dia.");
        dia.ValorGlosa.ShouldBe(esperado, $"{email}, parâmetro {ligarParametro}");

        var t06 = (await cliente.GetFromJsonAsync<ColaboradorCompetenciaDto>(
            $"/api/v1/competencias/{competenciaId}/colaboradores/{colaboradorId}", ApiFixture.Json))!;
        t06.Ausencias.ShouldHaveSingleItem().ValorGlosa.ShouldBe(esperado);
    }

    [FactSkipSemBanco]
    public async Task Com_o_padrao_desligado_a_sollo_ve_e_ordena_a_medicao_por_glosa()
    {
        var competenciaId = await CriarCompetenciaComImrAsync("2036-08");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var pagina = (await sollo.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{competenciaId}/medicao?comGlosa=true&sort=-glosa", ApiFixture.Json))!;

        var linha = pagina.Items.ShouldHaveSingleItem();
        (linha.TotalPosto, linha.Glosa).ShouldBe(((decimal?)900m, (decimal?)100m));
    }

    [FactSkipSemBanco]
    public async Task A_partir_de_fechada_a_sollo_ve_o_imr_e_os_totais_mesmo_com_o_parametro_ligado()
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync("2033-01");
        await fixture.NoBancoAsync(db => db.Competencias
            .Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusCompetencia.Fechada)));

        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var detalhe = await sollo.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
        detalhe!.Status.ShouldBe(StatusCompetencia.Fechada);
        detalhe.Imr.ShouldNotBeNull();
        detalhe.Imr.Pontos.ShouldBe(12);
        detalhe.Totais.ShouldBe(TotaisDaLinha);

        (await sollo.GetAsync($"/api/v1/competencias/{competenciaId}/medicao/totais")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await sollo.GetAsync($"/api/v1/competencias/{competenciaId}/imr")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var pendenciaId = await GravarPendenciaComValoresAsync(competenciaId);
        var pendencia = (await sollo.GetFromJsonAsync<PendenciaDto>($"/api/v1/pendencias/{pendenciaId}", ApiFixture.Json))!;
        (pendencia.PontosImr, pendencia.GlosaSugerida).ShouldBe(((int?)5, (decimal?)193.55m));

        var linha = (await sollo.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{competenciaId}/medicao?sort=-glosa", ApiFixture.Json))!.Items.ShouldHaveSingleItem();
        (linha.TotalPosto, linha.Glosa).ShouldBe(((decimal?)900m, (decimal?)100m));
    }

    [FactSkipSemBanco]
    public async Task Sollo_nao_ve_totais_na_lista_de_competencias_antes_de_fechada_com_o_parametro_ligado()
    {
        await using var restricao = await LigarRestricaoAsync();
        var contratoId = await fixture.ContratoSeedIdAsync();
        var competenciaId = await CriarCompetenciaComImrAsync("2034-01"); // Rascunho, com uma linha de medição
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        // A lista tem competências de outros testes, algumas já Fechada (e essas a Sollo vê). Confere uma a uma.
        var lista = (await sollo.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json))!;

        lista.Single(c => c.Id == competenciaId).Totais.ShouldBeNull();
        foreach (var competencia in lista.Where(c => !Competencia.EstaFechadaOuAlem(c.Status)))
        {
            competencia.Totais.ShouldBeNull($"{competencia.Mes} ({competencia.Status})");
        }
    }

    /// <summary>
    /// Com o parâmetro ligado, valoresRestritos é true exatamente quando a Sollo olha uma competência anterior a Fechada.
    /// Confere no detalhe e na lista, e para todos os perfis.
    /// </summary>
    [TheorySkipSemBanco]
    [InlineData("2035-01", StatusCompetencia.Rascunho, true)]
    [InlineData("2035-02", StatusCompetencia.Enviada, true)]
    [InlineData("2035-03", StatusCompetencia.EmConferencia, true)]
    [InlineData("2035-04", StatusCompetencia.EmSaneamento, true)]
    [InlineData("2035-05", StatusCompetencia.Respondida, true)]
    [InlineData("2035-06", StatusCompetencia.Fechada, false)]
    [InlineData("2035-07", StatusCompetencia.NfAutorizada, false)]
    [InlineData("2035-08", StatusCompetencia.NfRecebida, false)]
    [InlineData("2035-09", StatusCompetencia.EncaminhadaSei, false)]
    public async Task ValoresRestritos_e_true_so_para_a_sollo_antes_de_fechada_com_o_parametro_ligado(string mes, StatusCompetencia status, bool restritoParaSollo)
    {
        await using var restricao = await LigarRestricaoAsync();
        var contratoId = await fixture.ContratoSeedIdAsync();
        var competenciaId = await CriarCompetenciaComImrAsync(mes);
        await DefinirStatusAsync(competenciaId, status);

        foreach (var email in TodosOsPerfis)
        {
            var esperado = email == "sollo@teste.local" && restritoParaSollo;
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

            var detalhe = await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
            detalhe!.ValoresRestritos.ShouldBe(esperado, $"detalhe, {email}, {status}");

            var lista = (await cliente.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json))!;
            lista.Single(c => c.Id == competenciaId).ValoresRestritos.ShouldBe(esperado, $"lista, {email}, {status}");

            // Coerência com o resto da restrição: restrito ⇒ imr e totais nulos (há uma linha gravada, então não é
            // "não processada"); senão, os totais da linha.
            var totaisNaLista = lista.Single(c => c.Id == competenciaId).Totais;
            if (esperado)
            {
                detalhe.Imr.ShouldBeNull();
                detalhe.Totais.ShouldBeNull();
                totaisNaLista.ShouldBeNull();
            }
            else
            {
                detalhe.Totais.ShouldBe(TotaisDaLinha, $"detalhe, {email}, {status}");
                totaisNaLista.ShouldBe(TotaisDaLinha, $"lista, {email}, {status}");
            }
        }
    }

    [FactSkipSemBanco]
    public async Task ValoresRestritos_aparece_no_json_em_camelCase_com_o_parametro_ligado()
    {
        await using var restricao = await LigarRestricaoAsync();
        var competenciaId = await CriarCompetenciaComImrAsync("2036-01");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var json = await sollo.GetStringAsync($"/api/v1/competencias/{competenciaId}");

        json.ShouldContain("\"valoresRestritos\":true");
    }

    // ---------- Parâmetro desligado (padrão, D24) ----------

    [FactSkipSemBanco]
    public async Task Com_o_padrao_desligado_a_sollo_ve_imr_e_totais_antes_de_fechada()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var competenciaId = await CriarCompetenciaComImrAsync("2037-01"); // Rascunho
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var json = await sollo.GetStringAsync($"/api/v1/competencias/{competenciaId}");
        json.ShouldContain("\"valoresRestritos\":false");

        var detalhe = await sollo.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
        detalhe!.ValoresRestritos.ShouldBeFalse();
        detalhe.Imr.ShouldNotBeNull(); // os mesmos 12 pontos que a fiscalização vê
        detalhe.Imr.Pontos.ShouldBe(12);
        detalhe.Totais.ShouldBe(TotaisDaLinha);

        (await sollo.GetAsync($"/api/v1/competencias/{competenciaId}/medicao/totais")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var imr = await sollo.GetFromJsonAsync<ImrDto>($"/api/v1/competencias/{competenciaId}/imr", ApiFixture.Json);
        imr!.PontosTotal.ShouldBe(12);

        var pendenciaId = await GravarPendenciaComValoresAsync(competenciaId);
        var pendencias = (await sollo.GetFromJsonAsync<List<PendenciaDto>>($"/api/v1/competencias/{competenciaId}/pendencias", ApiFixture.Json))!;
        var pendencia = pendencias.Single(p => p.Id == pendenciaId);
        (pendencia.PontosImr, pendencia.GlosaSugerida).ShouldBe(((int?)5, (decimal?)193.55m));

        var lista = await sollo.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json);
        var resumo = lista!.Single(c => c.Id == competenciaId);
        resumo.ValoresRestritos.ShouldBeFalse();
        resumo.Totais.ShouldBe(TotaisDaLinha);
    }

    [TheorySkipSemBanco]
    [InlineData("2038-01", StatusCompetencia.Rascunho)]
    [InlineData("2038-02", StatusCompetencia.EmConferencia)]
    [InlineData("2038-03", StatusCompetencia.EmSaneamento)]
    [InlineData("2038-04", StatusCompetencia.Fechada)]
    public async Task ValoresRestritos_e_false_para_todos_os_perfis_com_o_parametro_desligado(string mes, StatusCompetencia status)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var competenciaId = await CriarCompetenciaComImrAsync(mes);
        await DefinirStatusAsync(competenciaId, status);

        foreach (var email in TodosOsPerfis)
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

            var detalhe = await cliente.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
            detalhe!.ValoresRestritos.ShouldBeFalse($"detalhe, {email}, {status}");
            detalhe.Imr.ShouldNotBeNull($"imr, {email}, {status}");

            var lista = await cliente.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json);
            lista!.Single(c => c.Id == competenciaId).ValoresRestritos.ShouldBeFalse($"lista, {email}, {status}");

            (await cliente.GetAsync($"/api/v1/competencias/{competenciaId}/medicao/totais")).StatusCode
                .ShouldBe(HttpStatusCode.OK, $"totais, {email}, {status}");
            (await cliente.GetAsync($"/api/v1/competencias/{competenciaId}/imr")).StatusCode
                .ShouldBe(HttpStatusCode.OK, $"imr, {email}, {status}");
        }
    }

    // ---------- O parâmetro em si (GET/PUT /parametros e jsonb) ----------

    [FactSkipSemBanco]
    public async Task Gestor_liga_e_desliga_o_parametro_pela_api()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var url = $"/api/v1/contratos/{contratoId}/parametros";
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        (await gestor.GetFromJsonAsync<ParametrosDto>(url, ApiFixture.Json))!.RestringirValoresSollo.ShouldBeFalse();

        await using var restricao = await LigarRestricaoAsync();

        var json = await gestor.GetStringAsync(url);
        json.ShouldContain("\"restringirValoresSollo\":true");
    }

    [FactSkipSemBanco]
    public async Task Parametros_gravados_sem_o_campo_sao_lidos_como_desligado()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        await using var restricao = await LigarRestricaoAsync();

        // Simula um contrato gravado antes de o campo existir: tira a chave do jsonb.
        await fixture.NoBancoAsync(db => db.Database.ExecuteSqlRawAsync(
            "UPDATE contrato SET parametros = parametros - 'restringirValoresSollo'"));

        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var parametros = await fiscal.GetFromJsonAsync<ParametrosDto>($"/api/v1/contratos/{contratoId}/parametros", ApiFixture.Json);
        parametros!.RestringirValoresSollo.ShouldBeFalse();
    }

    // ---------- Apoio ----------

    private async Task DefinirRestricaoAsync(bool restringir)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var url = $"/api/v1/contratos/{contratoId}/parametros";
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var atuais = (await gestor.GetFromJsonAsync<ParametrosDto>(url, ApiFixture.Json)).ShouldNotBeNull();
        var resposta = await gestor.PutAsJsonAsync(url, atuais with { RestringirValoresSollo = restringir }, ApiFixture.Json);
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>Liga o parâmetro e devolve algo que o desliga de novo no fim do teste (o padrão é desligado).</summary>
    private async Task<RestricaoTemporaria> LigarRestricaoAsync()
    {
        await DefinirRestricaoAsync(true);
        return new RestricaoTemporaria(() => DefinirRestricaoAsync(false));
    }

    private sealed class RestricaoTemporaria(Func<Task> restaurar) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => new(restaurar());
    }

    private Task DefinirStatusAsync(Guid competenciaId, StatusCompetencia status) =>
        fixture.NoBancoAsync(db => db.Competencias
            .Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status)));

    /// <summary>Uma R01 sem colaborador com 5 pontos de IMR e 193,55 de glosa sugerida, direto no banco.</summary>
    private Task<Guid> GravarPendenciaComValoresAsync(Guid competenciaId) =>
        fixture.NoBancoAsync(async db =>
        {
            var pendencia = new Pendencia
            {
                CompetenciaId = competenciaId, Regra = RegraId.R01, Severidade = Severidade.Pendencia,
                Datas = [new DateOnly(2026, 11, 5)], Titulo = "Título fictício", Texto = "Texto fictício.", SecaoOficio = 3,
                PontosImr = 5, IndicadorImr = IndicadorImr.Cobertura, GlosaSugerida = 193.55m,
                CriadaEm = DateTimeOffset.UtcNow, AtualizadaEm = DateTimeOffset.UtcNow,
            };
            db.Pendencias.Add(pendencia);
            await db.SaveChangesAsync();
            return pendencia.Id;
        });

    /// <summary>Totais da única linha fictícia gravada por <see cref="CriarCompetenciaComImrAsync"/>.</summary>
    private static readonly TotaisCompetenciaDto TotaisDaLinha = new(1000m, 900m, 100m);

    /// <summary>
    /// Cria a competência pela API (como Fiscal: na Fase 1 a Sollo não cria) e grava, direto no banco, 2 ocorrências
    /// de cobertura no IMR e uma linha de medição fictícia (E 1000, P 900, glosa 100; CPF 104.* derivado do mês).
    /// </summary>
    private async Task<Guid> CriarCompetenciaComImrAsync(string mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        if (resposta.StatusCode == HttpStatusCode.Conflict)
        {
            // Já criada por outro teste da mesma execução: reaproveita.
            var lista = await fiscal.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json);
            return lista!.Single(c => c.Mes == mes).Id;
        }

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var criada = await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json);

        await fixture.NoBancoAsync(async db =>
        {
            db.ItensImr.Add(new ItemImr
            {
                CompetenciaId = criada!.Id,
                Indicador = IndicadorImr.Cobertura,
                PontosPorOcorrencia = 6,
                Ocorrencias = 2,
                Origem = OrigemItemImr.Automatico,
            });

            var colaborador = new Colaborador(contratoId, $"104.{mes[1..4]}.0{mes[5..]}-XX", $"PESSOA FICTICIA {mes}", null);
            db.Colaboradores.Add(colaborador);
            db.LinhasMedicao.Add(new LinhaMedicao
            {
                CompetenciaId = criada.Id, ColaboradorId = colaborador.Id,
                CargoId = (await db.Cargos.FirstAsync(c => c.ContratoId == contratoId)).Id,
                LinhaPlanilha = 1, ValorPosto = 1000m, TotalPosto = 900m, Glosa = 100m, DiasFaturados = 30m,
            });
            await db.SaveChangesAsync();
            return 0;
        });

        return criada!.Id;
    }
}
