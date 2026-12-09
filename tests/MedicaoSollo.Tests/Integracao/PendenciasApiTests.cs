using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// GET /competencias/{id}/pendencias e GET /pendencias/{id} (docs/02 seção 3.8). Meses 2095-xx e CPFs 105.* são só
/// desta classe. A restrição de pontosImr e glosaSugerida para a Sollo está em <see cref="RestricaoValoresSolloTests"/>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PendenciasApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Lista_vem_ordenada_por_colaborador_data_e_regra_com_os_sem_colaborador_no_fim()
    {
        var b = await PrepararAsync("2095-01", 1);
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var lista = (await leitura.GetFromJsonAsync<List<PendenciaDto>>($"/api/v1/competencias/{b.CompetenciaId}/pendencias", ApiFixture.Json))!;

        // ALFA: R01 dia 5, R08 dia 5, R01 dia 9; BETA: R11 dia 4 (o nome vem antes da data); sem colaborador: manual.
        lista.Select(p => p.Id).ToArray().ShouldBe(new[] { b.AlfaR01Dia5, b.AlfaR08Dia5, b.AlfaR01Dia9, b.BetaR11, b.Manual });
        var alfa = lista[0].Colaborador.ShouldNotBeNull();
        (alfa.Id, alfa.Nome).ShouldBe((b.Alfa, "ALFA FICTICIA 2095-01"));
        // Máscara do projeto (Cpf.Mascarar, D8): os 2 últimos caracteres viram "XX". O CPF fictício já termina assim.
        alfa.CpfMascarado.ShouldBe("105.000.001-XX");
        lista[^1].Colaborador.ShouldBeNull();
    }

    [TheorySkipSemBanco]
    [InlineData("2095-02", 2, "?status=Respondida", 1)]
    [InlineData("2095-03", 3, "?regra=R01", 2)]
    [InlineData("2095-04", 4, "?severidade=Aviso", 1)]
    [InlineData("2095-05", 5, "?regra=R01&status=Aberta", 1)]
    [InlineData("2095-06", 6, "?status=Sanada", 0)]
    public async Task Filtros_da_lista(string mes, int n, string filtro, int esperado)
    {
        var b = await PrepararAsync(mes, n);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var lista = await fiscal.GetFromJsonAsync<List<PendenciaDto>>($"/api/v1/competencias/{b.CompetenciaId}/pendencias{filtro}", ApiFixture.Json);

        lista!.Count.ShouldBe(esperado);
    }

    [FactSkipSemBanco]
    public async Task Filtro_por_colaborador()
    {
        var b = await PrepararAsync("2095-07", 7);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var lista = await fiscal.GetFromJsonAsync<List<PendenciaDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/pendencias?colaboradorId={b.Beta}", ApiFixture.Json);

        lista!.Select(p => p.Id).ToArray().ShouldBe(new[] { b.BetaR11 });
    }

    [FactSkipSemBanco]
    public async Task Detalhe_traz_interacoes_ciente_e_os_valores_para_a_fiscalizacao()
    {
        var b = await PrepararAsync("2095-08", 8);
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var dto = (await gestor.GetFromJsonAsync<PendenciaDto>($"/api/v1/pendencias/{b.AlfaR01Dia5}", ApiFixture.Json))!;

        (dto.Regra, dto.Severidade, dto.Status, dto.SecaoOficio).ShouldBe((RegraId.R01, Severidade.Pendencia, StatusPendencia.Respondida, 3));
        dto.Datas.ToArray().ShouldBe(new[] { new DateOnly(2026, 11, 5) });
        (dto.PontosImr, dto.IndicadorImr, dto.GlosaSugerida).ShouldBe((5, IndicadorImr.Cobertura, 193.55m));
        dto.CienteFiscal.ShouldNotBeNull();
        dto.CienteFiscal.Por.ShouldNotBeNullOrWhiteSpace();

        var interacao = dto.Interacoes.ShouldHaveSingleItem();
        (interacao.Perfil, interacao.Texto, interacao.Anexos.Count).ShouldBe((Perfil.Sollo, "Resposta fictícia.", 0));
        interacao.Autor.ShouldNotBe("(usuário removido)");
    }

    [FactSkipSemBanco]
    public async Task Json_segue_o_contrato_em_camelCase_com_datas_iso()
    {
        var b = await PrepararAsync("2095-09", 9);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var json = await fiscal.GetStringAsync($"/api/v1/pendencias/{b.AlfaR01Dia5}");

        foreach (var trecho in new[]
                 {
                     "\"regra\":\"R01\"", "\"severidade\":\"Pendencia\"", "\"status\":\"Respondida\"", "\"datas\":[\"2026-11-05\"]",
                     "\"secaoOficio\":3", "\"pontosImr\":5", "\"indicadorImr\":\"Cobertura\"", "\"glosaSugerida\":193.55",
                     "\"advertencia\":false", "\"cienteFiscal\":{", "\"interacoes\":[", "\"perfil\":\"Sollo\"", "\"cpfMascarado\"",
                     "\"criadaEm\"", "\"atualizadaEm\"",
                     // v0.8 (D32)
                     "\"natureza\":\"Comprovada\"",
                     $"\"evidencias\":[{{\"arquivoId\":\"{ArquivoFicticio}\",\"pagina\":118,\"descricao\":", // o texto é conferido pelo DTO
                 })
        {
            json.ShouldContain(trecho);
        }
    }

    [FactSkipSemBanco]
    public async Task Natureza_e_evidencias_no_dto_e_lista_vazia_sem_evidencia()
    {
        var b = await PrepararAsync("2095-11", 11);
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        var lista = (await sollo.GetFromJsonAsync<List<PendenciaDto>>($"/api/v1/competencias/{b.CompetenciaId}/pendencias", ApiFixture.Json))!;

        var r01 = lista.Single(p => p.Id == b.AlfaR01Dia5);
        r01.Natureza.ShouldBe(NaturezaPendencia.Comprovada);
        var evidencia = r01.Evidencias.ShouldHaveSingleItem();
        (evidencia.ArquivoId, evidencia.Pagina, evidencia.Descricao).ShouldBe((ArquivoFicticio, 118, "Cartao de ponto, dia 05/11"));

        // Gravadas sem escolher: a natureza do domínio (Esclarecimento) e a lista vazia, nunca null.
        var manual = lista.Single(p => p.Id == b.Manual);
        manual.Natureza.ShouldBe(NaturezaPendencia.Esclarecimento);
        manual.Evidencias.ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Leitura_da_lista_e_do_detalhe_gera_log_de_acesso()
    {
        var b = await PrepararAsync("2095-10", 10);
        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");

        await operador.GetStringAsync($"/api/v1/competencias/{b.CompetenciaId}/pendencias");
        await operador.GetStringAsync($"/api/v1/pendencias/{b.AlfaR01Dia5}");

        var ids = await fixture.NoBancoAsync(db => db.LogsAcesso
            .Where(l => l.Entidade == "Colaborador" && l.Perfil == Perfil.Operador && l.Em >= antes && l.Acao.StartsWith("GET"))
            .Select(l => l.EntidadeId)
            .ToListAsync());
        ids.ShouldContain(b.CompetenciaId.ToString());
        ids.ShouldContain(b.AlfaR01Dia5.ToString());
    }

    [TheorySkipSemBanco]
    [InlineData("competencias/{0}/pendencias")]
    [InlineData("pendencias/{0}")]
    public async Task Inexistente_e_404(string rota)
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await fiscal.GetAsync("/api/v1/" + string.Format(rota, Guid.NewGuid()))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- Apoio ----------

    /// <summary>Id fictício do PDF nas evidências (jsonb, sem chave estrangeira).</summary>
    private static readonly Guid ArquivoFicticio = Guid.Parse("0190a000-0000-7000-8000-000000000118");

    private sealed record Base(
        Guid CompetenciaId, Guid Alfa, Guid Beta, Guid AlfaR01Dia5, Guid AlfaR08Dia5, Guid AlfaR01Dia9, Guid BetaR11, Guid Manual);

    /// <summary>
    /// Dois colaboradores fictícios e cinco pendências gravadas fora de ordem. A R01 do dia 5 tem IMR, glosa,
    /// ciente do fiscal e uma resposta da Sollo. As datas ficam em novembro/2026 (o mês da competência não importa aqui).
    /// </summary>
    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        return await fixture.NoBancoAsync(async db =>
        {
            var fiscalId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var solloId = (await db.Usuarios.SingleAsync(u => u.Email == "sollo@teste.local")).Id;
            var alfa = new Colaborador(contratoId, $"105.000.{n:000}-XX", $"ALFA FICTICIA {mes}", null);
            var beta = new Colaborador(contratoId, $"105.001.{n:000}-XX", $"BETA EXEMPLAR {mes}", null);
            db.Colaboradores.AddRange(alfa, beta);

            var manual = NovaPendencia(competenciaId, RegraId.Manual, Severidade.Pendencia, StatusPendencia.Aberta, null, 2, 3);
            var betaR11 = NovaPendencia(competenciaId, RegraId.R11, Severidade.Pendencia, StatusPendencia.Aberta, beta.Id, 4);
            var alfaR01Dia9 = NovaPendencia(competenciaId, RegraId.R01, Severidade.Pendencia, StatusPendencia.Aberta, alfa.Id, 3, 9);
            var alfaR08Dia5 = NovaPendencia(competenciaId, RegraId.R08, Severidade.Aviso, StatusPendencia.Aberta, alfa.Id, 2, 5);
            var alfaR01Dia5 = NovaPendencia(competenciaId, RegraId.R01, Severidade.Pendencia, StatusPendencia.Respondida, alfa.Id, 3, 5);
            alfaR01Dia5.PontosImr = 5;
            alfaR01Dia5.IndicadorImr = IndicadorImr.Cobertura;
            alfaR01Dia5.GlosaSugerida = 193.55m;
            alfaR01Dia5.Natureza = NaturezaPendencia.Comprovada;
            alfaR01Dia5.Evidencias.Add(new EvidenciaPendencia { ArquivoId = ArquivoFicticio, Pagina = 118, Descricao = "Cartao de ponto, dia 05/11" });
            alfaR01Dia5.CienteFiscalPorId = fiscalId;
            alfaR01Dia5.CienteFiscalEm = DateTimeOffset.UtcNow;
            alfaR01Dia5.Interacoes.Add(new PendenciaInteracao
            {
                PendenciaId = alfaR01Dia5.Id, AutorId = solloId, Perfil = Perfil.Sollo, Texto = "Resposta fictícia.",
                Em = DateTimeOffset.UtcNow,
            });

            db.Pendencias.AddRange(manual, betaR11, alfaR01Dia9, alfaR08Dia5, alfaR01Dia5);
            await db.SaveChangesAsync();
            return new Base(competenciaId, alfa.Id, beta.Id, alfaR01Dia5.Id, alfaR08Dia5.Id, alfaR01Dia9.Id, betaR11.Id, manual.Id);
        });
    }

    private static Pendencia NovaPendencia(
        Guid competenciaId, RegraId regra, Severidade severidade, StatusPendencia status, Guid? colaboradorId, int secao,
        params int[] diasNovembro) =>
        new()
        {
            CompetenciaId = competenciaId, Regra = regra, Severidade = severidade, Status = status, ColaboradorId = colaboradorId,
            Datas = diasNovembro.Select(d => new DateOnly(2026, 11, d)).ToList(),
            Titulo = "Título fictício", Texto = "Texto fictício.", SecaoOficio = secao,
            CriadaEm = DateTimeOffset.UtcNow, AtualizadaEm = DateTimeOffset.UtcNow,
        };
}
