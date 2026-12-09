using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Etapa 3c, passo 4 (docs/02 3.5-A, v0.8): <c>GET /documentos-por-colaborador</c> (calculado na leitura),
/// <c>PaginaAnexaDto.datas</c> e o <c>PUT</c> de página com <c>datas</c>. Dados fictícios: meses 2072-xx; CPFs gerados por
/// <see cref="CpfFicticio"/> a partir de "720nn000x".
/// <para>Cenário: Alfa tem atestado nos dias 04, 05 e 06, os dois primeiros ligados (no processamento) à pág. 300,
/// só sugerida, e cartão na pág. 7. Beta tem atestado no dia 10, sem página e sem cartão. Acácio não tem dia que exija
/// documento, só a pág. 302 confirmada. A pág. 301 está sem sugestão.</para>
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class DocumentosPorColaboradorApiTests(ApiFixture fixture)
{
    private sealed record Base(
        Guid CompetenciaId, MesCompetencia Mes, Guid PdfId, string Sha, Guid AlfaId, Guid BetaId, Guid AcacioId,
        Guid Pagina300, Guid Pagina301, Guid Pagina302)
    {
        public DateOnly Dia(int d) => new(Mes.Ano, Mes.Mes, d);
    }

    private static string RotaDocumentos(Base b) => $"/api/v1/competencias/{b.CompetenciaId}/documentos-por-colaborador";

    private static string RotaPagina(Base b, Guid pagina) => $"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas/{pagina}";

    [FactSkipSemBanco]
    public async Task Lista_por_colaborador_com_situacao_resumo_cartao_e_ordem()
    {
        var b = await PrepararAsync("2072-01", 1);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.GetAsync(RotaDocumentos(b));
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var itens = (await resposta.Content.ReadFromJsonAsync<List<DocumentosColaboradorDto>>(ApiFixture.Json))!;

        // Quem tem dia sem documento ou sugerido vem primeiro (por nome); Acácio, só com página, por último.
        itens.Select(i => i.Colaborador.Id).ToArray().ShouldBe(new[] { b.AlfaId, b.BetaId, b.AcacioId });

        var alfa = itens[0];
        alfa.Resumo.ShouldBe("3 dias de atestado no ponto (04, 05 e 06/01): 2 com página sugerida, 1 sem documento");
        alfa.Resumo.ShouldNotContain("ALFA");
        alfa.Cartao.ShouldBe(new CartaoPaginaDto(b.PdfId, 7));
        alfa.Dias.Select(d => d.Data).ToArray().ShouldBe(new[] { b.Dia(4), b.Dia(5), b.Dia(6) });
        alfa.Dias.Select(d => d.Situacao).ToArray()
            .ShouldBe(new[] { SituacaoDocumento.Sugerido, SituacaoDocumento.Sugerido, SituacaoDocumento.SemDocumento });
        alfa.Dias[0].Tipo.ShouldBe(TipoOcorrencia.AtestadoMedico);
        alfa.Dias[0].Fracao.ShouldBe(1m);
        alfa.Dias[0].PaginaAnexaIds.ToArray().ShouldBe(new[] { b.Pagina300 });
        alfa.Dias[2].PaginaAnexaIds.ShouldBeEmpty();
        alfa.Dias.ShouldAllBe(d => d.AnexoIds.Count == 0);
        alfa.Paginas.Single().Id.ShouldBe(b.Pagina300);
        alfa.Paginas.Single().Datas.ShouldBeEmpty(); // só sugerida
        alfa.Contagens.ShouldBe(new ContagensDocumentosDto(0, 2, 1));

        var beta = itens[1];
        beta.Cartao.ShouldBeNull();
        beta.Resumo.ShouldBe("1 dia de atestado no ponto (10/01): 1 sem documento");

        var acacio = itens[2];
        acacio.Dias.ShouldBeEmpty();
        acacio.Resumo.ShouldBe("Nenhum dia do ponto exige documento; 1 página anexa.");
        acacio.Paginas.Single().Id.ShouldBe(b.Pagina302);

        // Filtro por situação.
        var sugeridos = (await fiscal.GetFromJsonAsync<List<DocumentosColaboradorDto>>($"{RotaDocumentos(b)}?situacao=Sugerido", ApiFixture.Json))!;
        sugeridos.Select(i => i.Colaborador.Id).ToArray().ShouldBe(new[] { b.AlfaId });
        var semDocumento = (await fiscal.GetFromJsonAsync<List<DocumentosColaboradorDto>>($"{RotaDocumentos(b)}?situacao=SemDocumento", ApiFixture.Json))!;
        semDocumento.Select(i => i.Colaborador.Id).ToArray().ShouldBe(new[] { b.AlfaId, b.BetaId });

        // GET com dado de colaborador: auditado.
        var leituras = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .CountAsync(l => l.EntidadeId == b.CompetenciaId.ToString() && l.Entidade == "Colaborador" && l.Acao.Contains("documentos-por-colaborador")));
        leituras.ShouldBe(3);
    }

    [FactSkipSemBanco]
    public async Task Confirmar_a_pagina_sugerida_muda_o_dia_para_Comprovado_sem_reprocessar()
    {
        var b = await PrepararAsync("2072-02", 2);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PutAsJsonAsync(RotaPagina(b, b.Pagina300),
            new { colaboradorId = b.AlfaId, tipoAnexo = "AtestadoMedico", descartar = false });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pagina = (await resposta.Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!;
        pagina.Datas.ToArray().ShouldBe(new[] { b.Dia(4), b.Dia(5) }); // sem escolha: os dias do vínculo automático

        var alfa = (await ListarAsync(fiscal, b)).Single(i => i.Colaborador.Id == b.AlfaId);
        alfa.Dias.Select(d => d.Situacao).ToArray()
            .ShouldBe(new[] { SituacaoDocumento.Comprovado, SituacaoDocumento.Comprovado, SituacaoDocumento.SemDocumento });
        alfa.Contagens.ShouldBe(new ContagensDocumentosDto(2, 0, 1));
        alfa.Paginas.Single().Datas.ToArray().ShouldBe(new[] { b.Dia(4), b.Dia(5) });

        // A lista de páginas também traz as datas.
        var paginas = (await fiscal.GetFromJsonAsync<List<PaginaAnexaDto>>($"/api/v1/competencias/{b.CompetenciaId}/paginas-anexas", ApiFixture.Json))!;
        paginas.Single(p => p.Id == b.Pagina300).Datas.Count.ShouldBe(2);
        paginas.Single(p => p.Id == b.Pagina301).Datas.ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Datas_escolhidas_no_PUT_comprovam_o_dia_e_ficam_guardadas_para_o_reprocessamento()
    {
        var b = await PrepararAsync("2072-03", 3);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // A pág. 301 (sem sugestão) é o atestado do dia 06 de Alfa: a fiscalização marca o quadradinho do dia.
        var resposta = await fiscal.PutAsJsonAsync(RotaPagina(b, b.Pagina301),
            new { colaboradorId = b.AlfaId, tipoAnexo = "AtestadoMedico", descartar = false, datas = new[] { b.Dia(6), b.Dia(6) } });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await resposta.Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!.Datas.ToArray().ShouldBe(new[] { b.Dia(6) });

        var alfa = (await ListarAsync(fiscal, b)).Single(i => i.Colaborador.Id == b.AlfaId);
        alfa.Dias[2].Situacao.ShouldBe(SituacaoDocumento.Comprovado);
        alfa.Dias[2].PaginaAnexaIds.ToArray().ShouldBe(new[] { b.Pagina301 });
        alfa.Dias[0].Situacao.ShouldBe(SituacaoDocumento.Sugerido); // os outros dias não mudam

        var decisao = await fixture.NoBancoAsync(db => db.DecisoesPaginasAnexas.AsNoTracking().SingleAsync(d => d.Sha256Pdf == b.Sha && d.Pagina == 301));
        decisao.Datas.ToArray().ShouldBe(new[] { b.Dia(6) });
        var log = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == b.Pagina301.ToString()).OrderByDescending(l => l.Em).FirstAsync());
        log.Detalhes.ShouldNotBeNull();
        log.Detalhes.ShouldContain(b.Dia(6).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        // Sem datas, volta ao vínculo automático, que já roda no PUT (09/12): o dia 06 é o único livre de Alfa.
        (await fiscal.PutAsJsonAsync(RotaPagina(b, b.Pagina301), new { colaboradorId = b.AlfaId, tipoAnexo = "AtestadoMedico", descartar = false }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fixture.NoBancoAsync(db => db.PaginasAnexas.AsNoTracking().SingleAsync(p => p.Id == b.Pagina301))).Datas.ShouldBeEmpty();
        var depois = (await ListarAsync(fiscal, b)).Single(i => i.Colaborador.Id == b.AlfaId);
        depois.Dias[2].Situacao.ShouldBe(SituacaoDocumento.Comprovado);
        depois.Dias[0].Situacao.ShouldBe(SituacaoDocumento.Sugerido);
    }

    [FactSkipSemBanco]
    public async Task Confirmar_sem_datas_pagina_que_o_processamento_nao_ligou_comprova_na_hora()
    {
        var b = await PrepararAsync("2072-06", 6);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        (await ListarAsync(fiscal, b)).Single(i => i.Colaborador.Id == b.BetaId).Dias.Single().Situacao
            .ShouldBe(SituacaoDocumento.SemDocumento);

        // A pág. 301 (sem sugestão, não ligada) é o atestado de Beta. O PDF fictício não está no armazenamento: o vínculo
        // segue sem as datas escritas na página (primeiro período livre de tipo compatível).
        var resposta = await fiscal.PutAsJsonAsync(RotaPagina(b, b.Pagina301),
            new { colaboradorId = b.BetaId, tipoAnexo = "AtestadoMedico", descartar = false });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await resposta.Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!.Datas.ToArray().ShouldBe(new[] { b.Dia(10) });
        var beta = (await ListarAsync(fiscal, b)).Single(i => i.Colaborador.Id == b.BetaId);
        beta.Dias.Single().Situacao.ShouldBe(SituacaoDocumento.Comprovado);
        beta.Dias.Single().PaginaAnexaIds.ToArray().ShouldBe(new[] { b.Pagina301 });
        beta.Contagens.ShouldBe(new ContagensDocumentosDto(1, 0, 0));

        // A ligação fica no banco e no LogAcesso (só a data).
        (await fixture.NoBancoAsync(db => db.Ocorrencias.AsNoTracking().SingleAsync(o => o.ColaboradorId == b.BetaId)))
            .PaginaAnexaId.ShouldBe(b.Pagina301);
        var log = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == b.Pagina301.ToString()).OrderByDescending(l => l.Em).FirstAsync());
        var detalhes = log.Detalhes.ShouldNotBeNull();
        detalhes.ShouldContain("diasLigados");
        detalhes.ShouldContain(b.Dia(10).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));

        // A página de um tipo que não serve ao atestado não liga nada.
        var outra = await fiscal.PutAsJsonAsync(RotaPagina(b, b.Pagina300),
            new { colaboradorId = b.BetaId, tipoAnexo = "DeclaracaoComparecimento", descartar = false });
        (await outra.Content.ReadFromJsonAsync<PaginaAnexaDto>(ApiFixture.Json))!.Datas.ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Datas_sem_ocorrencia_que_exija_documento_dao_422_e_descartar_com_datas_400()
    {
        var b = await PrepararAsync("2072-04", 4);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // Dia 07: Alfa não tem ocorrência. Dia 10: a ocorrência é de Beta, não de Alfa.
        var resposta = await fiscal.PutAsJsonAsync(RotaPagina(b, b.Pagina301),
            new { colaboradorId = b.AlfaId, tipoAnexo = "AtestadoMedico", descartar = false, datas = new[] { b.Dia(6), b.Dia(7), b.Dia(10) } });
        resposta.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var texto = await resposta.Content.ReadAsStringAsync();
        texto.ShouldContain("07/04/2072");
        texto.ShouldContain("10/04/2072");
        texto.ShouldNotContain("06/04/2072");
        texto.ShouldNotContain("ALFA");

        (await fiscal.PutAsJsonAsync(RotaPagina(b, b.Pagina301), new { colaboradorId = (Guid?)null, tipoAnexo = (string?)null, descartar = true, datas = new[] { b.Dia(6) } }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Nada foi gravado.
        var pagina = await fixture.NoBancoAsync(db => db.PaginasAnexas.AsNoTracking().SingleAsync(p => p.Id == b.Pagina301));
        pagina.Status.ShouldBe(StatusVinculo.SemSugestao);
        pagina.Datas.ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Permissoes_da_leitura()
    {
        var b = await PrepararAsync("2072-05", 5);
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        (await leitura.GetAsync(RotaDocumentos(b))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await sollo.GetAsync(RotaDocumentos(b))).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // Fase 1: solloOperaEnvio desligado
        (await leitura.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}/documentos-por-colaborador")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await leitura.PutAsJsonAsync(RotaPagina(b, b.Pagina301), new { colaboradorId = b.AlfaId, tipoAnexo = (string?)null, descartar = false, datas = new[] { b.Dia(6) } }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            (await sollo.GetAsync(RotaDocumentos(b))).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
    }

    // ---------- Apoio ----------

    private static async Task<List<DocumentosColaboradorDto>> ListarAsync(HttpClient cliente, Base b) =>
        (await cliente.GetFromJsonAsync<List<DocumentosColaboradorDto>>(RotaDocumentos(b), ApiFixture.Json))!;

    private async Task<Base> PrepararAsync(string mesTexto, int n)
    {
        var mes = MesCompetencia.Parse(mesTexto);
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = mesTexto });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
        var sha = $"72{n:00}".PadRight(64, 'e');
        DateOnly Dia(int d) => new(mes.Ano, mes.Mes, d);

        return await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var pdf = new ArquivoImportado
            {
                CompetenciaId = competenciaId, Tipo = TipoArquivo.PontoPdf, NomeOriginal = "ficticio.pdf",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio.pdf", TamanhoBytes = 1, Sha256 = sha,
                EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            var alfa = new Colaborador(contratoId, CpfFicticio.Gerar($"720{n:00}0001"), $"ALFA FICTICIA {mesTexto}", null);
            var beta = new Colaborador(contratoId, CpfFicticio.Gerar($"720{n:00}0002"), $"BETA FICTICIA {mesTexto}", null);
            var acacio = new Colaborador(contratoId, CpfFicticio.Gerar($"720{n:00}0003"), $"ACACIO FICTICIO {mesTexto}", null);
            db.ArquivosImportados.Add(pdf);
            db.Colaboradores.AddRange(alfa, beta, acacio);

            var p300 = new PaginaAnexa(competenciaId, pdf.Id, 300, 300);
            p300.Sugerir(alfa.Id, OrigemSugestao.Nome);
            var p301 = new PaginaAnexa(competenciaId, pdf.Id, 301, 301);
            var p302 = new PaginaAnexa(competenciaId, pdf.Id, 302, 302);
            p302.Confirmar(acacio.Id, TipoAnexo.Outro, usuarioId, DateTimeOffset.UtcNow);
            db.PaginasAnexas.AddRange(p300, p301, p302);

            db.CartoesPonto.Add(new CartaoPonto
            {
                CompetenciaId = competenciaId, ArquivoId = pdf.Id, ColaboradorId = alfa.Id, PaginaPdf = 7, Layout = LayoutCartao.Estendido,
            });

            Ocorrencia Atestado(Colaborador c, int dia, PaginaAnexa? ligada) => new()
            {
                CompetenciaId = competenciaId, ColaboradorId = c.Id, DataInicio = Dia(dia), DataFim = Dia(dia),
                Tipo = TipoOcorrencia.AtestadoMedico, Tratamento = Tratamento.SemCobertura, Origem = OrigemOcorrencia.Ponto,
                DocumentoExigido = TipoAnexo.AtestadoMedico, ContaComoAusencia = true, PaginaAnexaId = ligada?.Id,
            };
            db.Ocorrencias.AddRange(Atestado(alfa, 4, p300), Atestado(alfa, 5, p300), Atestado(alfa, 6, null), Atestado(beta, 10, null));

            await db.SaveChangesAsync();
            return new Base(competenciaId, mes, pdf.Id, sha, alfa.Id, beta.Id, acacio.Id, p300.Id, p301.Id, p302.Id);
        });
    }
}
