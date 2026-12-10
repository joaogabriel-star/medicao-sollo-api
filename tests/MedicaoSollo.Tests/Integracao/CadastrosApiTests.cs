using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Tests.Integracao;

[Collection(ColecaoApi.Nome)]
public sealed class CadastrosApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Contrato_vem_completo_conforme_o_docs_02()
    {
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var json = await leitura.GetStringAsync("/api/v1/contratos");
        var contratos = await leitura.GetFromJsonAsync<List<ContratoDto>>("/api/v1/contratos", ApiFixture.Json);

        var c = contratos!.Single(x => x.Numero == "22/2025");
        c.Contratante.ShouldBe("Ministério das Cidades");
        c.Contratada.ShouldBe("Sollo Serviços Ltda.");
        c.CnpjContratada.ShouldBe("24.921.066/0001-82");
        c.Objeto.ShouldBe("Apoio administrativo, 280 postos");
        c.VigenciaInicio.ShouldBe(new DateOnly(2025, 12, 31));
        c.VigenciaFim.ShouldBe(new DateOnly(2026, 12, 30));
        json.ShouldContain("\"cnpjContratada\"");
        json.ShouldContain("\"vigenciaInicio\":\"2025-12-31\"");

        // Leitura não cria competência: acoesPermitidas vazio (v0.7, revisão de 03/12).
        c.AcoesPermitidas.ShouldBeEmpty();
        json.ShouldContain("\"acoesPermitidas\":[]");

        // Record compara listas por referência: compara a lista pelo conteúdo e o resto pelo record.
        var unico = await leitura.GetFromJsonAsync<ContratoDto>($"/api/v1/contratos/{c.Id}", ApiFixture.Json);
        unico!.AcoesPermitidas.ToArray().ShouldBe(c.AcoesPermitidas.ToArray());
        (unico with { AcoesPermitidas = c.AcoesPermitidas }).ShouldBe(c);
    }

    [FactSkipSemBanco]
    public async Task Cargos_trazem_requisitos_do_anexo_I_e_aliases_do_docs_01()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        // ShouldNotBeNull falha o teste com mensagem clara se a API devolver "null" e devolve o valor já não nulo.
        var cargos = (await leitura.GetFromJsonAsync<List<CargoDto>>($"/api/v1/contratos/{contratoId}/cargos", ApiFixture.Json))
            .ShouldNotBeNull();

        var ate = cargos.Single(c => c.Nome == "Assistente Técnico Especializado");
        ate.Requisitos.Escolaridade.ShouldBe(Escolaridade.PosGraduacao);
        ate.Requisitos.ExperienciaMesesMin.ShouldBe(60);
        ate.Requisitos.ExperienciaAdmPublicaMesesMin.ShouldBe(6);
        ate.Requisitos.Cursos.ShouldNotBeEmpty();

        var tecnico = cargos.Single(c => c.Nome == "Técnico em Secretariado");
        tecnico.Requisitos.Escolaridade.ShouldBe(Escolaridade.Tecnico);
        tecnico.Requisitos.ExigeRegistroProfissional.ShouldBeTrue();
        tecnico.Aliases.ShouldContain("TEC SECRETARIADO");

        cargos.Single(c => c.Nome == "Secretário Executivo I").Aliases.ShouldContain("SECRETARIA EXECUTIVA");
        cargos.Single(c => c.Nome == "Secretário Executivo II – Bilíngue").Aliases.ShouldContain("SECRETARIA EXECUTIVA BILINGUE");
        cargos.Single(c => c.Nome == "Encarregado Geral").Aliases.ShouldBe(new[] { "ENCARREGADA GERAL", "ENCARREGADO GERAL" }, ignoreOrder: true);
        cargos.Single(c => c.Nome == "Recepcionista").Requisitos.ExperienciaMesesMin.ShouldBe(6);
    }

    [FactSkipSemBanco]
    public async Task Lista_os_8_cargos_com_valores_vigentes()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var cargos = await gestor.GetFromJsonAsync<List<CargoDto>>($"/api/v1/contratos/{contratoId}/cargos", ApiFixture.Json);

        cargos!.Count.ShouldBe(8);
        cargos.ShouldAllBe(c => c.ValorVigente != null);

        var assistente = cargos.Single(c => c.Nome == "Assistente Administrativo I");
        assistente.ValorVigente!.ValorPosto.ShouldBe(7147.92m);
        assistente.ValorVigente.Remuneracao.ShouldBe(3320.02m);
        assistente.ValorVigente.VaDia.ShouldBe(46.38m);
        assistente.ValorVigente.VigenteDesde.ShouldBe(new DateOnly(2026, 8, 1));
        assistente.Aliases.ShouldContain("ASS. ADMINISTRATIVO");

        // D17: secretariado com VA de R$ 47,00.
        cargos.Single(c => c.Nome == "Técnico em Secretariado").ValorVigente!.VaDia.ShouldBe(47.00m);
        cargos.Single(c => c.Nome == "Secretário Executivo II – Bilíngue").Requisitos.ExigeIdiomaAvancado.ShouldBeTrue();
    }

    [FactSkipSemBanco]
    public async Task Json_dos_cargos_tem_camelCase_e_enum_como_string()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var json = await leitura.GetStringAsync($"/api/v1/contratos/{contratoId}/cargos");

        json.ShouldContain("\"valorVigente\"");
        json.ShouldContain("\"escolaridade\":\"Medio\"");
        json.ShouldContain("\"vigenteDesde\":\"2026-08-01\"");
    }

    [FactSkipSemBanco]
    public async Task Parametros_padrao_do_seed()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var p = await fiscal.GetFromJsonAsync<ParametrosDto>($"/api/v1/contratos/{contratoId}/parametros", ApiFixture.Json);

        p!.DivisorHoraDia.ShouldBe(8.8m);
        (p.Percentuais.DecimoTerceiro + p.Percentuais.Ferias + p.Percentuais.FgtsRescisao + p.Percentuais.GrupoA).ShouldBe(32.82m);
        // C06 (D29): 9 faixas, de 0% a 15%, com 66–74 = 8% (D11).
        p.ImrFaixas.Select(f => (f.De, f.Ate, f.DescontoPercentual)).ToArray().ShouldBe(new (int, int?, decimal)[]
        {
            (0, 25, 0m), (26, 35, 1m), (36, 44, 2m), (45, 54, 4m), (55, 65, 6m),
            (66, 74, 8m), (75, 90, 10m), (91, 100, 12m), (101, null, 15m),
        });
        // D29: os 12 indicadores do modelo oficial, com peso leve (2), médio (5) ou grave (12).
        p.ImrPontos.Count.ShouldBe(12);
        p.ImrPontos[IndicadorImr.Cobertura].ShouldBe(5);
        p.ImrPontos[IndicadorImr.Cracha].ShouldBe(2);
        p.ImrPontos[IndicadorImr.GestaoJornada].ShouldBe(5);
        p.ImrPontos[IndicadorImr.DocumentacaoTrabalhista].ShouldBe(5);
        p.ImrPontos[IndicadorImr.AtrasoVerbas].ShouldBe(12);
        p.ImrPontos[IndicadorImr.ExposicaoInformacao].ShouldBe(12);
        p.ImrPontos[IndicadorImr.DocumentacaoNaoApresentada].ShouldBe(5);
        p.ImrPontos[IndicadorImr.ControlePonto].ShouldBe(5);
        p.ImrPontos[IndicadorImr.PoliticaAssedio].ShouldBe(12);
        p.ImrPontos[IndicadorImr.ReservaVagas].ShouldBe(12);
        p.ImrPontos[IndicadorImr.QualificacaoTecnica].ShouldBe(2);
        p.ImrPontos[IndicadorImr.Lgpd].ShouldBe(12);
        p.ToleranciaSaldoHorasMinutos.ShouldBe(0);
        p.ToleranciaChegadaCoberturaMinutos.ShouldBe(60);
        p.CargosSemCoberturaFerias.Count.ShouldBe(3);
        p.VigenciaGlosaDispensa.ShouldBe("2026-09");
        p.RestringirValoresSollo.ShouldBeFalse(); // D24: a Sollo vê glosa e medição por padrão
        // Etapa 3a (07/12): decisões em aberto com o padrão provisório.
        p.DescontoVaFalta.ShouldBeTrue();                 // Q27.1
        p.MeioPeriodoSemBatidaEhAusencia.ShouldBeTrue();  // Q27.2
        p.DiasLicencaRegistro.ShouldBe(10);               // Q27.3
        p.ImrSobreFaturaPosGlosa.ShouldBeTrue();          // Q18-bis
        p.FeriasIsentasGeramGlosa.ShouldBeFalse();        // Q28
        p.FeriadosExtras.ShouldBeEmpty();
        p.ToleranciaValoresReais.ShouldBe(0.05m);
        p.LimiteJornadaContinuaMinutos.ShouldBe(360);      // v0.8, R12
        p.ToleranciaJornadaContinuaMinutos.ShouldBe(10);   // Q34
    }

    [FactSkipSemBanco]
    public async Task Nova_vigencia_encerra_a_anterior()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var url = $"/api/v1/contratos/{contratoId}/cargos";
        var encarregado = (await gestor.GetFromJsonAsync<List<CargoDto>>(url, ApiFixture.Json))!.Single(c => c.Nome == "Encarregado Geral");

        var resposta = await gestor.PostAsJsonAsync(
            $"{url}/{encarregado.Id}/valores",
            new NovoValorCargoRequest(9500.00m, 4600.00m, 46.38m, new DateOnly(2099, 1, 1)),
            ApiFixture.Json);

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var atualizado = await resposta.Content.ReadFromJsonAsync<CargoDto>(ApiFixture.Json);
        // Hoje ainda vale a vigência de 2026-08, agora com fim em 2098-12-31.
        atualizado!.ValorVigente!.VigenteDesde.ShouldBe(new DateOnly(2026, 8, 1));
        atualizado.ValorVigente.VigenteAte.ShouldBe(new DateOnly(2098, 12, 31));

        // Vigência que começa antes da última: regra de domínio → 422.
        var invalida = await gestor.PostAsJsonAsync(
            $"{url}/{encarregado.Id}/valores",
            new NovoValorCargoRequest(1m, 1m, 1m, new DateOnly(2027, 1, 1)),
            ApiFixture.Json);
        invalida.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        invalida.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [FactSkipSemBanco]
    public async Task Operador_nao_cria_vigencia_de_valores()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");
        var cargo = (await operador.GetFromJsonAsync<List<CargoDto>>($"/api/v1/contratos/{contratoId}/cargos", ApiFixture.Json))!.First();

        var resposta = await operador.PostAsJsonAsync(
            $"/api/v1/contratos/{contratoId}/cargos/{cargo.Id}/valores",
            new NovoValorCargoRequest(1m, 1m, 1m, new DateOnly(2099, 6, 1)),
            ApiFixture.Json);

        resposta.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [FactSkipSemBanco]
    public async Task Lista_de_colaboradores_comeca_vazia_e_paginada()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");

        var pagina = await operador.GetFromJsonAsync<PaginaDto<ColaboradorDto>>(
            $"/api/v1/contratos/{contratoId}/colaboradores?q=maria&page=1&pageSize=10", ApiFixture.Json);

        pagina!.Items.ShouldBeEmpty();
        pagina.Total.ShouldBe(0);
        pagina.Page.ShouldBe(1);
        pagina.PageSize.ShouldBe(10);
    }
}
