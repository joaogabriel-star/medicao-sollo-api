using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Passo 5b: as tabelas de vínculo (lancamento_planilha, pagina_anexa, decisao_pagina_anexa) e os nomes
/// alternativos do colaborador são gravados e lidos como esperado, e os índices únicos da seção 3.5-A valem no banco.
/// Dados fictícios. Cada teste usa um mês próprio (2060-xx) e CPFs próprios.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PersistenciaVinculosTests(ApiFixture fixture)
{
    private sealed record Base(Guid ContratoId, Guid CompetenciaId, Guid ArquivoId, Guid UsuarioId, Guid AlfaId, Guid BetaId);

    [FactSkipSemBanco]
    public async Task Linha_da_planilha_e_nomes_alternativos_sao_gravados_e_lidos()
    {
        var b = await PrepararAsync("2060-01", "100.000.601-XX", "100.000.602-XX");

        await fixture.NoBancoAsync(async db =>
        {
            var linha = new LancamentoPlanilha
            {
                CompetenciaId = b.CompetenciaId, ArquivoId = b.ArquivoId, LinhaPlanilha = 37,
                NomeNaPlanilha = "ALFA F. DE TESTE", NomeNormalizado = "ALFA F. DE TESTE",
                FaltaDias = 0.5m, ValorVtDia = 12.34m, OptanteVt = true,
                Calculados = new ValoresPlanilhaSollo { TotalPosto = 1234.567891m, SalarioBruto = 3000m },
            };
            linha.Sugerir([
                new SugestaoVinculo { ColaboradorId = b.AlfaId, Similaridade = 0.91m },
                new SugestaoVinculo { ColaboradorId = b.BetaId, Similaridade = 0.86m },
            ]);
            db.LancamentosPlanilha.Add(linha);

            var alfa = await db.Colaboradores.SingleAsync(c => c.Id == b.AlfaId);
            alfa.RegistrarNomeAlternativo("ALFA F. DE TESTE");
            await db.SaveChangesAsync();
            return 0;
        });

        var (lida, alternativos) = await fixture.NoBancoAsync(async db => (
            await db.LancamentosPlanilha.AsNoTracking().SingleAsync(l => l.ArquivoId == b.ArquivoId),
            (await db.Colaboradores.AsNoTracking().SingleAsync(c => c.Id == b.AlfaId)).NomesAlternativos));

        lida.LinhaPlanilha.ShouldBe(37);
        lida.FaltaDias.ShouldBe(0.5m);
        lida.ValorVtDia.ShouldBe(12.34m);
        lida.Calculados.TotalPosto.ShouldBe(1234.567891m); // jsonb guarda a precisão que veio da planilha
        lida.StatusVinculo.ShouldBe(StatusVinculo.Sugerido);
        lida.ColaboradorId.ShouldBe(b.AlfaId);
        lida.Sugestoes.Select(s => s.ColaboradorId).ToArray().ShouldBe(new[] { b.AlfaId, b.BetaId });
        alternativos.ToArray().ShouldBe(new[] { "ALFA F DE TESTE" }); // gravado sem pontuação (seção 3.5-A, item 1)
    }

    [FactSkipSemBanco]
    public async Task Colaborador_so_fica_confirmado_em_uma_linha_da_mesma_planilha()
    {
        var b = await PrepararAsync("2060-02", "100.000.603-XX", "100.000.604-XX");

        // Sugerido em duas linhas: permitido.
        await fixture.NoBancoAsync(async db =>
        {
            db.LancamentosPlanilha.AddRange(Linha(b, 10, l => l.Sugerir([new SugestaoVinculo { ColaboradorId = b.AlfaId, Similaridade = 0.9m }])),
                                            Linha(b, 11, l => l.Sugerir([new SugestaoVinculo { ColaboradorId = b.AlfaId, Similaridade = 0.88m }])));
            return await db.SaveChangesAsync();
        });

        // Confirmado em uma: permitido. Confirmado na segunda: o índice parcial recusa.
        await fixture.NoBancoAsync(async db =>
        {
            db.LancamentosPlanilha.Add(Linha(b, 12, l => l.Confirmar(b.AlfaId, b.UsuarioId, DateTimeOffset.UtcNow)));
            return await db.SaveChangesAsync();
        });

        await Should.ThrowAsync<DbUpdateException>(() => fixture.NoBancoAsync(async db =>
        {
            db.LancamentosPlanilha.Add(Linha(b, 13, l => l.VincularAutomaticamente(b.AlfaId)));
            return await db.SaveChangesAsync();
        }));
    }

    [FactSkipSemBanco]
    public async Task Pagina_anexa_e_decisao_sao_gravadas_e_a_chave_hash_mais_pagina_e_unica()
    {
        var b = await PrepararAsync("2060-03", "100.000.605-XX", "100.000.606-XX");
        var sha = new string('d', 64);

        await fixture.NoBancoAsync(async db =>
        {
            var pagina = new PaginaAnexa(b.CompetenciaId, b.ArquivoId, 274, 275);
            pagina.Sugerir(b.AlfaId, OrigemSugestao.Nome);
            pagina.Confirmar(b.BetaId, TipoAnexo.AtestadoMedico, b.UsuarioId, DateTimeOffset.UtcNow);
            db.PaginasAnexas.Add(pagina);

            foreach (var p in pagina.Paginas)
            {
                var decisao = new DecisaoPaginaAnexa(b.ContratoId, sha, p);
                decisao.Registrar(pagina);
                db.DecisoesPaginasAnexas.Add(decisao);
            }

            return await db.SaveChangesAsync();
        });

        var (lida, decisoes) = await fixture.NoBancoAsync(async db => (
            await db.PaginasAnexas.AsNoTracking().SingleAsync(p => p.ArquivoId == b.ArquivoId),
            await db.DecisoesPaginasAnexas.AsNoTracking().Where(d => d.Sha256Pdf == sha).OrderBy(d => d.Pagina).ToListAsync()));

        lida.Status.ShouldBe(StatusVinculo.Confirmado);
        lida.OrigemSugestao.ShouldBe(OrigemSugestao.Nome);
        lida.ColaboradorSugeridoId.ShouldBe(b.AlfaId);
        lida.ColaboradorId.ShouldBe(b.BetaId);
        lida.TipoAnexo.ShouldBe(TipoAnexo.AtestadoMedico);
        decisoes.Select(d => d.Pagina).ToArray().ShouldBe(new[] { 274, 275 });
        decisoes.ShouldAllBe(d => d.ColaboradorId == b.BetaId && !d.Descartada);

        await Should.ThrowAsync<DbUpdateException>(() => fixture.NoBancoAsync(async db =>
        {
            var repetida = new DecisaoPaginaAnexa(b.ContratoId, sha, 274);
            repetida.Registrar(lida);
            db.DecisoesPaginasAnexas.Add(repetida);
            return await db.SaveChangesAsync();
        }));
    }

    private static LancamentoPlanilha Linha(Base b, int numero, Action<LancamentoPlanilha> vincular)
    {
        var linha = new LancamentoPlanilha
        {
            CompetenciaId = b.CompetenciaId, ArquivoId = b.ArquivoId, LinhaPlanilha = numero,
            NomeNaPlanilha = $"NOME FICTICIO {numero}", NomeNormalizado = $"NOME FICTICIO {numero}",
        };
        vincular(linha);
        return linha;
    }

    /// <summary>Competência (pela API), uma planilha registrada direto no banco e dois colaboradores fictícios.</summary>
    private async Task<Base> PrepararAsync(string mes, string cpfAlfa, string cpfBeta)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        return await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var arquivo = new ArquivoImportado
            {
                CompetenciaId = competenciaId, Tipo = TipoArquivo.PlanilhaMedicao, NomeOriginal = "planilha-ficticia.xlsx",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio.xlsx", TamanhoBytes = 1, Sha256 = new string('0', 64),
                EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            var alfa = new Colaborador(contratoId, cpfAlfa, $"ALFA FICTICIA {mes}", new DateOnly(2025, 1, 10));
            var beta = new Colaborador(contratoId, cpfBeta, $"BETA EXEMPLAR {mes}", new DateOnly(2025, 2, 3));
            db.ArquivosImportados.Add(arquivo);
            db.Colaboradores.AddRange(alfa, beta);
            await db.SaveChangesAsync();
            return new Base(contratoId, competenciaId, arquivo.Id, usuarioId, alfa.Id, beta.Id);
        });
    }
}
