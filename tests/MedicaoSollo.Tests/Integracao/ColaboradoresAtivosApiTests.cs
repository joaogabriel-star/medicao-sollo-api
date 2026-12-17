using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// D35 (docs/04 seção 4, M1): colaboradores ativos e cargos. CPFs de <c>CpfFicticio.Gerar("811nn000x")</c>, nomes com
/// "M1 TESTE" (o banco é compartilhado pela coleção; cada teste usa um nn próprio).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ColaboradoresAtivosApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/colaboradores";

    private static string CpfDo(int n, int k = 1) => CpfFicticio.Gerar($"811{n:00}000{k}");

    private async Task<Guid> CargoAsync(HttpClient cliente) =>
        (await cliente.GetFromJsonAsync<List<CargoResumoDto>>("/api/v1/cargos", ApiFixture.Json))!.First().Id;

    [FactSkipSemBanco]
    public async Task Preposta_admite_e_acha_pelo_nome_cpf_e_matricula()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargoId = await CargoAsync(preposta);

        var resposta = await preposta.PostAsJsonAsync(Rota, new
        {
            nome = "Ana M1 Teste Ficticia", cpf = CpfDo(1), matricula = "M1-0001", cargoId, admissao = "2026-12-01",
        });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var dto = (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        dto.Nome.ShouldBe("Ana M1 Teste Ficticia");
        dto.CpfMascarado.ShouldEndWith("XX");
        dto.Matricula.ShouldBe("M1-0001");
        dto.Cargo!.Id.ShouldBe(cargoId);
        dto.Admissao.ShouldBe(new DateOnly(2026, 12, 1));
        dto.Desligamento.ShouldBeNull();
        dto.Ativo.ShouldBeTrue();

        async Task<List<ColaboradorAtivoDto>> Buscar(string q) =>
            (await preposta.GetFromJsonAsync<List<ColaboradorAtivoDto>>($"{Rota}?q={Uri.EscapeDataString(q)}", ApiFixture.Json))!;

        (await Buscar("ana m1 teste")).Single().Id.ShouldBe(dto.Id);
        (await Buscar(CpfFicticio.SoDigitos(CpfDo(1))[..9])).Single().Id.ShouldBe(dto.Id);
        (await Buscar("M1-0001")).Single().Id.ShouldBe(dto.Id);

        // A resposta nunca traz o CPF inteiro.
        var json = await preposta.GetStringAsync($"{Rota}?q=ana%20m1%20teste");
        json.ShouldNotContain(CpfDo(1));
        json.ShouldNotContain(CpfFicticio.SoDigitos(CpfDo(1)));

        // Auditado: a admissão e a leitura da lista, sem o CPF no log.
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "Colaborador" && l.EntidadeId == dto.Id.ToString())
            .ToListAsync());
        logs.ShouldNotBeEmpty();
        logs.ShouldAllBe(l => l.Detalhes == null || !l.Detalhes.Contains(CpfFicticio.SoDigitos(CpfDo(1))));
    }

    [FactSkipSemBanco]
    public async Task Admissao_valida_o_corpo_cpf_e_cargo()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargoId = await CargoAsync(preposta);

        (await preposta.PostAsJsonAsync(Rota, new { nome = "", cpf = CpfDo(2), cargoId, admissao = "2026-12-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsJsonAsync(Rota, new { nome = "Bia M1 Teste", cpf = CpfFicticio.ComDigitoErrado(CpfDo(2)), cargoId, admissao = "2026-12-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsJsonAsync(Rota, new { nome = "Bia M1 Teste", cpf = "111.111.111-11", cargoId, admissao = "2026-12-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PostAsJsonAsync(Rota, new { nome = "Bia M1 Teste", cpf = CpfDo(2), admissao = "2026-12-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // sem cargo
        (await preposta.PostAsJsonAsync(Rota, new { nome = "Bia M1 Teste", cpf = CpfDo(2), cargoId }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // sem admissão
        (await preposta.PostAsJsonAsync(Rota, new { nome = "Bia M1 Teste", cpf = CpfDo(2), cargoId = Guid.NewGuid(), admissao = "2026-12-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // CPF já cadastrado (com ou sem pontuação): 409 com o código e o colaborador mascarado.
        (await preposta.PostAsJsonAsync(Rota, new { nome = "Bia M1 Teste", cpf = CpfDo(2), cargoId, admissao = "2026-12-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.Created);
        var repetido = await preposta.PostAsJsonAsync(Rota, new { nome = "Outra M1 Teste", cpf = CpfFicticio.SoDigitos(CpfDo(2)), cargoId, admissao = "2026-12-01" });
        repetido.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var corpo = await repetido.Content.ReadAsStringAsync();
        corpo.ShouldContain("\"codigo\":\"CPF_EXISTENTE\"");
        corpo.ShouldContain("\"cpfMascarado\":");
        corpo.ShouldNotContain(CpfDo(2));
    }

    [FactSkipSemBanco]
    public async Task Put_corrige_dados_desliga_e_reativa()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargos = (await preposta.GetFromJsonAsync<List<CargoResumoDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var criado = (await (await preposta.PostAsJsonAsync(Rota, new
        {
            nome = "Caio M1 Teste", cpf = CpfDo(3), matricula = "M1-0300", cargoId = cargos[0].Id, admissao = "2026-11-03",
        })).Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        var rota = $"{Rota}/{criado.Id}";

        // Troca nome, matrícula e cargo e desliga.
        var resposta = await preposta.PutAsJsonAsync(rota, new
        {
            nome = "Caio M1 Teste Corrigido", matricula = "M1-0301", cargoId = cargos[1].Id, admissao = "2026-11-03", desligamento = "2026-12-05",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        dto.Nome.ShouldBe("Caio M1 Teste Corrigido");
        dto.Matricula.ShouldBe("M1-0301");
        dto.Cargo!.Id.ShouldBe(cargos[1].Id);
        dto.Desligamento.ShouldBe(new DateOnly(2026, 12, 5));

        var inativos = (await preposta.GetFromJsonAsync<List<ColaboradorAtivoDto>>($"{Rota}?q=caio%20m1&ativo=false", ApiFixture.Json))!;
        inativos.Single().Id.ShouldBe(criado.Id);
        inativos.Single().Ativo.ShouldBeFalse();
        (await preposta.GetFromJsonAsync<List<ColaboradorAtivoDto>>($"{Rota}?q=caio%20m1&ativo=true", ApiFixture.Json))!.ShouldBeEmpty();

        // O log leva só os nomes dos campos.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "Colaborador" && l.EntidadeId == criado.Id.ToString() && l.Acao.Contains("(PUT /"))
            .Select(l => l.Detalhes)
            .SingleAsync()) ?? string.Empty; // sem Detalhes, o ShouldContain abaixo falha
        detalhes.ShouldContain("desligamento");
        detalhes.ShouldNotContain("Corrigido");

        // Reativa (desligamento null) e a matrícula antiga volta a ser a atual.
        var reativado = (await (await preposta.PutAsJsonAsync(rota, new
        {
            nome = "Caio M1 Teste Corrigido", matricula = "M1-0300", cargoId = cargos[1].Id, admissao = "2026-11-03", desligamento = (string?)null,
        })).Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        reativado.Ativo.ShouldBeTrue();
        reativado.Matricula.ShouldBe("M1-0300");

        // 400, 422 e 404.
        (await preposta.PutAsJsonAsync(rota, new { nome = " ", cargoId = cargos[0].Id }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PutAsJsonAsync(rota, new { nome = "Caio", admissao = "2026-11-03", desligamento = "2026-11-02" }))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await preposta.PutAsJsonAsync(rota, new { nome = "Caio", cargoId = Guid.NewGuid() }))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await preposta.PutAsJsonAsync($"{Rota}/{Guid.NewGuid()}", new { nome = "Caio" }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [FactSkipSemBanco]
    public async Task Permissoes_por_papel()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        var cargoId = await CargoAsync(gestor);
        object Admissao(int k) => new { nome = $"Duda M1 Teste {k}", cpf = CpfDo(4, k), cargoId, admissao = "2026-12-01" };

        // A F P leem a lista e os cargos.
        foreach (var cliente in new[] { gestor, fiscal, operador })
        {
            (await cliente.GetAsync(Rota)).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await cliente.GetAsync("/api/v1/cargos")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        // L e S ficam fora das rotas novas.
        foreach (var cliente in new[] { leitura, sollo })
        {
            (await cliente.GetAsync(Rota)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await cliente.GetAsync("/api/v1/cargos")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await cliente.PostAsJsonAsync(Rota, Admissao(1))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // docs/04 4-H: A F P admitem e corrigem (a fiscalização edita o VT no cadastro); o PUT de quem não existe é 404.
        (await fiscal.PostAsJsonAsync(Rota, Admissao(2))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await operador.PutAsJsonAsync($"{Rota}/{Guid.NewGuid()}", new { nome = "X" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await gestor.PostAsJsonAsync(Rota, Admissao(3))).StatusCode.ShouldBe(HttpStatusCode.Created);
        (await leitura.PutAsJsonAsync($"{Rota}/{Guid.NewGuid()}", new { nome = "X" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    /// <summary>docs/04 4-H: VT do colaborador (optante e valor), editável por A F P; o log leva só os nomes dos campos.</summary>
    [FactSkipSemBanco]
    public async Task Vt_do_colaborador_comeca_nao_optante_e_e_editado_por_A_F_P()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var cargoId = await CargoAsync(preposta);

        // Sem os campos: não optante.
        var criado = (await (await preposta.PostAsJsonAsync(Rota, new
        {
            nome = "Eva M1 Teste VT", cpf = CpfDo(5), matricula = "M1-0500", cargoId, admissao = "2026-11-03",
        })).Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        (criado.OptanteVt, criado.VtGo).ShouldBe((false, (decimal?)null));
        var rota = $"{Rota}/{criado.Id}";
        object Corpo(bool? optanteVt, decimal? vtGo) => new
        {
            nome = "Eva M1 Teste VT", matricula = "M1-0500", cargoId, admissao = "2026-11-03", optanteVt, vtGo,
        };

        // Optante sem valor (ou com zero) e valor sem optanteVt: 400.
        (await preposta.PutAsJsonAsync(rota, Corpo(true, null))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PutAsJsonAsync(rota, Corpo(true, 0m))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await preposta.PutAsJsonAsync(rota, Corpo(null, 10m))).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // A fiscalização marca optante, com o valor.
        var optante = await fiscal.PutAsJsonAsync(rota, Corpo(true, 187.45m));
        optante.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await optante.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        (dto.OptanteVt, dto.VtGo).ShouldBe((true, (decimal?)187.45m));

        // O front antigo (sem optanteVt) não mexe no VT.
        var semCampo = await preposta.PutAsJsonAsync(rota, new { nome = "Eva M1 Teste VT", matricula = "M1-0500", cargoId, admissao = "2026-11-03" });
        (await semCampo.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.VtGo.ShouldBe(187.45m);

        // Desmarcar apaga o valor (mesmo que venha um valor junto).
        var desmarcado = (await (await preposta.PutAsJsonAsync(rota, Corpo(false, 187.45m)))
            .Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        (desmarcado.OptanteVt, desmarcado.VtGo).ShouldBe((false, (decimal?)null));

        // Admissão já como optante.
        var admitido = await preposta.PostAsJsonAsync(Rota, new
        {
            nome = "Ivo M1 Teste VT", cpf = CpfDo(5, 2), cargoId, admissao = "2026-11-03", optanteVt = true, vtGo = 99.9m,
        });
        admitido.StatusCode.ShouldBe(HttpStatusCode.Created);
        var admitidoDto = (await admitido.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!;
        (admitidoDto.OptanteVt, admitidoDto.VtGo).ShouldBe((true, (decimal?)99.9m));

        // O log leva os nomes dos campos, nunca o valor.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "Colaborador" && (l.EntidadeId == criado.Id.ToString() || l.EntidadeId == admitidoDto.Id.ToString()))
            .Select(l => l.Detalhes)
            .ToListAsync());
        detalhes.OfType<string>().ShouldContain(d => d.Contains("vtGo") && d.Contains("optanteVt"));
        detalhes.OfType<string>().ShouldAllBe(d => !d.Contains("187.45") && !d.Contains("187,45") && !d.Contains("99.9") && !d.Contains("99,9"));
    }

    [FactSkipSemBanco]
    public async Task Cargos_vem_do_contrato_do_usuario_por_nome()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");

        var cargos = (await preposta.GetFromJsonAsync<List<CargoResumoDto>>("/api/v1/cargos", ApiFixture.Json))!;

        cargos.Count.ShouldBeGreaterThanOrEqualTo(8); // os 8 do seed (outros testes podem criar mais)
        var normalizados = cargos.Select(c => MedicaoSollo.Domain.Comum.TextoNormalizado.Normalizar(c.Nome)).ToList();
        normalizados.ShouldBe(normalizados.Order(StringComparer.Ordinal).ToList());
    }
}
