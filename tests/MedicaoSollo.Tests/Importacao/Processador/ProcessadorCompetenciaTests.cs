using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Tests.Integracao;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Importacao.Processador;

/// <summary>
/// Passo 6, tema 3: o serviço de processamento contra o banco de testes, com dados FICTÍCIOS em memória (D8: os
/// arquivos reais nunca vão para um banco). Meses 2090-xx (todos de 31 dias, como agosto) e CPFs 9nn.*, só desta classe.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ProcessadorCompetenciaTests(ApiFixture fixture, ITestOutputHelper saida)
{
    private sealed record Base(Guid ContratoId, Guid CompetenciaId, Guid PlanilhaId, Guid PdfId, string ShaPdf, Guid UsuarioId, MesCompetencia Mes);

    [FactSkipSemBanco]
    public async Task Primeiro_processamento_cria_cadastro_cartoes_linhas_e_paginas()
    {
        var b = await PrepararAsync("2090-01", 1);
        var (cpfAlfa, cpfBeta) = DadosProcessamento.Cpfs(1);
        var planilha = DadosProcessamento.Planilha(
            DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa, "123"),
            DadosProcessamento.Linha(3, "BETA E. DOS TESTES", "4567"),
            DadosProcessamento.Linha(4, "ZETA SEM CARTAO K."));

        var r = await ProcessarAsync(b, DadosProcessamento.Ponto(b.Mes, 1), planilha);

        r.Sucesso.ShouldBeTrue();
        r.ErrosLayout.ShouldBeEmpty();
        r.Contagens.CartoesLidos.ShouldBe(2);
        r.Contagens.DiasLidos.ShouldBe(62);
        r.Contagens.PaginasPdf.ShouldBe(4);
        r.Contagens.CartoesSemAssinatura.ShouldBe(1);
        r.Contagens.ColaboradoresPlanilha.ShouldBe(3);
        r.Contagens.LinhasPlanilhaConfirmadas.ShouldBe(1);
        r.Contagens.LinhasPlanilhaPendentes.ShouldBe(2);
        r.Contagens.PaginasAnexasPendentes.ShouldBe(2);
        r.Contagens.AnexosVinculados.ShouldBe(1); // etapa 3a: o atestado da pág. 3 (sugerido para Alfa) liga à ausência de 04/01

        r.Avisos.ShouldContain(a => a.Codigo == CodigosAvisoPonto.PaginaSemDono && a.Local == "Ponto pág. 4");
        r.Avisos.ShouldNotContain(a => a.Codigo == CodigosAvisoPonto.CpfSemPosto); // Beta está sugerido na linha 3
        r.Avisos.ShouldAllBe(a => !a.Mensagem.Contains("ALFA") && !a.Mensagem.Contains("BETA") && !a.Mensagem.Contains("XX"));

        await fixture.NoBancoAsync(async db =>
        {
            var alfa = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.ContratoId == b.ContratoId && c.Cpf == cpfAlfa);
            var beta = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.ContratoId == b.ContratoId && c.Cpf == cpfBeta);
            alfa.Nome.ShouldBe(DadosProcessamento.NomeAlfa);
            alfa.Matriculas.ToArray().ShouldBe(new[] { "00123" });
            alfa.Admissao.ShouldBe(new DateOnly(2026, 2, 1));
            (await db.Cargos.SingleAsync(c => c.Id == alfa.CargoAtualId)).Nome.ShouldBe("Assistente Administrativo II");
            (await db.Cargos.SingleAsync(c => c.Id == beta.CargoAtualId)).Nome.ShouldBe("Técnico em Secretariado");

            var cartoes = await db.CartoesPonto.AsNoTracking().Include(c => c.Dias)
                .Where(c => c.CompetenciaId == b.CompetenciaId).OrderBy(c => c.PaginaPdf).ToListAsync();
            cartoes.Select(c => c.ColaboradorId).ToArray().ShouldBe(new Guid?[] { alfa.Id, beta.Id });
            cartoes.Sum(c => c.Dias.Count).ShouldBe(62);
            cartoes.SelectMany(c => c.Dias).ShouldAllBe(d => d.Data.Year == 2090 && d.Data.Month == 1);

            var linhas = await db.LancamentosPlanilha.AsNoTracking()
                .Where(l => l.CompetenciaId == b.CompetenciaId).OrderBy(l => l.LinhaPlanilha).ToListAsync();
            linhas.Select(l => l.StatusVinculo).ToArray()
                .ShouldBe(new[] { StatusVinculo.Confirmado, StatusVinculo.Sugerido, StatusVinculo.SemSugestao });
            linhas[0].ColaboradorId.ShouldBe(alfa.Id);
            linhas[1].ColaboradorId.ShouldBe(beta.Id);
            linhas[1].NomeNormalizado.ShouldBe("BETA E DOS TESTES");

            var paginas = await db.PaginasAnexas.AsNoTracking()
                .Where(p => p.CompetenciaId == b.CompetenciaId).OrderBy(p => p.PaginaInicial).ToListAsync();
            paginas.Select(p => (p.PaginaInicial, p.Status, p.OrigemSugestao)).ToArray().ShouldBe(new[]
            {
                (3, StatusVinculo.Sugerido, (OrigemSugestao?)OrigemSugestao.Cpf),
                (4, StatusVinculo.SemSugestao, (OrigemSugestao?)null),
            });
            paginas[0].ColaboradorSugeridoId.ShouldBe(alfa.Id);

            var logs = await db.LogsAcesso.AsNoTracking()
                .Where(l => l.EntidadeId == alfa.Id.ToString() || l.EntidadeId == beta.Id.ToString()).ToListAsync();
            logs.Count.ShouldBe(2);
            logs.ShouldAllBe(l => l.Finalidade == "Colaborador criado pelo cartão de ponto" && l.UsuarioId == b.UsuarioId);
            return 0;
        });
    }

    [FactSkipSemBanco]
    public async Task Reprocessar_mantem_as_decisoes_e_nao_duplica_nada()
    {
        var b = await PrepararAsync("2090-03", 2);
        var ponto = DadosProcessamento.Ponto(b.Mes, 2);
        var planilha = DadosProcessamento.Planilha(
            DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa, "123"),
            DadosProcessamento.Linha(3, "BETA E. DOS TESTES", "4567"));
        await ProcessarAsync(b, ponto, planilha);

        // A fiscalização confirma a linha 3 (Beta) e a página 4 (escaneada), como fariam os PUT da seção 3.5-A.
        var confirmadoEm = new DateTimeOffset(2090, 3, 5, 12, 0, 0, TimeSpan.Zero);
        var betaId = await fixture.NoBancoAsync(async db =>
        {
            var linha = await db.LancamentosPlanilha.SingleAsync(l => l.CompetenciaId == b.CompetenciaId && l.LinhaPlanilha == 3);
            var beta = await db.Colaboradores.SingleAsync(c => c.Id == linha.ColaboradorId);
            linha.Confirmar(beta.Id, b.UsuarioId, confirmadoEm);
            beta.RegistrarNomeAlternativo(linha.NomeNaPlanilha);

            var pagina = await db.PaginasAnexas.SingleAsync(p => p.CompetenciaId == b.CompetenciaId && p.PaginaInicial == 4);
            pagina.Confirmar(beta.Id, TipoAnexo.AtestadoMedico, b.UsuarioId, confirmadoEm);
            var decisao = new DecisaoPaginaAnexa(b.ContratoId, b.ShaPdf, 4);
            decisao.Registrar(pagina);
            db.DecisoesPaginasAnexas.Add(decisao);
            await db.SaveChangesAsync();
            return beta.Id;
        });

        var r = await ProcessarAsync(b, ponto, planilha);

        r.Sucesso.ShouldBeTrue();
        r.Contagens.LinhasPlanilhaConfirmadas.ShouldBe(2);
        r.Contagens.PaginasAnexasConfirmadas.ShouldBe(1);
        r.Avisos.ShouldNotContain(a => a.Codigo == CodigosAvisoPonto.PaginaSemDono); // a página 4 já tem dono
        r.Avisos.ShouldNotContain(a => a.Codigo == CodigosAvisoPlanilha.NomeSemVinculo);

        // Etapa 3a: Beta não tem ausência que exija atestado em março/2090 (férias no dia 5, um domingo; suspensão no 7).
        var aviso = r.Avisos.Single(a => a.Codigo == CodigosAvisoAnexo.SemOcorrencia);
        aviso.Arquivo.ShouldBe(ArquivoErroImportacao.Anexo);
        aviso.Local.ShouldBe("Ponto pág. 4");
        aviso.Mensagem.ShouldBe("Pág. 4: anexo sem ocorrência correspondente na data.");

        await fixture.NoBancoAsync(async db =>
        {
            (await db.CartoesPonto.CountAsync(c => c.CompetenciaId == b.CompetenciaId)).ShouldBe(2);
            (await db.LancamentosPlanilha.CountAsync(l => l.CompetenciaId == b.CompetenciaId)).ShouldBe(2);
            (await db.PaginasAnexas.CountAsync(p => p.CompetenciaId == b.CompetenciaId)).ShouldBe(2);
            (await db.Processamentos.CountAsync(p => p.CompetenciaId == b.CompetenciaId)).ShouldBe(2);

            var linha3 = await db.LancamentosPlanilha.AsNoTracking().SingleAsync(l => l.CompetenciaId == b.CompetenciaId && l.LinhaPlanilha == 3);
            linha3.StatusVinculo.ShouldBe(StatusVinculo.Confirmado); // pelo nome alternativo
            linha3.ColaboradorId.ShouldBe(betaId);
            linha3.ConfirmadoPorId.ShouldBe(b.UsuarioId); // D6: o autor da confirmação manual continua
            linha3.ConfirmadoEm.ShouldBe(confirmadoEm);

            var pagina4 = await db.PaginasAnexas.AsNoTracking().SingleAsync(p => p.CompetenciaId == b.CompetenciaId && p.PaginaInicial == 4);
            pagina4.Status.ShouldBe(StatusVinculo.Confirmado);
            pagina4.ColaboradorId.ShouldBe(betaId);
            pagina4.TipoAnexo.ShouldBe(TipoAnexo.AtestadoMedico);
            return 0;
        });
    }

    [FactSkipSemBanco]
    public async Task Erro_de_estrutura_grava_so_o_registro_e_mantem_os_dados_anteriores()
    {
        var b = await PrepararAsync("2090-05", 3);
        var ponto = DadosProcessamento.Ponto(b.Mes, 3);
        await ProcessarAsync(b, ponto, DadosProcessamento.Planilha(DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa)));

        var r = await ProcessarAsync(b, ponto, DadosProcessamento.PlanilhaSemCabecalho());

        r.Sucesso.ShouldBeFalse();
        r.ErrosLayout.Single().Codigo.ShouldBe(CodigosAvisoPlanilha.CabecalhoNaoEncontrado);
        r.ErrosLayout.Single().Arquivo.ShouldBe(ArquivoErroImportacao.Planilha);
        await fixture.NoBancoAsync(async db =>
        {
            (await db.LancamentosPlanilha.CountAsync(l => l.CompetenciaId == b.CompetenciaId)).ShouldBe(1); // D9
            (await db.CartoesPonto.CountAsync(c => c.CompetenciaId == b.CompetenciaId)).ShouldBe(2);
            (await db.Processamentos.CountAsync(p => p.CompetenciaId == b.CompetenciaId && !p.Sucesso)).ShouldBe(1);
            return 0;
        });
    }

    [FactSkipSemBanco]
    public async Task Cartao_de_outro_mes_bloqueia_com_periodo_divergente()
    {
        var b = await PrepararAsync("2090-07", 4);
        var pontoDeAgosto = DadosProcessamento.Ponto(MesCompetencia.De(2090, 8), 4);

        var r = await ProcessarAsync(b, pontoDeAgosto, DadosProcessamento.Planilha(DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa)));

        r.Sucesso.ShouldBeFalse();
        // Um único erro para o arquivo, com a contagem e até 3 páginas de exemplo (docs/02 seção 5).
        var erro = r.ErrosLayout.Single();
        erro.Codigo.ShouldBe(CodigosAvisoPonto.PeriodoDivergente);
        erro.Local.ShouldBe("Ponto");
        erro.Mensagem.ShouldBe("2 cartões têm período diferente de 07/2090 " +
            "(por exemplo, o da pág. 1 é de 01/08 a 31/08/2090; o da pág. 2 é de 01/08 a 31/08/2090).");
        (await fixture.NoBancoAsync(db => db.CartoesPonto.CountAsync(c => c.CompetenciaId == b.CompetenciaId))).ShouldBe(0);
    }

    [FactSkipSemBanco]
    public async Task Cadastro_existente_e_atualizado_pelo_cartao_com_auditoria()
    {
        var b = await PrepararAsync("2090-08", 5);
        var (cpfAlfa, cpfBeta) = DadosProcessamento.Cpfs(5);
        var alfaId = await fixture.NoBancoAsync(async db =>
        {
            var alfa = new Colaborador(b.ContratoId, cpfAlfa, "NOME ANTIGO FICTICIO M.", admissao: null);
            db.Colaboradores.Add(alfa);
            await db.SaveChangesAsync();
            return alfa.Id;
        });

        // Beta vem sem admissão legível (D2); a planilha só tem Alfa, então o cartão de Beta fica sem posto.
        var ponto = DadosProcessamento.Ponto(b.Mes, 5, c => c.Cpf == cpfBeta ? c with { Admissao = null } : c);
        var r = await ProcessarAsync(b, ponto, DadosProcessamento.Planilha(DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa)));

        r.Sucesso.ShouldBeTrue();
        r.Avisos.ShouldContain(a => a.Codigo == CodigosAvisoPonto.AdmissaoAusente && a.Local == "Ponto pág. 2");
        r.Avisos.ShouldContain(a => a.Codigo == CodigosAvisoPonto.CpfSemPosto && a.Local == "Ponto pág. 2");

        await fixture.NoBancoAsync(async db =>
        {
            var alfa = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.Id == alfaId);
            alfa.Nome.ShouldBe(DadosProcessamento.NomeAlfa); // D3: o cartão é a fonte do cadastro
            alfa.Matriculas.ToArray().ShouldBe(new[] { "00123" });
            alfa.Admissao.ShouldBe(new DateOnly(2026, 2, 1)); // estava vazia: preenchida pelo cartão
            alfa.CargoAtualId.ShouldNotBeNull();

            var beta = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.ContratoId == b.ContratoId && c.Cpf == cpfBeta);
            beta.Admissao.ShouldBeNull(); // D2: nunca inventa a data

            var log = await db.LogsAcesso.AsNoTracking().SingleAsync(l => l.EntidadeId == alfaId.ToString());
            log.Entidade.ShouldBe("Colaborador");
            log.Finalidade.ShouldBe("Cadastro atualizado pelo cartão de ponto");
            log.Detalhes.ShouldNotBeNull();
            // A coluna é jsonb: o Postgres devolve o JSON reformatado (com espaços), então lemos a estrutura, não o texto.
            using var json = JsonDocument.Parse(log.Detalhes);
            json.RootElement.GetProperty("pagina").GetInt32().ShouldBe(1);
            json.RootElement.GetProperty("mudancas").EnumerateArray()
                .Select(m => m.GetProperty("campo").GetString())
                .OrderBy(c => c, StringComparer.Ordinal)
                .ToArray()
                .ShouldBe(new[] { "admissao", "cargoId", "matricula", "nome" });
            return 0;
        });

        // Reprocessar sem mudança no cartão não gera novo log.
        await ProcessarAsync(b, ponto, DadosProcessamento.Planilha(DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa)));
        (await fixture.NoBancoAsync(db => db.LogsAcesso.CountAsync(l => l.EntidadeId == alfaId.ToString()))).ShouldBe(1);
    }

    /// <summary>
    /// D10: volume de agosto (273 cartões de 31 dias, 200 páginas anexas, 263 linhas) gravado no banco de testes.
    /// Dados fictícios gerados aqui. Imprime o tempo; o limite de 30 s é o da seção 3.6 para continuar síncrono.
    /// </summary>
    [FactSkipSemBanco]
    public async Task Volume_de_agosto_grava_em_menos_de_30_segundos()
    {
        var b = await PrepararAsync("2090-10", 6);
        var modelo = DadosProcessamento.Ponto(b.Mes, 6).Cartoes[0];
        var cartoes = Enumerable.Range(1, 273).Select(i => modelo with
        {
            Pagina = i,
            Cpf = $"{i:000}.906.000-XX",
            Nome = $"COLABORADOR FICTICIO {i:000} M.",
            Matricula = $"9{i:0000}",
        }).ToList();
        var paginas = Enumerable.Range(274, 200).Select(p => new PaginaNaoCartao(p, p % 9 != 0, [], " ATESTADO MEDICO FICTICIO ")).ToList();
        var ponto = new ResultadoLeituraPonto(473, cartoes, paginas, []);
        var planilha = DadosProcessamento.Planilha(Enumerable.Range(1, 263)
            .Select(i => DadosProcessamento.Linha(i + 1, $"COLABORADOR FICTICIO {i:000} M.", $"{i}")).ToArray());

        var r = await ProcessarAsync(b, ponto, planilha);

        saida.WriteLine($"VOLUME: {r.Contagens.CartoesLidos} cartões, {r.Contagens.DiasLidos} dias, " +
                        $"{r.Contagens.ColaboradoresPlanilha} linhas, {r.Contagens.PaginasPdf} páginas; duração {r.DuracaoMs} ms");
        r.Sucesso.ShouldBeTrue();
        r.Contagens.DiasLidos.ShouldBe(273 * 31);
        r.Contagens.LinhasPlanilhaConfirmadas.ShouldBe(263);
        r.Avisos.Count(a => a.Codigo == CodigosAvisoPonto.CpfSemPosto).ShouldBe(10); // 273 cartões, 263 linhas
        r.DuracaoMs.ShouldBeLessThan(30_000);
    }

    /// <summary>
    /// Etapa 3a, passo 2. Dezembro/2090 começa numa sexta: os dias 4 (seg), 5 (ter), 7 (qui) e 11 (seg) são úteis e o 10 é
    /// domingo. Alfa: atestado com "Cob.:" no dia 4, compensação no 5, motivo desconhecido no 7 (não vira ocorrência),
    /// óbito no 10 (domingo: fora) e abono no 11. Beta: "Sub.:" de Alfa no 4, férias no 5 e suspensão no 7.
    /// Passo 3: o "Cob.:" de Alfa cita Gama, que não tem cartão (SoTitular, efetiva), e o "Sub.:" de Beta diverge (R06).
    /// </summary>
    [FactSkipSemBanco]
    public async Task Ocorrencias_do_ponto_sao_geradas_ligadas_ao_atestado_e_recriadas_ao_reprocessar()
    {
        var b = await PrepararAsync("2090-12", 7);
        var (cpfAlfa, cpfBeta) = DadosProcessamento.Cpfs(7);
        var ponto = DadosProcessamento.Ponto(b.Mes, 7);
        var planilha = DadosProcessamento.Planilha(
            DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa, "123"),
            DadosProcessamento.Linha(3, "BETA E. DOS TESTES", "4567"));

        var r = await ProcessarAsync(b, ponto, planilha);

        r.Sucesso.ShouldBeTrue();
        r.Contagens.Ocorrencias.ShouldBe(5);
        r.Contagens.AnexosVinculados.ShouldBe(1);
        r.Contagens.AnexosSemVinculo.ShouldBe(0); // a pág. 4 não tem dono; a 3 foi ligada
        r.Avisos.ShouldNotContain(a => a.Codigo == CodigosAvisoAnexo.SemOcorrencia);

        await fixture.NoBancoAsync(async db =>
        {
            var alfa = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.ContratoId == b.ContratoId && c.Cpf == cpfAlfa);
            var beta = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.ContratoId == b.ContratoId && c.Cpf == cpfBeta);
            var pagina3 = await db.PaginasAnexas.AsNoTracking().SingleAsync(p => p.CompetenciaId == b.CompetenciaId && p.PaginaInicial == 3);
            pagina3.DatasLidas.ToArray().ShouldBe(new[] { new DateOnly(b.Mes.Ano, b.Mes.Mes, 4) }); // 3c-B: "04/mm/aaaa" no texto
            (await db.PaginasAnexas.AsNoTracking().SingleAsync(p => p.CompetenciaId == b.CompetenciaId && p.PaginaInicial == 4))
                .DatasLidas.ShouldBeEmpty(); // página imagem
            var ocorrencias = await db.Ocorrencias.AsNoTracking()
                .Where(o => o.CompetenciaId == b.CompetenciaId).OrderBy(o => o.DataInicio).ToListAsync();

            ocorrencias.Where(o => o.ColaboradorId == alfa.Id).Select(o => (o.DataInicio.Day, o.Tipo, o.Tratamento, o.PaginaAnexaId))
                .ToArray().ShouldBe(new[]
                {
                    (4, TipoOcorrencia.AtestadoMedico, Tratamento.Cobertura, (Guid?)pagina3.Id),
                    (5, TipoOcorrencia.Compensacao, Tratamento.Compensacao, (Guid?)null),
                    (11, TipoOcorrencia.AbonoSemCompensacao, Tratamento.SemCobertura, (Guid?)null),
                });
            ocorrencias.Where(o => o.ColaboradorId == beta.Id).Select(o => (o.DataInicio.Day, o.Tipo))
                .ToArray().ShouldBe(new[] { (5, TipoOcorrencia.Ferias), (7, TipoOcorrencia.Suspensao) });
            ocorrencias.ShouldAllBe(o => o.Origem == OrigemOcorrencia.Ponto && o.DiaPontoId != null);
            ocorrencias.ShouldAllBe(o => o.LocalOrigem!.StartsWith("Ponto pág. "));

            // Passo 3. Dia 4: Alfa declara "Cob.:" de Gama (sem cartão) e Beta declara "Sub.:" de Alfa, com batidas.
            var coberturas = await db.Coberturas.AsNoTracking()
                .Where(c => c.CompetenciaId == b.CompetenciaId).ToListAsync();
            coberturas.OrderBy(c => c.Status.ToString())
                .Select(c => (c.Data.Day, c.TitularId, c.SubstitutoId, c.Status, c.Efetiva, c.SubstitutoComBatida, c.Origem))
                .ToArray().ShouldBe(new[]
                {
                    (4, alfa.Id, (Guid?)beta.Id, StatusConciliacaoCobertura.Divergente, false, true, OrigemOcorrencia.Ponto),
                    (4, alfa.Id, (Guid?)null, StatusConciliacaoCobertura.SoTitular, true, false, OrigemOcorrencia.Ponto),
                });
            coberturas.ShouldAllBe(c => c.TitularDiaPontoId != null);
            ocorrencias.Single(o => o.ColaboradorId == alfa.Id && o.DataInicio.Day == 4).SubstitutoId.ShouldBeNull(); // vale a efetiva

            // Cada ponta aponta quem ela mesma citou.
            var diasCobertura = await db.DiasPonto.AsNoTracking()
                .Where(d => d.CoberturaTipo != null && db.CartoesPonto.Any(c => c.Id == d.CartaoPontoId && c.CompetenciaId == b.CompetenciaId))
                .Select(d => new { d.CoberturaTipo, d.CoberturaColaboradorId })
                .ToListAsync();
            diasCobertura.Single(d => d.CoberturaTipo == TipoCoberturaPonto.Cob).CoberturaColaboradorId.ShouldBeNull();
            diasCobertura.Single(d => d.CoberturaTipo == TipoCoberturaPonto.Sub).CoberturaColaboradorId.ShouldBe(alfa.Id);

            // Passo 4: uma linha da medição por linha CONFIRMADA da planilha; valores do cargo pela tabela.
            var confirmadas = await db.LancamentosPlanilha.CountAsync(l => l.CompetenciaId == b.CompetenciaId && l.StatusVinculo == StatusVinculo.Confirmado);
            (await db.LinhasMedicao.CountAsync(l => l.CompetenciaId == b.CompetenciaId)).ShouldBe(confirmadas);
            var recepcionista = await db.Cargos.AsNoTracking().Include(c => c.Valores)
                .SingleAsync(c => c.ContratoId == b.ContratoId && c.Nome == "Recepcionista");
            var tabela = recepcionista.ValorVigenteEm(new DateOnly(2090, 12, 1))!;
            var linha = await db.LinhasMedicao.AsNoTracking().SingleAsync(l => l.CompetenciaId == b.CompetenciaId && l.ColaboradorId == alfa.Id);
            (linha.CargoId, linha.LinhaPlanilha, linha.ValorPosto, linha.Remuneracao).ShouldBe((recepcionista.Id, 2, tabela.ValorPosto, tabela.Remuneracao));
            // A planilha fictícia não lança K, L nem O: a Sollo "paga" o mês todo (31) e prevalece o ponto.
            linha.DiasPagosMedicao.ShouldBe(31m);
            (linha.DiasFaturados, linha.CoberturaDias).ShouldBe((31m, 1m)); // o atestado do dia 4 teve "Cob.:" (SoTitular, efetiva)
            linha.FaltaDias.ShouldBeGreaterThanOrEqualTo(2m);              // dia 4 (coberto) e dia 7 (motivo desconhecido), no mínimo
            linha.DiasPagosPonto.ShouldBe(31m - linha.FaltaDias + 1m);
            linha.TotalPosto.ShouldBe(CalculadoraMedicao.Arredondar(linha.DiasPagosPonto * (tabela.ValorPosto / 31)));
            linha.Glosa.ShouldBe(tabela.ValorPosto - linha.TotalPosto);
            return 0;
        });
        r.Contagens.Coberturas.ShouldBe(2);
        var idLinhaAlfa = await fixture.NoBancoAsync(db => db.LinhasMedicao
            .Where(l => l.CompetenciaId == b.CompetenciaId && l.LinhaPlanilha == 2).Select(l => l.Id).SingleAsync());

        // Passo 5: pendências. Dia 4 de Alfa: R05 ("Cob.:" de quem não tem cartão) e R06 (o "Sub.:" de Beta diverge).
        // A Sollo "paga" 31 dias e o ponto menos: R09 faturado a mais, com as datas da R01.
        var (alfaId, pendencias) = await fixture.NoBancoAsync(async db =>
        {
            var alfa = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.ContratoId == b.ContratoId && c.Cpf == cpfAlfa);
            var lista = await db.Pendencias.AsNoTracking().Where(p => p.CompetenciaId == b.CompetenciaId).ToListAsync();
            return (alfa.Id, lista);
        });
        pendencias.Count.ShouldBe(r.Contagens.Pendencias.Novas);
        r.Contagens.Pendencias.PorRegra.Values.Sum().ShouldBe(pendencias.Count);
        pendencias.ShouldAllBe(p => p.Status == StatusPendencia.Aberta && p.ChaveIdentidade != null);
        foreach (var regra in new[] { RegraId.R05, RegraId.R06 })
        {
            var p = pendencias.Single(x => x.Regra == regra);
            (p.ColaboradorId, p.Datas.Single().Day, p.SecaoOficio, p.Severidade).ShouldBe(((Guid?)alfaId, 4, 2, Severidade.Pendencia));
        }

        var r09 = pendencias.Single(p => p.Regra == RegraId.R09 && p.ColaboradorId == alfaId);
        r09.Severidade.ShouldBe(Severidade.Pendencia);
        r09.Dados.DiasPagosMedicao.ShouldBe(31m);
        r09.Dados.Proposta.ShouldNotBeNull();
        var r01 = pendencias.Where(p => p.Regra == RegraId.R01 && p.ColaboradorId == alfaId).ToList();
        r01.ShouldNotBeEmpty();
        r01.SelectMany(p => p.Datas).Order().ToArray().ShouldBe(r09.Datas.ToArray());
        r01.ShouldAllBe(p => p.SecaoOficio == 3 && p.GlosaSugerida > 0);
        pendencias.ShouldNotContain(p => p.Texto.Contains("ALFA", StringComparison.OrdinalIgnoreCase)); // sem nome no texto

        // Passo 6: IMR automático. A R01 leva o indicador e os pontos; a R05 não gera IMR.
        r01.ShouldAllBe(p => p.IndicadorImr == IndicadorImr.Cobertura && p.PontosImr == 5);
        pendencias.Single(p => p.Regra == RegraId.R05).PontosImr.ShouldBeNull();
        var todasR01 = pendencias.Where(p => p.Regra == RegraId.R01).Select(p => p.Id).Order().ToArray();
        var itensImr = await fixture.NoBancoAsync(db => db.ItensImr.AsNoTracking().Where(i => i.CompetenciaId == b.CompetenciaId).ToListAsync());
        itensImr.Count.ShouldBe(4);
        var cobertura = itensImr.Single(i => i.Indicador == IndicadorImr.Cobertura);
        (cobertura.Origem, cobertura.PontosPorOcorrencia, cobertura.Ocorrencias).ShouldBe((OrigemItemImr.Automatico, 5, todasR01.Length));
        cobertura.PendenciaIds.Order().ToArray().ShouldBe(todasR01);

        // Documentos de Alfa: o atestado do dia 4 está ligado à pág. 3, mas só sugerida (R08 cita a página); a compensação
        // do dia 5 não tem o e-mail da chefia (R04); o abono do dia 11 não tem e-mail de dispensa (R02, além da R01).
        var r08 = pendencias.Single(p => p.Regra == RegraId.R08 && p.ColaboradorId == alfaId);
        r08.Datas.Single().Day.ShouldBe(4);
        r08.Texto.ShouldContain("pág. 3");
        pendencias.Single(p => p.Regra == RegraId.R04 && p.ColaboradorId == alfaId).Datas.Single().Day.ShouldBe(5);
        pendencias.Single(p => p.Regra == RegraId.R02 && p.ColaboradorId == alfaId).Datas.Single().Day.ShouldBe(11);

        // Antes de reprocessar: a Sollo respondeu a R06, e há uma pendência automática antiga cuja chave não volta.
        await fixture.NoBancoAsync(async db =>
        {
            var r06 = await db.Pendencias.SingleAsync(p => p.CompetenciaId == b.CompetenciaId && p.Regra == RegraId.R06);
            r06.Status = StatusPendencia.Respondida;
            db.Pendencias.Add(new Pendencia
            {
                CompetenciaId = b.CompetenciaId, Regra = RegraId.R01, Severidade = Severidade.Pendencia, ColaboradorId = alfaId,
                Datas = [new DateOnly(2090, 12, 1)], Titulo = "Fictícia", Texto = "Texto fictício.", SecaoOficio = 3,
                ChaveIdentidade = $"R01|{alfaId}|2090-12-01", CriadaEm = DateTimeOffset.UtcNow, AtualizadaEm = DateTimeOffset.UtcNow,
            });
            await db.SaveChangesAsync();
            return 0;
        });

        // Reprocessar recria (não duplica) e liga de novo à página recriada.
        var r2 = await ProcessarAsync(b, ponto, planilha);
        (r2.Contagens.Pendencias.Novas, r2.Contagens.Pendencias.Mantidas, r2.Contagens.Pendencias.ResolvidasPorReprocessamento)
            .ShouldBe((0, pendencias.Count, 1));
        await fixture.NoBancoAsync(async db =>
        {
            var depois = await db.Pendencias.AsNoTracking().Where(p => p.CompetenciaId == b.CompetenciaId).ToListAsync();
            depois.Count.ShouldBe(pendencias.Count + 1);
            pendencias.Select(p => p.Id).ShouldAllBe(id => depois.Any(d => d.Id == id)); // ids estáveis
            depois.Single(p => p.Regra == RegraId.R06).Status.ShouldBe(StatusPendencia.Respondida);
            depois.Single(p => p.ChaveIdentidade == $"R01|{alfaId}|2090-12-01").Status.ShouldBe(StatusPendencia.ResolvidaPorReprocessamento);

            // IMR refeito no lugar: ainda 4 itens; a R01 antiga, resolvida, não conta.
            var itens = await db.ItensImr.AsNoTracking().Where(i => i.CompetenciaId == b.CompetenciaId).ToListAsync();
            itens.Count.ShouldBe(4);
            itens.Single(i => i.Indicador == IndicadorImr.Cobertura).PendenciaIds.Order().ToArray().ShouldBe(todasR01);
            return 0;
        });
        await fixture.NoBancoAsync(async db =>
        {
            (await db.Ocorrencias.CountAsync(o => o.CompetenciaId == b.CompetenciaId)).ShouldBe(5);
            (await db.Coberturas.CountAsync(c => c.CompetenciaId == b.CompetenciaId)).ShouldBe(2);
            // A linha da medição é atualizada no lugar: o id não muda (o AjusteManual da etapa 4 aponta para ele).
            (await db.LinhasMedicao.Where(l => l.CompetenciaId == b.CompetenciaId && l.LinhaPlanilha == 2).Select(l => l.Id).SingleAsync())
                .ShouldBe(idLinhaAlfa);
            var pagina3 = await db.PaginasAnexas.AsNoTracking().SingleAsync(p => p.CompetenciaId == b.CompetenciaId && p.PaginaInicial == 3);
            (await db.Ocorrencias.CountAsync(o => o.CompetenciaId == b.CompetenciaId && o.PaginaAnexaId == pagina3.Id)).ShouldBe(1);
            return 0;
        });
    }

    // ---------- Apoio ----------

    private Task<Processamento> ProcessarAsync(Base b, ResultadoLeituraPonto ponto, ResultadoLeituraPlanilha planilha) =>
        fixture.NoBancoAsync(async db =>
        {
            var competencia = await db.Competencias.SingleAsync(c => c.Id == b.CompetenciaId);
            var arquivoPlanilha = await db.ArquivosImportados.AsNoTracking().SingleAsync(a => a.Id == b.PlanilhaId);
            var pdf = await db.ArquivosImportados.AsNoTracking().SingleAsync(a => a.Id == b.PdfId);
            var processador = new ProcessadorCompetencia(db, new LeitorFixo(ponto, planilha), TimeProvider.System);
            return await processador.ProcessarAsync(competencia, arquivoPlanilha, pdf,
                new ExecutorProcessamento(b.UsuarioId, "Fiscal de Teste", Perfil.Fiscal, "POST /teste/processar", "127.0.0.1"),
                CancellationToken.None);
        });

    /// <summary>Competência (pela API) e os dois arquivos registrados direto no banco (o conteúdo vem do LeitorFixo).</summary>
    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
        var sha = $"{n:00}".PadRight(64, 'e');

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
            var pdf = Arquivo(TipoArquivo.PontoPdf, ".pdf", sha);
            db.ArquivosImportados.AddRange(planilha, pdf);
            await db.SaveChangesAsync();
            return new Base(contratoId, competenciaId, planilha.Id, pdf.Id, sha, usuarioId, MesCompetencia.Parse(mes));
        });
    }
}
