using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// <c>POST /competencias/{id}/planilha/vinculos/confirmar-lote</c> (docs/02 seção 3.5-A). Dados fictícios.
/// Meses 2093-xx e CPFs 101.000.nnn-XX, só desta classe.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ConfirmarLoteApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Confirma_so_as_linhas_seguras_com_auditoria_por_linha_e_nome_alternativo()
    {
        var b = await PrepararAsync("2093-01", 1);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await Postar(fiscal, b.CompetenciaId, 0.85m);

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var r = (await resposta.Content.ReadFromJsonAsync<ConfirmarLoteResponse>(ApiFixture.Json))!;
        // Sugeridas: 10 (A), 11 (B), 12 (C, 0,80), 13 e 14 (D, disputa), 15 (E e F, ambígua), 16 (G, já confirmado em 17).
        r.Confirmados.ShouldBe(2);
        r.Ignorados.ShouldBe(5);

        var usuarioId = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == "fiscal@teste.local").Select(u => u.Id).SingleAsync());
        await fixture.NoBancoAsync(async db =>
        {
            var linhas = await db.LancamentosPlanilha.AsNoTracking()
                .Where(l => l.CompetenciaId == b.CompetenciaId).OrderBy(l => l.LinhaPlanilha).ToListAsync();
            linhas.Select(l => (l.LinhaPlanilha, l.StatusVinculo)).ToArray().ShouldBe(new[]
            {
                (10, StatusVinculo.Confirmado), (11, StatusVinculo.Confirmado), (12, StatusVinculo.Sugerido),
                (13, StatusVinculo.Sugerido), (14, StatusVinculo.Sugerido), (15, StatusVinculo.Sugerido),
                (16, StatusVinculo.Sugerido), (17, StatusVinculo.Confirmado),
            });
            linhas[0].ColaboradorId.ShouldBe(b.Colaboradores[0]);
            linhas[0].ConfirmadoPorId.ShouldBe(usuarioId);

            var alfa = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.Id == b.Colaboradores[0]);
            alfa.NomesAlternativos.ShouldContain(n => n.Contains("LINHA 10"));

            // Um LogAcesso por linha confirmada, mais o da requisição.
            var porLinha = await db.LogsAcesso.AsNoTracking()
                .Where(l => l.Finalidade == "Confirmação em lote" && l.Entidade == "LancamentoPlanilha"
                            && (l.EntidadeId == linhas[0].Id.ToString() || l.EntidadeId == linhas[1].Id.ToString()))
                .ToListAsync();
            porLinha.Count.ShouldBe(2);
            porLinha.ShouldAllBe(l => l.UsuarioId == usuarioId && l.Detalhes!.Contains("minimoSimilaridade"));
            (await db.LogsAcesso.CountAsync(l => l.Finalidade == "Confirmação em lote" && l.EntidadeId == linhas[2].Id.ToString())).ShouldBe(0);

            var daRequisicao = await db.LogsAcesso.AsNoTracking()
                .Where(l => l.EntidadeId == b.CompetenciaId.ToString() && l.Acao.Contains("confirmar-lote")).ToListAsync();
            daRequisicao.Count.ShouldBe(1);
            daRequisicao.Single().StatusHttp.ShouldBe(200);
            return 0;
        });
    }

    [FactSkipSemBanco]
    public async Task Minimo_menor_que_070_ou_ausente_ou_acima_de_1_responde_400_e_nao_muda_nada()
    {
        var b = await PrepararAsync("2093-02", 2);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await Postar(fiscal, b.CompetenciaId, 0.69m)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await Postar(fiscal, b.CompetenciaId, 1.01m)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PostAsJsonAsync($"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/confirmar-lote", new { }, ApiFixture.Json))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await fixture.NoBancoAsync(db => db.LancamentosPlanilha.CountAsync(
            l => l.CompetenciaId == b.CompetenciaId && l.StatusVinculo == StatusVinculo.Confirmado))).ShouldBe(1); // só a linha 17
        // Os limites 0,70 e 1,00 são aceitos.
        (await Postar(fiscal, b.CompetenciaId, 0.70m)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Postar(fiscal, b.CompetenciaId, 1.00m)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Fora_de_Rascunho_EmSaneamento_e_Respondida_responde_409()
    {
        var b = await PrepararAsync("2093-03", 3);
        await fixture.NoBancoAsync(db => db.Competencias.Where(c => c.Id == b.CompetenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusCompetencia.EmConferencia)));
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await Postar(fiscal, b.CompetenciaId, 0.85m)).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await fixture.NoBancoAsync(db => db.Competencias.Where(c => c.Id == b.CompetenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusCompetencia.EmSaneamento)));
        (await Postar(fiscal, b.CompetenciaId, 0.85m)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Sollo_e_leitura_recebem_403_e_competencia_inexistente_404()
    {
        var b = await PrepararAsync("2093-04", 4);
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await Postar(sollo, b.CompetenciaId, 0.85m)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Postar(leitura, b.CompetenciaId, 0.85m)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Postar(fiscal, Guid.NewGuid(), 0.85m)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Confirmar vínculos é decisão da fiscalização, mesmo com solloOperaEnvio ligado.
        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            (await Postar(sollo, b.CompetenciaId, 0.85m)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await fixture.NoBancoAsync(db => db.LancamentosPlanilha.CountAsync(
            l => l.CompetenciaId == b.CompetenciaId && l.StatusVinculo == StatusVinculo.Confirmado))).ShouldBe(1);
    }

    // ---------- Apoio ----------

    private sealed record Base(Guid CompetenciaId, Guid[] Colaboradores);

    private static Task<HttpResponseMessage> Postar(HttpClient cliente, Guid competenciaId, decimal minimo) =>
        cliente.PostAsJsonAsync(
            $"/api/v1/competencias/{competenciaId}/planilha/vinculos/confirmar-lote", new { minimoSimilaridade = minimo }, ApiFixture.Json);

    /// <summary>Competência e, direto no banco, sete colaboradores (A a G) e as linhas descritas no primeiro teste.</summary>
    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        return await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var planilha = new ArquivoImportado
            {
                CompetenciaId = competenciaId, Tipo = TipoArquivo.PlanilhaMedicao, NomeOriginal = "ficticio.xlsx",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio.xlsx", TamanhoBytes = 1,
                Sha256 = new string('0', 64), EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            db.ArquivosImportados.Add(planilha);

            var c = Enumerable.Range(0, 7)
                .Select(i => new Colaborador(contratoId, $"101.{n:000}.{i:000}-XX", $"COLABORADOR FICTICIO {mes} {i}", new DateOnly(2025, 1, 10)))
                .ToArray();
            db.Colaboradores.AddRange(c);

            LancamentoPlanilha Linha(int numero, Action<LancamentoPlanilha> vincular)
            {
                var l = new LancamentoPlanilha
                {
                    CompetenciaId = competenciaId, ArquivoId = planilha.Id, LinhaPlanilha = numero,
                    NomeNaPlanilha = $"LINHA {numero}", NomeNormalizado = $"LINHA {numero}",
                };
                vincular(l);
                return l;
            }

            SugestaoVinculo S(Colaborador colaborador, decimal similaridade) => new() { ColaboradorId = colaborador.Id, Similaridade = similaridade };
            db.LancamentosPlanilha.AddRange(
                Linha(10, l => l.Sugerir([S(c[0], 0.95m)])),                  // confirma
                Linha(11, l => l.Sugerir([S(c[1], 0.90m)])),                  // confirma
                Linha(12, l => l.Sugerir([S(c[2], 0.80m)])),                  // abaixo de 0,85
                Linha(13, l => l.Sugerir([S(c[3], 0.92m)])),                  // disputa por D
                Linha(14, l => l.Sugerir([S(c[3], 0.91m)])),                  // disputa por D
                Linha(15, l => l.Sugerir([S(c[4], 0.95m), S(c[5], 0.90m)])),  // ambígua
                Linha(16, l => l.Sugerir([S(c[6], 0.99m)])),                  // G já confirmado na linha 17
                Linha(17, l => l.VincularAutomaticamente(c[6].Id)));
            await db.SaveChangesAsync();
            return new Base(competenciaId, c.Select(x => x.Id).ToArray());
        });
    }
}
