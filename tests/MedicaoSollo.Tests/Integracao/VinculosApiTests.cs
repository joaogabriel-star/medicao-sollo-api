using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Passo 5d: rotas de vínculos da planilha e de páginas anexas (docs/02 seção 3.5-A). Dados fictícios.
/// Meses 2070-xx e CPFs 100.000.7xx-XX e 100.000.8xx-XX, só desta classe. Cobre a Sollo com solloOperaEnvio ligado e desligado.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class VinculosApiTests(ApiFixture fixture)
{
    private sealed record Base(
        Guid ContratoId, Guid CompetenciaId, Guid ArquivoPlanilhaId, Guid ArquivoPontoId, string ShaPonto,
        Guid AlfaId, Guid BetaId, Guid LinhaA, Guid LinhaB, Guid LinhaC, Guid PaginaA, Guid PaginaB, Guid PaginaC);

    // ---------- Planilha ----------

    [FactSkipSemBanco]
    public async Task Lista_vinculos_ordenada_com_filtro_e_sugestoes()
    {
        var b = await PrepararAsync("2070-01", 1);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var todos = await ListarVinculosAsync(fiscal, b);
        todos.Select(v => v.LinhaPlanilha).ToArray().ShouldBe(new[] { 10, 11, 12 });
        todos.Select(v => v.Status).ToArray().ShouldBe(new[] { StatusVinculo.Confirmado, StatusVinculo.Sugerido, StatusVinculo.SemSugestao });
        todos[0].Colaborador!.Id.ShouldBe(b.AlfaId);
        todos[1].Colaborador!.Id.ShouldBe(b.BetaId); // o sugerido
        todos[1].Sugestoes.Single().Similaridade.ShouldBe(0.9m);
        todos[1].Sugestoes.Single().CpfMascarado.ShouldNotBeNullOrEmpty();
        todos[2].Colaborador.ShouldBeNull();
        todos[2].Sugestoes.ShouldBeEmpty();

        var sugeridos = await fiscal.GetFromJsonAsync<List<VinculoLinhaPlanilhaDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos?status=Sugerido", ApiFixture.Json);
        sugeridos!.Single().LinhaPlanilha.ShouldBe(11);
    }

    [FactSkipSemBanco]
    public async Task Leitura_ve_e_competencia_inexistente_e_404()
    {
        var b = await PrepararAsync("2070-02", 2);
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        (await leitura.GetAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await leitura.GetAsync($"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await leitura.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}/planilha/vinculos")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [FactSkipSemBanco]
    public async Task Sollo_so_ve_vinculos_e_paginas_com_solloOperaEnvio_ligado()
    {
        var b = await PrepararAsync("2070-03", 3);
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        (await sollo.GetAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await sollo.GetAsync($"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await sollo.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}/planilha/vinculos")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            (await sollo.GetAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos")).StatusCode.ShouldBe(HttpStatusCode.OK);
            (await sollo.GetAsync($"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas")).StatusCode.ShouldBe(HttpStatusCode.OK);

            // Ler pode; confirmar continua só com O F G (policy Coseg), mesmo ligado.
            (await sollo.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaB}",
                new { colaboradorId = b.BetaId })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    [FactSkipSemBanco]
    public async Task Confirmar_vinculo_grava_o_nome_alternativo_e_devolve_o_item()
    {
        var b = await PrepararAsync("2070-04", 4);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaB}",
            new { colaboradorId = b.BetaId });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await resposta.Content.ReadFromJsonAsync<VinculoLinhaPlanilhaDto>(ApiFixture.Json))!;
        dto.Id.ShouldBe(b.LinhaB);
        dto.Status.ShouldBe(StatusVinculo.Confirmado);
        dto.Colaborador!.Id.ShouldBe(b.BetaId);

        var alternativos = await fixture.NoBancoAsync(async db =>
            (await db.Colaboradores.AsNoTracking().SingleAsync(c => c.Id == b.BetaId)).NomesAlternativos);
        alternativos.ToArray().ShouldBe(new[] { "BETA F DA PLANILHA" }); // sem pontuação (seção 3.5-A, item 1)

        var linha = await fixture.NoBancoAsync(db => db.LancamentosPlanilha.AsNoTracking().SingleAsync(l => l.Id == b.LinhaB));
        linha.ConfirmadoPorId.ShouldNotBeNull();
        linha.ConfirmadoEm.ShouldNotBeNull();
    }

    [FactSkipSemBanco]
    public async Task Colaborador_ja_confirmado_em_outra_linha_da_planilha_da_422_sem_dados_pessoais()
    {
        var b = await PrepararAsync("2070-05", 5);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // Alfa já está confirmado na linha 10; a linha 12 tenta confirmá-lo também.
        var resposta = await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaC}",
            new { colaboradorId = b.AlfaId });

        resposta.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var texto = await resposta.Content.ReadAsStringAsync();
        texto.ShouldContain("linha 10");
        texto.ShouldNotContain("ALFA");

        // Reconfirmar a própria linha é permitido (idempotente).
        (await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaA}",
            new { colaboradorId = b.AlfaId })).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>
    /// Duas confirmações simultâneas do mesmo colaborador em linhas diferentes: uma vence (200) e a outra recebe 422,
    /// seja pela checagem prévia, seja pelo índice único (corrida). Nunca 500.
    /// </summary>
    [FactSkipSemBanco]
    public async Task Confirmacoes_simultaneas_do_mesmo_colaborador_dao_200_e_422()
    {
        var b = await PrepararAsync("2070-10", 10);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");

        var respostas = await Task.WhenAll(
            fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaB}", new { colaboradorId = b.BetaId }),
            operador.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaC}", new { colaboradorId = b.BetaId }));

        respostas.Select(r => r.StatusCode).OrderBy(s => (int)s).ToArray()
            .ShouldBe(new[] { HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity });

        var confirmadas = await fixture.NoBancoAsync(db => db.LancamentosPlanilha.AsNoTracking()
            .CountAsync(l => l.CompetenciaId == b.CompetenciaId && l.ColaboradorId == b.BetaId && l.StatusVinculo == StatusVinculo.Confirmado));
        confirmadas.ShouldBe(1);
    }

    [FactSkipSemBanco]
    public async Task Confirmar_vinculo_valida_o_corpo_e_as_permissoes()
    {
        var b = await PrepararAsync("2070-06", 6);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        var rota = $"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaB}";

        (await fiscal.PutAsJsonAsync(rota, new { colaboradorId = (Guid?)null })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync(rota, new { colaboradorId = Guid.NewGuid() })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{Guid.NewGuid()}",
            new { colaboradorId = b.BetaId })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await leitura.PutAsJsonAsync(rota, new { colaboradorId = b.BetaId })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- Páginas anexas ----------

    [FactSkipSemBanco]
    public async Task Lista_paginas_com_filtros_de_status_e_colaborador()
    {
        var b = await PrepararAsync("2070-07", 7);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var rota = $"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas";

        var todas = (await fiscal.GetFromJsonAsync<List<PaginaAnexaDto>>(rota, ApiFixture.Json))!;
        todas.Select(p => p.PaginaInicial).ToArray().ShouldBe(new[] { 300, 301, 303 });
        todas[0].ColaboradorSugerido!.Id.ShouldBe(b.AlfaId);
        todas[0].OrigemSugestao.ShouldBe(OrigemSugestao.Cpf);
        todas[1].PaginaFinal.ShouldBe(302);
        todas[2].OrigemSugestao.ShouldBeNull();

        var semSugestao = (await fiscal.GetFromJsonAsync<List<PaginaAnexaDto>>($"{rota}?status=SemSugestao", ApiFixture.Json))!;
        semSugestao.Single().Id.ShouldBe(b.PaginaC);

        var deAlfa = (await fiscal.GetFromJsonAsync<List<PaginaAnexaDto>>($"{rota}?colaboradorId={b.AlfaId}", ApiFixture.Json))!;
        deAlfa.Single().Id.ShouldBe(b.PaginaA);
    }

    [FactSkipSemBanco]
    public async Task Confirmar_pagina_troca_o_colaborador_e_guarda_a_decisao_de_cada_pagina()
    {
        var b = await PrepararAsync("2070-08", 8);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // O item 301-302 estava sugerido para Beta; a fiscalização troca para Alfa e informa o tipo.
        var resposta = await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas/{b.PaginaB}",
            new { colaboradorId = b.AlfaId, tipoAnexo = "AtestadoMedico", descartar = false });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await resposta.Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!;
        dto.Status.ShouldBe(StatusVinculo.Confirmado);
        dto.Colaborador!.Id.ShouldBe(b.AlfaId);
        dto.ColaboradorSugerido!.Id.ShouldBe(b.BetaId); // a sugestão original continua visível
        dto.TipoAnexo.ShouldBe(TipoAnexo.AtestadoMedico);

        var decisoes = await DecisoesAsync(b);
        decisoes.Select(d => d.Pagina).ToArray().ShouldBe(new[] { 301, 302 });
        decisoes.ShouldAllBe(d => d.ColaboradorId == b.AlfaId && !d.Descartada && d.TipoAnexo == TipoAnexo.AtestadoMedico);

        // Trocar de novo atualiza as mesmas decisões (não duplica).
        (await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas/{b.PaginaB}",
            new { colaboradorId = b.BetaId, tipoAnexo = (string?)null, descartar = false })).StatusCode.ShouldBe(HttpStatusCode.OK);
        var depois = await DecisoesAsync(b);
        depois.Count.ShouldBe(2);
        depois.ShouldAllBe(d => d.ColaboradorId == b.BetaId && d.TipoAnexo == null);
    }

    [FactSkipSemBanco]
    public async Task Descartar_pagina_guarda_a_decisao_e_valida_o_corpo()
    {
        var b = await PrepararAsync("2070-09", 9);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        var rota = $"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas/{b.PaginaC}";

        (await fiscal.PutAsJsonAsync(rota, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = false }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync(rota, new { colaboradorId = b.AlfaId, tipoAnexo = (string?)null, descartar = true }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync(rota, new { colaboradorId = Guid.NewGuid(), tipoAnexo = (string?)null, descartar = false }))
            .StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await leitura.PutAsJsonAsync(rota, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = true }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var resposta = await fiscal.PutAsJsonAsync(rota, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = true });
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dto = (await resposta.Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!;
        dto.Status.ShouldBe(StatusVinculo.Descartado);
        dto.Colaborador.ShouldBeNull();

        var decisoes = await DecisoesAsync(b);
        decisoes.Single().Pagina.ShouldBe(303);
        decisoes.Single().Descartada.ShouldBeTrue();
    }

    // ---------- B2 (3c-C): avisos resolvidos somem na leitura ----------

    [FactSkipSemBanco]
    public async Task Avisos_resolvidos_na_T03_saem_do_detalhe_sem_reprocessar()
    {
        var b = await PrepararAsync("2070-11", 11);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        await fixture.NoBancoAsync(async db =>
        {
            ErroImportacao Aviso(ArquivoErroImportacao arquivo, string local, string codigo) =>
                new() { Arquivo = arquivo, Local = local, Codigo = codigo, Mensagem = "Fictício." };
            db.Processamentos.Add(new Processamento
            {
                CompetenciaId = b.CompetenciaId, ArquivoPlanilhaId = b.ArquivoPlanilhaId, ArquivoPontoId = b.ArquivoPontoId,
                ExecutadoPorId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id,
                ExecutadoEm = DateTimeOffset.UtcNow, Sucesso = true,
                Avisos =
                [
                    Aviso(ArquivoErroImportacao.Planilha, "Planilha linha 11, coluna NOME", "PLAN_NOME_SEM_VINCULO"),
                    Aviso(ArquivoErroImportacao.Planilha, "Planilha linha 12, coluna NOME", "PLAN_NOME_SEM_VINCULO"),
                    Aviso(ArquivoErroImportacao.Planilha, "Planilha linha 11, coluna CARGO", "PLAN_CARGO_DESCONHECIDO"),
                    Aviso(ArquivoErroImportacao.Ponto, "Ponto pág. 303", "PONTO_PAGINA_SEM_DONO"),
                ],
            });
            return await db.SaveChangesAsync();
        });

        async Task<string[]> AvisosAsync() =>
            (await fiscal.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{b.CompetenciaId}", ApiFixture.Json))!
                .UltimoProcessamento!.AvisosImportacao.Select(a => $"{a.Codigo} {a.Local}").ToArray();

        (await AvisosAsync()).Length.ShouldBe(4);

        (await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{b.LinhaB}",
            new { colaboradorId = b.BetaId })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fiscal.PutAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas/{b.PaginaC}",
            new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = true })).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Sai: linha 11 confirmada e página 303 descartada. Fica: linha 12 (sem vínculo) e o cargo (depende do arquivo).
        (await AvisosAsync()).ShouldBe(new[]
        {
            "PLAN_NOME_SEM_VINCULO Planilha linha 12, coluna NOME",
            "PLAN_CARGO_DESCONHECIDO Planilha linha 11, coluna CARGO",
        });

        // O processamento gravado não muda.
        (await fixture.NoBancoAsync(db => db.Processamentos.AsNoTracking().SingleAsync(p => p.CompetenciaId == b.CompetenciaId)))
            .Avisos.Count.ShouldBe(4);
    }

    // ---------- 3c-C: B6 (devolver) e B4 (?tipo= e ?q=) ----------

    [FactSkipSemBanco]
    public async Task Devolver_desfaz_o_descarte_e_tira_o_dono_e_fica_guardado()
    {
        var b = await PrepararAsync("2070-12", 12);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        var rotaC = $"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas/{b.PaginaC}";
        var rotaA = $"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas/{b.PaginaA}";

        // 400: devolver sozinho.
        (await fiscal.PutAsJsonAsync(rotaC, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = true, devolver = true }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync(rotaC, new { colaboradorId = b.AlfaId, tipoAnexo = (string?)null, descartar = false, devolver = true }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync(rotaC, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = false, datas = new[] { "2070-12-03" }, devolver = true }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await leitura.PutAsJsonAsync(rotaC, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = false, devolver = true }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Desfazer descarte.
        (await fiscal.PutAsJsonAsync(rotaC, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = true }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var resposta = await fiscal.PutAsJsonAsync(rotaC, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = false, devolver = true });
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await resposta.Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!.Status.ShouldBe(StatusVinculo.SemSugestao);

        // "Não é deste colaborador": a confirmada (e a sugestão) saem.
        (await fiscal.PutAsJsonAsync(rotaA, new { colaboradorId = b.AlfaId, tipoAnexo = "AtestadoMedico", descartar = false }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        var devolvida = (await (await fiscal.PutAsJsonAsync(rotaA, new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = false, devolver = true }))
            .Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!;
        devolvida.Status.ShouldBe(StatusVinculo.SemSugestao);
        devolvida.Colaborador.ShouldBeNull();
        devolvida.ColaboradorSugerido.ShouldBeNull();
        devolvida.TipoAnexo.ShouldBeNull();

        // Guardada por página: o reprocessamento não traz de volta a sugestão recusada.
        var decisoes = await DecisoesAsync(b);
        decisoes.Select(d => d.Pagina).ToArray().ShouldBe(new[] { 300, 303 });
        decisoes.ShouldAllBe(d => d.Devolvida && !d.Descartada && d.ColaboradorId == null);

        // E aparece de novo entre as sem dono.
        var semDono = await fiscal.GetFromJsonAsync<List<PaginaAnexaDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas?status=SemSugestao", ApiFixture.Json);
        semDono!.Select(p => p.PaginaInicial).ToArray().ShouldBe(new[] { 300, 303 });
    }

    [FactSkipSemBanco]
    public async Task Paginas_filtram_por_tipo_e_buscam_entre_as_sem_dono()
    {
        var b = await PrepararAsync("2075-01", 13); // 2070 já está todo em uso nesta classe; 2075 é só dela
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        await fixture.NoBancoAsync(async db =>
        {
            (await db.PaginasAnexas.SingleAsync(p => p.Id == b.PaginaB)).DefinirDeteccao("Atestado médico", TipoAnexo.AtestadoMedico);
            (await db.PaginasAnexas.SingleAsync(p => p.Id == b.PaginaC)).DefinirDeteccao("Declaração de comparecimento", TipoAnexo.DeclaracaoComparecimento);
            return await db.SaveChangesAsync();
        });
        var rota = $"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas";

        async Task<int[]> PaginasAsync(string filtro) =>
            (await fiscal.GetFromJsonAsync<List<PaginaAnexaDto>>($"{rota}?{filtro}", ApiFixture.Json))!.Select(p => p.PaginaInicial).ToArray();

        (await PaginasAsync("tipo=AtestadoMedico")).ShouldBe(new[] { 301 });
        (await PaginasAsync("tipo=AtestadoComparecimento")).ShouldBe(new[] { 303 }); // comparecimento inclui a declaração
        (await PaginasAsync("status=SemSugestao&q=303")).ShouldBe(new[] { 303 });
        (await PaginasAsync("status=SemSugestao&q=comparecimento")).ShouldBe(new[] { 303 });
        (await PaginasAsync("status=SemSugestao&q=medico")).ShouldBeEmpty(); // a 301 tem dono sugerido: fora da busca

        var dto = (await fiscal.GetFromJsonAsync<List<PaginaAnexaDto>>($"{rota}?tipo=AtestadoMedico", ApiFixture.Json))!.Single();
        dto.TituloDetectado.ShouldBe("Atestado médico");
        dto.TipoDetectado.ShouldBe(TipoAnexo.AtestadoMedico);

        (await fiscal.GetAsync($"{rota}?q=303")).StatusCode.ShouldBe(HttpStatusCode.BadRequest); // q só com status=SemSugestao
        (await fiscal.GetAsync($"{rota}?tipo=Inexistente")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    // ---------- Apoio ----------

    private async Task<List<VinculoLinhaPlanilhaDto>> ListarVinculosAsync(HttpClient cliente, Base b) =>
        (await cliente.GetFromJsonAsync<List<VinculoLinhaPlanilhaDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos", ApiFixture.Json))!;

    private Task<List<DecisaoPaginaAnexa>> DecisoesAsync(Base b) =>
        fixture.NoBancoAsync(db => db.DecisoesPaginasAnexas.AsNoTracking()
            .Where(d => d.ContratoId == b.ContratoId && d.Sha256Pdf == b.ShaPonto)
            .OrderBy(d => d.Pagina)
            .ToListAsync());

    /// <summary>
    /// Competência (pela API) e, direto no banco: planilha e PDF fictícios, dois colaboradores, três linhas
    /// (10 confirmada em Alfa, 11 sugerida a Beta, 12 sem sugestão) e três itens de página
    /// (300 sugerida a Alfa pelo CPF, 301-302 sugerida a Beta pelo nome, 303 sem sugestão).
    /// </summary>
    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
        var sha = new string((char)('a' + n), 64);

        return await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            ArquivoImportado Arquivo(TipoArquivo tipo, string extensao, string hash) => new()
            {
                CompetenciaId = competenciaId, Tipo = tipo, NomeOriginal = $"ficticio{extensao}",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio{extensao}", TamanhoBytes = 1, Sha256 = hash,
                EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };

            var planilha = Arquivo(TipoArquivo.PlanilhaMedicao, ".xlsx", new string('0', 64));
            var ponto = Arquivo(TipoArquivo.PontoPdf, ".pdf", sha);
            var alfa = new Colaborador(contratoId, $"100.000.7{n:00}-XX", $"ALFA FICTICIA {mes}", new DateOnly(2025, 1, 10));
            var beta = new Colaborador(contratoId, $"100.000.8{n:00}-XX", $"BETA EXEMPLAR {mes}", new DateOnly(2025, 2, 3));
            db.ArquivosImportados.AddRange(planilha, ponto);
            db.Colaboradores.AddRange(alfa, beta);

            LancamentoPlanilha Linha(int numero, string nome, Action<LancamentoPlanilha> vincular)
            {
                var l = new LancamentoPlanilha
                {
                    CompetenciaId = competenciaId, ArquivoId = planilha.Id, LinhaPlanilha = numero,
                    NomeNaPlanilha = nome, NomeNormalizado = nome.ToUpperInvariant(),
                };
                vincular(l);
                return l;
            }

            var linhaA = Linha(10, "ALFA F. DA PLANILHA", l => l.VincularAutomaticamente(alfa.Id));
            var linhaB = Linha(11, "BETA F. DA PLANILHA", l => l.Sugerir([new SugestaoVinculo { ColaboradorId = beta.Id, Similaridade = 0.9m }]));
            var linhaC = Linha(12, "GAMA F. DA PLANILHA", l => l.Sugerir([]));
            db.LancamentosPlanilha.AddRange(linhaA, linhaB, linhaC);

            var paginaA = new PaginaAnexa(competenciaId, ponto.Id, 300, 300);
            paginaA.Sugerir(alfa.Id, OrigemSugestao.Cpf);
            var paginaB = new PaginaAnexa(competenciaId, ponto.Id, 301, 302);
            paginaB.Sugerir(beta.Id, OrigemSugestao.Nome);
            var paginaC = new PaginaAnexa(competenciaId, ponto.Id, 303, 303);
            db.PaginasAnexas.AddRange(paginaA, paginaB, paginaC);

            await db.SaveChangesAsync();
            return new Base(contratoId, competenciaId, planilha.Id, ponto.Id, sha, alfa.Id, beta.Id,
                linhaA.Id, linhaB.Id, linhaC.Id, paginaA.Id, paginaB.Id, paginaC.Id);
        });
    }
}
