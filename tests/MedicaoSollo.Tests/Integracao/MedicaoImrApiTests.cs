using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Pendencias;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// GET /medicao/totais (totais, porCargo, porRegra), totais da competência na lista e no detalhe, e GET /imr
/// (docs/02 seções 3.4, 3.7 e 3.10). Meses 2094-xx e 2097-xx e CPFs 103.* são só desta classe (banco compartilhado).
/// A restrição de valores da Sollo nestas rotas está em <see cref="RestricaoValoresSolloTests"/>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class MedicaoImrApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Totais_somam_as_linhas_por_competencia_por_cargo_e_por_regra()
    {
        var b = await PrepararAsync("2094-01", 1);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var totais = (await fiscal.GetFromJsonAsync<TotaisMedicaoDto>($"/api/v1/competencias/{b.CompetenciaId}/medicao/totais", ApiFixture.Json))!;

        totais.Totais.ShouldBe(new TotaisCompetenciaDto(15000m, 14700m, 300m));

        totais.PorCargo.Count.ShouldBe(2);
        var cargo1 = totais.PorCargo.Single(c => c.Cargo.Id == b.Cargo1);
        (cargo1.Colaboradores, cargo1.ValorCheio, cargo1.TotalFaturavel, cargo1.Glosa).ShouldBe((2, 12000m, 11800m, 200m));
        var cargo2 = totais.PorCargo.Single(c => c.Cargo.Id == b.Cargo2);
        (cargo2.Colaboradores, cargo2.ValorCheio, cargo2.TotalFaturavel, cargo2.Glosa).ShouldBe((1, 3000m, 2900m, 100m));

        // R01: Aberta (200) + Respondida (100); a Sanada (50) fica fora. Aviso de pé também conta.
        totais.PorRegra.ToArray().ShouldBe(new[]
        {
            new TotaisRegraDto(RegraId.R01, 2, 300m),
            new TotaisRegraDto(RegraId.R11, 1, 0m),
            new TotaisRegraDto(RegraId.R16, 1, 0m),
        });
    }

    [FactSkipSemBanco]
    public async Task Lista_e_detalhe_da_competencia_trazem_os_totais_e_null_sem_linhas()
    {
        var b = await PrepararAsync("2094-02", 2);
        var vazia = await CriarCompetenciaAsync("2094-03");
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var detalhe = await fiscal.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{b.CompetenciaId}", ApiFixture.Json);
        detalhe!.Totais.ShouldBe(new TotaisCompetenciaDto(15000m, 14700m, 300m));

        var lista = (await fiscal.GetFromJsonAsync<List<CompetenciaResumoDto>>($"/api/v1/contratos/{contratoId}/competencias", ApiFixture.Json))!;
        lista.Single(c => c.Id == b.CompetenciaId).Totais.ShouldBe(new TotaisCompetenciaDto(15000m, 14700m, 300m));
        lista.Single(c => c.Id == vazia).Totais.ShouldBeNull();

        var totaisVazia = await fiscal.GetFromJsonAsync<TotaisMedicaoDto>($"/api/v1/competencias/{vazia}/medicao/totais", ApiFixture.Json);
        totaisVazia!.Totais.ShouldBeNull();
        totaisVazia.PorCargo.ShouldBeEmpty();
        totaisVazia.PorRegra.ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Imr_traz_os_itens_na_ordem_do_modelo_a_faixa_e_o_desconto_sobre_a_base_do_contrato()
    {
        var b = await PrepararAsync("2094-04", 3);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var imr = (await fiscal.GetFromJsonAsync<ImrDto>($"/api/v1/competencias/{b.CompetenciaId}/imr", ApiFixture.Json))!;

        // Ordem do enum IndicadorImr (a do modelo oficial): Cobertura, Cracha (manual), GestaoJornada.
        imr.Itens.Select(i => i.Indicador).ToArray()
            .ShouldBe(new[] { IndicadorImr.Cobertura, IndicadorImr.Cracha, IndicadorImr.GestaoJornada });

        var cobertura = imr.Itens[0];
        (cobertura.PontosPorOcorrencia, cobertura.Ocorrencias, cobertura.Subtotal, cobertura.Origem)
            .ShouldBe((6, 5, 30, OrigemItemImr.Automatico));
        cobertura.PendenciaIds.ToArray().ShouldBe(new[] { b.PendenciaR01 });

        var cracha = imr.Itens[1];
        (cracha.Subtotal, cracha.Origem, cracha.Observacao).ShouldBe((2, OrigemItemImr.Manual, "Observação fictícia."));

        var jornada = imr.Itens[2];
        (jornada.Ocorrencias, jornada.Subtotal, jornada.OcorrenciasPossiveis).ShouldBe((0, 0, 1));

        // 30 + 2 = 32 pontos; possíveis = 1 × 2 = 2, fora da faixa.
        (imr.PontosTotal, imr.PontosPossiveis).ShouldBe((32, 2));

        var parametros = await fixture.NoBancoAsync(async db =>
            (await db.Contratos.AsNoTracking().SingleAsync(c => c.Id == b.ContratoId)).Parametros);
        var baseEsperada = parametros.ImrSobreFaturaPosGlosa ? 14700m + 1000m : 15000m + 1000m;
        var faixas = parametros.ImrFaixas.OrderBy(f => f.De).ToList();
        var faixa = faixas.FindIndex(f => 32 >= f.De && (f.Ate is null || 32 <= f.Ate));

        imr.BaseDesconto.ShouldBe(baseEsperada);
        imr.Faixa.ShouldBe(faixa);
        imr.DescontoPercentual.ShouldBe(faixas[faixa].DescontoPercentual);
        imr.ValorDesconto.ShouldBe(Math.Round(baseEsperada * imr.DescontoPercentual / 100m, 2, MidpointRounding.AwayFromZero));
    }

    [FactSkipSemBanco]
    public async Task Imr_sem_itens_vem_zerado_na_faixa_0()
    {
        var vazia = await CriarCompetenciaAsync("2094-05");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var imr = (await leitura.GetFromJsonAsync<ImrDto>($"/api/v1/competencias/{vazia}/imr", ApiFixture.Json))!;

        imr.Itens.ShouldBeEmpty();
        (imr.PontosTotal, imr.PontosPossiveis, imr.Faixa, imr.BaseDesconto, imr.ValorDesconto).ShouldBe((0, 0, 0, 0m, 0m));
    }

    [FactSkipSemBanco]
    public async Task Imr_json_segue_o_contrato_em_camelCase()
    {
        var b = await PrepararAsync("2094-06", 4);
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var json = await gestor.GetStringAsync($"/api/v1/competencias/{b.CompetenciaId}/imr");

        foreach (var campo in new[]
                 {
                     "\"itens\"", "\"pontosPorOcorrencia\"", "\"subtotal\"", "\"pendenciaIds\"", "\"observacao\"",
                     "\"ocorrenciasPossiveis\"", "\"pontosTotal\"", "\"pontosPossiveis\"", "\"faixa\"", "\"descontoPercentual\"",
                     "\"valorDesconto\"", "\"baseDesconto\"", "\"origem\":\"Manual\"", "\"indicador\":\"GestaoJornada\"",
                 })
        {
            json.ShouldContain(campo);
        }
    }

    // ---------- GET /medicao (linhas) ----------

    [FactSkipSemBanco]
    public async Task Medicao_paginada_traz_valores_contagens_e_semaforo()
    {
        var b = await PrepararAsync("2094-07", 7);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var pagina1 = (await fiscal.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/medicao?pageSize=2", ApiFixture.Json))!;
        var pagina2 = (await fiscal.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/medicao?pageSize=2&page=2", ApiFixture.Json))!;

        (pagina1.Items.Count, pagina1.Page, pagina1.PageSize, pagina1.Total).ShouldBe((2, 1, 2, 3));
        pagina2.Items.ShouldHaveSingleItem();

        // Todas vermelhas (cada uma tem uma pendência aberta ou respondida), então vale o nome: ALFA, BETA, GAMA.
        var todas = pagina1.Items.Concat(pagina2.Items).ToList();
        todas.Select(l => l.Colaborador.Nome).ToArray()
            .ShouldBe(new[] { "ALFA FICTICIA 2094-07", "BETA EXEMPLAR 2094-07", "GAMA INVENTADA 2094-07" });
        todas.ShouldAllBe(l => l.Semaforo == Semaforo.Vermelho);

        var alfa = todas[0];
        (alfa.ValorPosto, alfa.TotalPosto, alfa.Glosa, alfa.VaTotal, alfa.DiasFaturados).ShouldBe((6000m, (decimal?)5800m, (decimal?)200m, 400m, 30m));
        (alfa.Cargo.Id, alfa.PendenciasAbertas, alfa.Ajustada).ShouldBe((b.Cargo1, 1, false));
        alfa.Colaborador.CpfMascarado.ShouldBe("103.000.007-XX");

        todas[1].PendenciasAbertas.ShouldBe(1); // BETA: a R01 Sanada não conta, a R11 Aberta conta
        todas[2].PendenciasAbertas.ShouldBe(2); // GAMA: R01 Respondida + aviso R16 Aberto
    }

    [TheorySkipSemBanco]
    [InlineData("2094-08", 8, "?sort=-glosa", new[] { "ALFA", "GAMA", "BETA" })]
    [InlineData("2094-09", 9, "?sort=nome&comGlosa=true", new[] { "ALFA", "GAMA" })]
    [InlineData("2094-10", 10, "?regra=R11", new[] { "BETA" })]
    [InlineData("2094-11", 11, "?q=gama", new[] { "GAMA" })]
    [InlineData("2094-12", 12, "?regra=R01&sort=-nome", new[] { "GAMA", "ALFA" })]
    public async Task Medicao_filtra_e_ordena(string mes, int n, string consulta, string[] esperado)
    {
        var b = await PrepararAsync(mes, n);
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var pagina = (await gestor.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/medicao{consulta}", ApiFixture.Json))!;

        pagina.Items.Select(l => l.Colaborador.Nome.Split(' ')[0]).ToArray().ShouldBe(esperado);
        pagina.Total.ShouldBe(esperado.Length);
    }

    [FactSkipSemBanco]
    public async Task Medicao_filtra_por_cargo()
    {
        var b = await PrepararAsync("2097-01", 13);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var pagina = (await fiscal.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/medicao?cargoId={b.Cargo2}", ApiFixture.Json))!;

        pagina.Items.ShouldHaveSingleItem().Cargo.Id.ShouldBe(b.Cargo2);
    }

    [FactSkipSemBanco]
    public async Task Semaforo_amarelo_so_com_aviso_verde_sem_nada_e_ajustada_com_ajuste_vigente()
    {
        var b = await PrepararAsync("2097-02", 14);
        await fixture.NoBancoAsync(async db =>
        {
            // BETA: a R11 vira Mantida (decidida, não está mais aberta) → Verde.
            // GAMA: a R01 Respondida vira Sanada → sobra só o aviso R16 → Amarelo.
            await db.Pendencias.Where(p => p.CompetenciaId == b.CompetenciaId && p.Regra == RegraId.R11)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, StatusPendencia.Mantida));
            await db.Pendencias.Where(p => p.CompetenciaId == b.CompetenciaId && p.Status == StatusPendencia.Respondida)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, StatusPendencia.Sanada));

            // ALFA: um ajuste vigente; BETA: um ajuste revertido (não conta).
            var autorId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var linhas = await db.LinhasMedicao.Where(l => l.CompetenciaId == b.CompetenciaId).OrderBy(l => l.LinhaPlanilha).ToListAsync();
            db.AjustesManuais.AddRange(
                NovoAjuste(b.CompetenciaId, linhas[0].Id, autorId, revertido: false),
                NovoAjuste(b.CompetenciaId, linhas[1].Id, autorId, revertido: true));
            return await db.SaveChangesAsync();
        });
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var itens = (await fiscal.GetFromJsonAsync<PaginaDto<LinhaMedicaoDto>>(
            $"/api/v1/competencias/{b.CompetenciaId}/medicao", ApiFixture.Json))!.Items;

        // Padrão -semaforo: ALFA (vermelho), GAMA (amarelo), BETA (verde).
        itens.Select(l => (l.Colaborador.Nome.Split(' ')[0], l.Semaforo, l.PendenciasAbertas, l.Ajustada)).ToArray().ShouldBe(new[]
        {
            ("ALFA", Semaforo.Vermelho, 1, true),
            ("GAMA", Semaforo.Amarelo, 1, false),
            ("BETA", Semaforo.Verde, 0, false),
        });
    }

    [TheorySkipSemBanco]
    [InlineData("?sort=salario")]
    [InlineData("?sort=-")]
    public async Task Medicao_com_ordenacao_invalida_e_400(string consulta)
    {
        var vazia = await CriarCompetenciaAsync(consulta.Length == 13 ? "2097-03" : "2097-04");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.GetAsync($"/api/v1/competencias/{vazia}/medicao{consulta}");

        resposta.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await resposta.Content.ReadAsStringAsync()).ShouldContain("sort");
    }

    [FactSkipSemBanco]
    public async Task Medicao_json_segue_o_contrato_e_gera_log_de_acesso()
    {
        var b = await PrepararAsync("2097-05", 15);
        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var json = await leitura.GetStringAsync($"/api/v1/competencias/{b.CompetenciaId}/medicao");

        foreach (var trecho in new[]
                 {
                     "\"items\":[", "\"page\":1", "\"pageSize\":50", "\"total\":3", "\"colaborador\":{", "\"matricula\"",
                     "\"cargo\":{", "\"valorPosto\"", "\"remuneracao\"", "\"diasFaturados\"", "\"faltaDias\"", "\"faltaHoras\"",
                     // decimal(18,2) pode sair como 5800 ou 5800.00: os dois começam assim.
                     "\"faltaMinutos\"", "\"coberturaDias\"", "\"totalPosto\":5800", "\"glosa\":200", "\"optanteVt\"", "\"vtValor\"",
                     "\"vaDia\"", "\"vaDias\"", "\"vaTotal\"", "\"salarioBruto\"", "\"provisoes\":{\"decimoTerceiro\"", "\"grupoA\"",
                     "\"pendenciasAbertas\"", "\"semaforo\":\"Vermelho\"", "\"ajustada\":false",
                 })
        {
            json.ShouldContain(trecho);
        }

        var registrado = await fixture.NoBancoAsync(db => db.LogsAcesso.AnyAsync(l =>
            l.Entidade == "Colaborador" && l.EntidadeId == b.CompetenciaId.ToString() && l.Perfil == Perfil.Leitura && l.Em >= antes));
        registrado.ShouldBeTrue();
    }

    [TheorySkipSemBanco]
    [InlineData("medicao")]
    [InlineData("medicao/totais")]
    [InlineData("imr")]
    public async Task Competencia_inexistente_e_404(string rota)
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await fiscal.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}/{rota}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- Apoio ----------

    private sealed record Base(Guid ContratoId, Guid CompetenciaId, Guid Cargo1, Guid Cargo2, Guid PendenciaR01);

    private async Task<Guid> CriarCompetenciaAsync(string mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
    }

    /// <summary>
    /// Três linhas fictícias em dois cargos: A (6000 → 5800), B (6000 → 6000), C (3000 → 2900), VA 400 + 400 + 200.
    /// Pendências: R01 Aberta (A, 200), R01 Respondida (C, 100), R01 Sanada (B, 50), R11 Aberta (B), R16 aviso (C).
    /// IMR gravado: Cobertura 6 × 5, Crachá manual 2 × 1, GestaoJornada 2 × 0 com 1 possível.
    /// </summary>
    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var competenciaId = await CriarCompetenciaAsync(mes);

        return await fixture.NoBancoAsync(async db =>
        {
            var cargos = await db.Cargos.Where(x => x.ContratoId == contratoId).OrderBy(x => x.Nome).Take(2).ToListAsync();
            var a = new Colaborador(contratoId, $"103.000.{n:000}-XX", $"ALFA FICTICIA {mes}", null);
            var bb = new Colaborador(contratoId, $"103.001.{n:000}-XX", $"BETA EXEMPLAR {mes}", null);
            var c = new Colaborador(contratoId, $"103.002.{n:000}-XX", $"GAMA INVENTADA {mes}", null);
            db.Colaboradores.AddRange(a, bb, c);

            db.LinhasMedicao.AddRange(
                NovaLinha(competenciaId, a.Id, cargos[0].Id, 1, 6000m, 5800m, 400m),
                NovaLinha(competenciaId, bb.Id, cargos[0].Id, 2, 6000m, 6000m, 400m),
                NovaLinha(competenciaId, c.Id, cargos[1].Id, 3, 3000m, 2900m, 200m));

            var r01 = NovaPendencia(competenciaId, RegraId.R01, Severidade.Pendencia, StatusPendencia.Aberta, a.Id, 200m);
            db.Pendencias.AddRange(
                r01,
                NovaPendencia(competenciaId, RegraId.R01, Severidade.Pendencia, StatusPendencia.Respondida, c.Id, 100m),
                NovaPendencia(competenciaId, RegraId.R01, Severidade.Pendencia, StatusPendencia.Sanada, bb.Id, 50m),
                NovaPendencia(competenciaId, RegraId.R11, Severidade.Pendencia, StatusPendencia.Aberta, bb.Id, null),
                NovaPendencia(competenciaId, RegraId.R16, Severidade.Aviso, StatusPendencia.Aberta, c.Id, null));

            db.ItensImr.AddRange(
                new ItemImr
                {
                    CompetenciaId = competenciaId, Indicador = IndicadorImr.GestaoJornada, PontosPorOcorrencia = 2,
                    Ocorrencias = 0, OcorrenciasPossiveis = 1, Origem = OrigemItemImr.Automatico,
                },
                new ItemImr
                {
                    CompetenciaId = competenciaId, Indicador = IndicadorImr.Cobertura, PontosPorOcorrencia = 6,
                    Ocorrencias = 5, Origem = OrigemItemImr.Automatico, PendenciaIds = [r01.Id],
                },
                new ItemImr
                {
                    CompetenciaId = competenciaId, Indicador = IndicadorImr.Cracha, PontosPorOcorrencia = 2,
                    Ocorrencias = 1, Origem = OrigemItemImr.Manual, Observacao = "Observação fictícia.",
                });

            await db.SaveChangesAsync();
            return new Base(contratoId, competenciaId, cargos[0].Id, cargos[1].Id, r01.Id);
        });
    }

    private static LinhaMedicao NovaLinha(Guid competenciaId, Guid colaboradorId, Guid cargoId, int linha, decimal e, decimal p, decimal va) =>
        new()
        {
            CompetenciaId = competenciaId, ColaboradorId = colaboradorId, CargoId = cargoId, LinhaPlanilha = linha,
            ValorPosto = e, TotalPosto = p, Glosa = e - p, VaTotal = va, DiasFaturados = 30m,
        };

    private static AjusteManual NovoAjuste(Guid competenciaId, Guid linhaId, Guid autorId, bool revertido) =>
        new()
        {
            CompetenciaId = competenciaId, LinhaMedicaoId = linhaId, Campo = CampoAjustavel.FaltaDias, ValorCalculado = 1m,
            ValorAjustado = 0m, Justificativa = "Justificativa fictícia.", AutorId = autorId, Em = DateTimeOffset.UtcNow,
            Revertido = revertido,
        };

    private static Pendencia NovaPendencia(
        Guid competenciaId, RegraId regra, Severidade severidade, StatusPendencia status, Guid colaboradorId, decimal? glosa) =>
        new()
        {
            CompetenciaId = competenciaId, Regra = regra, Severidade = severidade, Status = status, ColaboradorId = colaboradorId,
            Titulo = "Título fictício", Texto = "Texto fictício.", SecaoOficio = 2, GlosaSugerida = glosa,
            CriadaEm = DateTimeOffset.UtcNow, AtualizadaEm = DateTimeOffset.UtcNow,
        };
}
