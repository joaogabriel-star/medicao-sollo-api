using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Passo 6, tema 1: a tabela processamento guarda todas as execuções (D1 de 04/12) e o Detalhe da competência
/// devolve a última em ultimoProcessamento. Dados fictícios. Meses 2080-xx, só desta classe.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PersistenciaProcessamentoTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Detalhe_sem_processamento_vem_com_ultimo_processamento_nulo()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2080-01" });
        var detalhe = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!;

        detalhe.UltimoProcessamento.ShouldBeNull();
    }

    [FactSkipSemBanco]
    public async Task Detalhe_devolve_a_ultima_execucao_com_contagens_e_avisos()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = "2080-02" });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        var ultimaId = await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            ArquivoImportado Arquivo(TipoArquivo tipo, string extensao, char hash) => new()
            {
                CompetenciaId = competenciaId, Tipo = tipo, NomeOriginal = $"ficticio{extensao}",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio{extensao}", TamanhoBytes = 1,
                Sha256 = new string(hash, 64), EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            var planilha = Arquivo(TipoArquivo.PlanilhaMedicao, ".xlsx", '1');
            var ponto = Arquivo(TipoArquivo.PontoPdf, ".pdf", '2');
            db.ArquivosImportados.AddRange(planilha, ponto);

            var agora = DateTimeOffset.UtcNow;
            var falhou = new Processamento
            {
                CompetenciaId = competenciaId, ArquivoPlanilhaId = planilha.Id, ArquivoPontoId = ponto.Id,
                ExecutadoPorId = usuarioId, ExecutadoEm = agora.AddMinutes(-5), DuracaoMs = 120, Sucesso = false,
                ErrosLayout = [new ErroImportacao { Arquivo = ArquivoErroImportacao.Planilha, Local = "Planilha", Codigo = "PLAN_CABECALHO_NAO_ENCONTRADO", Mensagem = "Sem cabeçalho." }],
            };
            var passou = new Processamento
            {
                CompetenciaId = competenciaId, ArquivoPlanilhaId = planilha.Id, ArquivoPontoId = ponto.Id,
                ExecutadoPorId = usuarioId, ExecutadoEm = agora, DuracaoMs = 4321, Sucesso = true,
                Avisos = [new ErroImportacao { Arquivo = ArquivoErroImportacao.Ponto, Local = "Ponto pág. 57", Codigo = "PONTO_SEM_ASSINATURA", Mensagem = "Pág. 57: cartão sem assinatura." }],
                Contagens = new ContagensProcessamento
                {
                    ColaboradoresPlanilha = 3, CartoesLidos = 4, DiasLidos = 124, Ocorrencias = 2, Coberturas = 1,
                    PaginasPdf = 7, LinhasPlanilhaConfirmadas = 2, LinhasPlanilhaPendentes = 1,
                    PaginasAnexasConfirmadas = 0, PaginasAnexasPendentes = 3, CartoesSemAssinatura = 1,
                    Pendencias = new ContagemPendencias
                    {
                        Novas = 5, Mantidas = 2, ResolvidasPorReprocessamento = 1,
                        PorRegra = new() { [RegraId.R01] = 4, [RegraId.R19] = 3 },
                    },
                },
            };
            db.Processamentos.AddRange(falhou, passou);
            await db.SaveChangesAsync();
            return passou.Id;
        });

        var detalhe = (await fiscal.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json))!;
        var ultimo = detalhe.UltimoProcessamento.ShouldNotBeNull();

        ultimo.Id.ShouldBe(ultimaId);
        ultimo.Sucesso.ShouldBeTrue();
        ultimo.DuracaoMs.ShouldBe(4321);
        ultimo.ExecutadoPor.ShouldNotBeNullOrWhiteSpace();
        ultimo.ErrosLayout.ShouldBeEmpty();
        ultimo.AvisosImportacao.Single().Codigo.ShouldBe("PONTO_SEM_ASSINATURA");
        ultimo.AvisosImportacao.Single().Arquivo.ShouldBe(ArquivoErroImportacao.Ponto);
        ultimo.Contagens.PaginasPdf.ShouldBe(7);
        ultimo.Contagens.LinhasPlanilhaPendentes.ShouldBe(1);
        ultimo.Contagens.PaginasAnexasPendentes.ShouldBe(3);
        ultimo.Contagens.CartoesSemAssinatura.ShouldBe(1);
        ultimo.Contagens.AnexosVinculados.ShouldBe(0);
        (ultimo.Pendencias.Novas, ultimo.Pendencias.Mantidas, ultimo.Pendencias.ResolvidasPorReprocessamento).ShouldBe((5, 2, 1));
        ultimo.Pendencias.PorRegra[RegraId.R01].ShouldBe(4);
        ultimo.Pendencias.PorRegra[RegraId.R19].ShouldBe(3);

        var execucoes = await fixture.NoBancoAsync(db => db.Processamentos.CountAsync(p => p.CompetenciaId == competenciaId));
        execucoes.ShouldBe(2); // todas as execuções ficam guardadas
    }
}
