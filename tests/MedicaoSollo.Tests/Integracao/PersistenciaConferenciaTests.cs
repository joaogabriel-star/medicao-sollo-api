using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Pendencias;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Etapa 3a, passo 1: persistência das entidades da conferência (ocorrência, cobertura, linha da medição,
/// pendência e item do IMR). Dados fictícios. Meses 2100-xx e CPFs 102.000.nnn-XX, só desta classe.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class PersistenciaConferenciaTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Grava_e_le_as_entidades_da_conferencia_com_os_campos_novos()
    {
        var b = await PrepararAsync("2100-01", 1);

        await fixture.NoBancoAsync(async db =>
        {
            db.Ocorrencias.Add(new Ocorrencia
            {
                CompetenciaId = b.CompetenciaId, ColaboradorId = b.Titular, DataInicio = new DateOnly(2100, 1, 5),
                DataFim = new DateOnly(2100, 1, 5), Tipo = TipoOcorrencia.AtestadoMedico, Fracao = 0.5m,
                Tratamento = Tratamento.SemCobertura, Origem = OrigemOcorrencia.Ponto, LocalOrigem = "Ponto pág. 1",
                DiaPontoId = b.DiaTitular, PaginaAnexaId = b.Pagina, DocumentoExigido = TipoAnexo.AtestadoMedico,
                ContaComoAusencia = true,
            });
            db.Coberturas.Add(new Cobertura
            {
                CompetenciaId = b.CompetenciaId, Data = new DateOnly(2100, 1, 5), TitularId = b.Titular,
                SubstitutoId = b.Substituto, SubstitutoNomeLido = "SUBSTITUTO FICTICIO", Origem = OrigemOcorrencia.Ponto,
                Status = StatusConciliacaoCobertura.Conciliada, Efetiva = true, SubstitutoComBatida = true,
                TitularDiaPontoId = b.DiaTitular,
            });
            db.LinhasMedicao.Add(new LinhaMedicao
            {
                CompetenciaId = b.CompetenciaId, ColaboradorId = b.Titular, CargoId = b.CargoId, LinhaPlanilha = 7,
                ValorPosto = 7147.92m, DiasFaturados = 31m, FaltaDias = 0.5m, CoberturaDias = 1m,
                DiasPagosPonto = 30.5m, DiasPagosMedicao = 31m, FaltaDiasSollo = 0m, CoberturaDiasSollo = 1m,
                LicencaDias = 12, TotalPosto = 7032.62m, CalculadaEm = DateTimeOffset.UtcNow,
            });
            db.Pendencias.Add(new Pendencia
            {
                CompetenciaId = b.CompetenciaId, Regra = RegraId.R09, Severidade = Severidade.Pendencia,
                ColaboradorId = b.Titular, Titulo = "Divergência planilha × ponto", Texto = "Texto fictício.",
                SecaoOficio = 2, ChaveIdentidade = "R09|teste", LinhaPlanilha = 7, Advertencia = true,
                CriadaEm = DateTimeOffset.UtcNow, AtualizadaEm = DateTimeOffset.UtcNow,
                Dados = new DadosPendencia
                {
                    DiasPagosMedicao = 31m, DiasPagosPonto = 30.5m,
                    Proposta = new PropostaCorrecao { CoberturaDias = 0m, FaltaDias = 0.5m },
                    Divergencias = [new DivergenciaValor { Campo = "totalPosto", ValorSollo = 7147.92m, ValorSistema = 7032.62m }],
                },
            });
            db.ItensImr.Add(new ItemImr
            {
                CompetenciaId = b.CompetenciaId, Indicador = IndicadorImr.QualificacaoTecnica, PontosPorOcorrencia = 2,
                Ocorrencias = 1, Origem = OrigemItemImr.Automatico,
            });
            await db.SaveChangesAsync();
            return 0;
        });

        await fixture.NoBancoAsync(async db =>
        {
            var o = await db.Ocorrencias.AsNoTracking().SingleAsync(x => x.CompetenciaId == b.CompetenciaId);
            o.Fracao.ShouldBe(0.5m);
            o.DocumentoExigido.ShouldBe(TipoAnexo.AtestadoMedico);
            o.ContaComoAusencia.ShouldBeTrue();
            o.PaginaAnexaId.ShouldBe(b.Pagina);
            o.DiaPontoId.ShouldBe(b.DiaTitular);

            var c = await db.Coberturas.AsNoTracking().SingleAsync(x => x.CompetenciaId == b.CompetenciaId);
            c.Efetiva.ShouldBeTrue();
            c.SubstitutoComBatida.ShouldBeTrue();
            c.TitularDiaPontoId.ShouldBe(b.DiaTitular);

            var l = await db.LinhasMedicao.AsNoTracking().SingleAsync(x => x.CompetenciaId == b.CompetenciaId);
            (l.LinhaPlanilha, l.DiasPagosPonto, l.DiasPagosMedicao, l.FaltaDiasSollo, l.LicencaDias)
                .ShouldBe((7, 30.5m, 31m, (decimal?)0m, 12));

            var p = await db.Pendencias.AsNoTracking().SingleAsync(x => x.CompetenciaId == b.CompetenciaId);
            p.Advertencia.ShouldBeTrue();
            p.LinhaPlanilha.ShouldBe(7);
            p.Dados.Proposta!.FaltaDias.ShouldBe(0.5m);
            p.Dados.Divergencias.Single().ValorSistema.ShouldBe(7032.62m);

            (await db.ItensImr.AsNoTracking().SingleAsync(x => x.CompetenciaId == b.CompetenciaId)).Subtotal.ShouldBe(2);
            return 0;
        });
    }

    [FactSkipSemBanco]
    public async Task Apagar_paginas_e_cartoes_no_reprocessamento_solta_a_ligacao_sem_erro()
    {
        var b = await PrepararAsync("2100-02", 2);
        await fixture.NoBancoAsync(async db =>
        {
            db.Ocorrencias.Add(new Ocorrencia
            {
                CompetenciaId = b.CompetenciaId, ColaboradorId = b.Titular, DataInicio = new DateOnly(2100, 2, 5),
                DataFim = new DateOnly(2100, 2, 5), Tipo = TipoOcorrencia.FaltaInjustificada, Origem = OrigemOcorrencia.Ponto,
                DiaPontoId = b.DiaTitular, PaginaAnexaId = b.Pagina,
            });
            db.Coberturas.Add(new Cobertura
            {
                CompetenciaId = b.CompetenciaId, Data = new DateOnly(2100, 2, 5), TitularId = b.Titular,
                SubstitutoNomeLido = "SUBSTITUTO FICTICIO", TitularDiaPontoId = b.DiaTitular,
            });
            await db.SaveChangesAsync();
            return 0;
        });

        // Como o processador faz (ExecuteDelete direto no banco).
        await fixture.NoBancoAsync(async db =>
        {
            await db.PaginasAnexas.Where(x => x.CompetenciaId == b.CompetenciaId).ExecuteDeleteAsync();
            await db.CartoesPonto.Where(x => x.CompetenciaId == b.CompetenciaId).ExecuteDeleteAsync();
            return 0;
        });

        await fixture.NoBancoAsync(async db =>
        {
            var o = await db.Ocorrencias.AsNoTracking().SingleAsync(x => x.CompetenciaId == b.CompetenciaId);
            o.PaginaAnexaId.ShouldBeNull();
            o.DiaPontoId.ShouldBeNull();
            (await db.Coberturas.AsNoTracking().SingleAsync(x => x.CompetenciaId == b.CompetenciaId)).TitularDiaPontoId.ShouldBeNull();
            return 0;
        });
    }

    [FactSkipSemBanco]
    public async Task Chave_de_identidade_repetida_na_competencia_e_recusada_e_manuais_sem_chave_convivem()
    {
        var b = await PrepararAsync("2100-03", 3);
        Pendencia Nova(string? chave) => new()
        {
            CompetenciaId = b.CompetenciaId, Regra = chave is null ? RegraId.Manual : RegraId.R01, Severidade = Severidade.Pendencia,
            ColaboradorId = b.Titular, Titulo = "Fictícia", Texto = "Texto fictício.", SecaoOficio = 3, ChaveIdentidade = chave,
            CriadaEm = DateTimeOffset.UtcNow, AtualizadaEm = DateTimeOffset.UtcNow,
        };

        await fixture.NoBancoAsync(async db =>
        {
            db.Pendencias.AddRange(Nova(null), Nova(null), Nova("R01|x"));
            await db.SaveChangesAsync();
            return 0;
        });

        await Should.ThrowAsync<DbUpdateException>(() => fixture.NoBancoAsync(async db =>
        {
            db.Pendencias.Add(Nova("R01|x"));
            await db.SaveChangesAsync();
            return 0;
        }));

        (await fixture.NoBancoAsync(db => db.Pendencias.CountAsync(p => p.CompetenciaId == b.CompetenciaId))).ShouldBe(3);
    }

    // ---------- Apoio ----------

    private sealed record Base(Guid CompetenciaId, Guid Titular, Guid Substituto, Guid CargoId, Guid DiaTitular, Guid Pagina);

    /// <summary>Competência, dois colaboradores fictícios, um cartão com um dia e uma página anexa.</summary>
    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
        var ano = int.Parse(mes[..4]);
        var mesNumero = int.Parse(mes[5..]);

        return await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var cargoId = (await db.Cargos.FirstAsync(c => c.ContratoId == contratoId)).Id;
            var pdf = new ArquivoImportado
            {
                CompetenciaId = competenciaId, Tipo = TipoArquivo.PontoPdf, NomeOriginal = "ficticio.pdf",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio.pdf", TamanhoBytes = 1,
                Sha256 = new string('a', 64), EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            db.ArquivosImportados.Add(pdf);

            var titular = new Colaborador(contratoId, $"102.000.{n:000}-XX", $"TITULAR FICTICIO {mes}", null);
            var substituto = new Colaborador(contratoId, $"102.001.{n:000}-XX", $"SUBSTITUTO FICTICIO {mes}", null);
            db.Colaboradores.AddRange(titular, substituto);

            var dia = new DiaPonto { Data = new DateOnly(ano, mesNumero, 5), DiaSemana = "SEG" };
            db.CartoesPonto.Add(new CartaoPonto
            {
                CompetenciaId = competenciaId, ArquivoId = pdf.Id, ColaboradorId = titular.Id, PaginaPdf = 1,
                Layout = LayoutCartao.Estendido, Dias = [dia],
            });
            var pagina = new PaginaAnexa(competenciaId, pdf.Id, 300, 300);
            db.PaginasAnexas.Add(pagina);
            await db.SaveChangesAsync();
            return new Base(competenciaId, titular.Id, substituto.Id, cargoId, dia.Id, pagina.Id);
        });
    }
}
