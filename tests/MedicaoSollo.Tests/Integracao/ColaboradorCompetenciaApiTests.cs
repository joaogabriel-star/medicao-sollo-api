using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Pendencias;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// GET /competencias/{id}/colaboradores/{colaboradorId} (docs/02 seção 3.7, tela T06). Meses 2098-xx e CPFs 107.*
/// são só desta classe. Cenário fictício: ALFA (titular) faltou no dia 4 com atestado e BETA cobriu.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ColaboradorCompetenciaApiTests(ApiFixture fixture)
{
    private static string Url(Base b, Guid colaboradorId) => $"/api/v1/competencias/{b.CompetenciaId}/colaboradores/{colaboradorId}";

    [FactSkipSemBanco]
    public async Task Titular_ve_linha_cartao_dias_ocorrencia_cobertura_recebida_anexos_paginas_pendencias_e_ajustes()
    {
        var b = await PrepararAsync("2098-01", 1);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var dto = (await fiscal.GetFromJsonAsync<ColaboradorCompetenciaDto>(Url(b, b.Alfa), ApiFixture.Json))!;

        var linha = dto.Linha.ShouldNotBeNull();
        (linha.Colaborador.Id, linha.TotalPosto, linha.Glosa, linha.Ajustada).ShouldBe((b.Alfa, (decimal?)5800m, (decimal?)200m, true));

        var cartao = dto.Cartao.ShouldNotBeNull();
        (cartao.Layout, cartao.Lotacao, cartao.Jornada, cartao.Assinado, cartao.PaginaPdf, cartao.ArquivoId)
            .ShouldBe((LayoutCartao.Estendido, "LOTACAO FICTICIA", "08:00 AS 17:00", true, 7, b.Pdf));
        cartao.Rodape.ShouldBe(new RodapeCartaoDto(21, "-03:15", 1, 1, null));

        dto.Dias.Select(d => d.Data.Day).ToArray().ShouldBe(new[] { 3, 4 });
        var dia3 = dto.Dias[0];
        (dia3.TipoInterpretado, dia3.Carga).ShouldBe(("Normal", "08:00"));
        dia3.SaldoNegativo.ShouldBeNull();
        dia3.Cobertura.ShouldBeNull();
        dia3.Batidas.ToArray().ShouldBe(new[]
        {
            new BatidaDto("07:58", true), new BatidaDto("12:00", false), new BatidaDto("13:00", false), new BatidaDto("17:02", false),
        });
        var dia4 = dto.Dias[1];
        (dia4.TipoInterpretado, dia4.SaldoNegativo, dia4.ObservacaoBruta, dia4.Posto).ShouldBe(("AtestadoMedico", "08:00", "ATESTADO FICTICIO", "POSTO FICTICIO"));
        dia4.Batidas.ShouldBeEmpty();
        dia4.Cobertura.ShouldBe(new CoberturaDiaDto(TipoCoberturaPonto.Cob, "BETA EXEMP", b.Beta));

        var ocorrencia = dto.Ocorrencias.ShouldHaveSingleItem();
        (ocorrencia.Tipo, ocorrencia.Fracao, ocorrencia.Tratamento, ocorrencia.PaginaAnexaId).ShouldBe((TipoOcorrencia.AtestadoMedico, 1m, Tratamento.Cobertura, (Guid?)b.PaginaAlfa));
        ocorrencia.AnexoId.ShouldBeNull(); // a prova é a página do PDF único, não um "Outros documentos"
        ocorrencia.Substituto.ShouldBe(new PessoaDto(b.Beta, "BETA EXEMPLAR 2098-01"));

        var cobertura = dto.CoberturasRecebidas.ShouldHaveSingleItem();
        (cobertura.Titular.Id, cobertura.Substituto, cobertura.Status, cobertura.PrimeiraBatidaSubstituto)
            .ShouldBe((b.Alfa, new SubstitutoCoberturaDto(b.Beta, "BETA EXEMPLAR 2098-01"), StatusConciliacaoCobertura.Conciliada, "08:05"));
        dto.CoberturasRealizadas.ShouldBeEmpty();

        dto.Anexos.ShouldHaveSingleItem().NomeOriginal.ShouldBe("outro-documento.pdf");

        // A página confirmada e a só sugerida para ALFA; a de BETA fica fora.
        dto.PaginasAnexas.Select(p => p.PaginaInicial).ToArray().ShouldBe(new[] { 300, 301 });

        dto.Pendencias.ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R01);

        // O registro de reversão não aparece; o ajuste original sim, com o campo em camelCase.
        var ajuste = dto.Ajustes.ShouldHaveSingleItem();
        (ajuste.Campo, ajuste.ValorCalculado, ajuste.ValorAjustado, ajuste.Revertido).ShouldBe(("faltaDias", 1m, 0m, false));
        ajuste.Autor.ShouldNotBe("(usuário removido)");
    }

    [FactSkipSemBanco]
    public async Task Substituto_ve_a_cobertura_como_realizada_e_nao_ve_as_coisas_do_titular()
    {
        var b = await PrepararAsync("2098-02", 2);
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var dto = (await gestor.GetFromJsonAsync<ColaboradorCompetenciaDto>(Url(b, b.Beta), ApiFixture.Json))!;

        dto.CoberturasRealizadas.ShouldHaveSingleItem().Titular.ShouldBe(new PessoaDto(b.Alfa, "ALFA FICTICIA 2098-02"));
        dto.CoberturasRecebidas.ShouldBeEmpty();
        dto.Cartao.ShouldBeNull();
        dto.Dias.ShouldBeEmpty();
        (dto.Ocorrencias.Count, dto.Anexos.Count, dto.Pendencias.Count, dto.Ajustes.Count).ShouldBe((0, 0, 0, 0));
        dto.PaginasAnexas.ShouldHaveSingleItem().PaginaInicial.ShouldBe(302);
    }

    [FactSkipSemBanco]
    public async Task Json_segue_o_contrato_e_a_leitura_gera_log_de_acesso()
    {
        var b = await PrepararAsync("2098-03", 3);
        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        var json = await leitura.GetStringAsync(Url(b, b.Alfa));

        foreach (var trecho in new[]
                 {
                     "\"linha\":{", "\"cartao\":{\"layout\":\"Estendido\"", "\"rodape\":{\"diasTrabalhados\":21,\"saldoMes\":\"-03:15\"",
                     "\"dias\":[{\"data\":\"2098-03-03\"", "\"batidas\":[{\"hora\":\"07:58\",\"ajustada\":true}",
                     "\"tipoInterpretado\":\"AtestadoMedico\"", "\"cobertura\":{\"tipo\":\"Cob\"", "\"ocorrencias\":[",
                     "\"fracao\":1", "\"tratamento\":\"Cobertura\"", "\"anexoId\":null", $"\"paginaAnexaId\":\"{b.PaginaAlfa}\"",
                     "\"coberturasRecebidas\":[", "\"coberturasRealizadas\":[]",
                     "\"primeiraBatidaSubstituto\":\"08:05\"", "\"anexos\":[", "\"paginasAnexas\":[", "\"pendencias\":[", "\"ajustes\":[",
                     "\"campo\":\"faltaDias\"",
                 })
        {
            json.ShouldContain(trecho);
        }

        var registrado = await fixture.NoBancoAsync(db => db.LogsAcesso.AnyAsync(l =>
            l.Entidade == "Colaborador" && l.EntidadeId == b.Alfa.ToString() && l.Perfil == Perfil.Leitura && l.Em >= antes));
        registrado.ShouldBeTrue();
    }

    [FactSkipSemBanco]
    public async Task Sollo_so_ve_as_paginas_anexas_com_sollo_opera_envio_ligado()
    {
        var b = await PrepararAsync("2098-04", 4);
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");

        // Desligado (padrão, Fase 1): lista vazia, o resto vem.
        var desligado = (await sollo.GetFromJsonAsync<ColaboradorCompetenciaDto>(Url(b, b.Alfa), ApiFixture.Json))!;
        desligado.PaginasAnexas.ShouldBeEmpty();
        desligado.Ocorrencias.ShouldHaveSingleItem();

        await using (await fixture.LigarSolloOperaEnvioAsync())
        {
            var ligado = (await sollo.GetFromJsonAsync<ColaboradorCompetenciaDto>(Url(b, b.Alfa), ApiFixture.Json))!;
            ligado.PaginasAnexas.Count.ShouldBe(2);
        }
    }

    [FactSkipSemBanco]
    public async Task Cartao_sem_linha_na_planilha_abre_com_linha_null_e_rodape_ilegivel_vem_null()
    {
        var b = await PrepararAsync("2098-06", 6);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.GetAsync(Url(b, b.SoCartao));
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await resposta.Content.ReadAsStringAsync();
        json.ShouldContain("\"linha\":null");
        json.ShouldContain("\"rodape\":null");

        var dto = (await resposta.Content.ReadFromJsonAsync<ColaboradorCompetenciaDto>(ApiFixture.Json))!;
        dto.Linha.ShouldBeNull();
        var cartao = dto.Cartao.ShouldNotBeNull();
        (cartao.PaginaPdf, cartao.Rodape).ShouldBe((9, (RodapeCartaoDto?)null));
        dto.Ajustes.ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Sem_linha_e_sem_cartao_ou_inexistente_e_404()
    {
        var b = await PrepararAsync("2098-05", 5);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        (await fiscal.GetAsync(Url(b, b.SemLinha))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await fiscal.GetAsync(Url(b, Guid.NewGuid()))).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await fiscal.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}/colaboradores/{b.Alfa}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0, "00:00")]
    [InlineData(480, "08:00")]
    [InlineData(-195, "-03:15")]
    [InlineData(6005, "100:05")]
    public void Minutos_viram_horas_com_sinal(int? minutos, string? esperado)
    {
        ConsultasColaboradorCompetencia.Horas(minutos).ShouldBe(esperado);
    }

    // ---------- Apoio ----------

    /// <param name="SemLinha">Sem linha e sem cartão (404).</param>
    /// <param name="SoCartao">Cartão (pág. 9, rodapé ilegível) sem linha na planilha: o caso da R14.</param>
    private sealed record Base(Guid CompetenciaId, Guid Alfa, Guid Beta, Guid SemLinha, Guid SoCartao, Guid Pdf, Guid PaginaAlfa);

    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
        var ano = int.Parse(mes[..4]);
        var mesNumero = int.Parse(mes[5..]);
        DateOnly Dia(int d) => new(ano, mesNumero, d);

        return await fixture.NoBancoAsync(async db =>
        {
            var fiscalId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            var cargoId = (await db.Cargos.FirstAsync(c => c.ContratoId == contratoId)).Id;
            var agora = DateTimeOffset.UtcNow;

            var alfa = new Colaborador(contratoId, $"107.000.{n:000}-XX", $"ALFA FICTICIA {mes}", null);
            var beta = new Colaborador(contratoId, $"107.001.{n:000}-XX", $"BETA EXEMPLAR {mes}", null);
            var semLinha = new Colaborador(contratoId, $"107.002.{n:000}-XX", $"GAMA INVENTADA {mes}", null);
            var soCartao = new Colaborador(contratoId, $"107.003.{n:000}-XX", $"DELTA FICTICIA {mes}", null);
            db.Colaboradores.AddRange(alfa, beta, semLinha, soCartao);

            var pdf = NovoArquivo(competenciaId, contratoId, TipoArquivo.PontoPdf, "ponto.pdf", 'c', fiscalId, null);
            var outro = NovoArquivo(competenciaId, contratoId, TipoArquivo.Anexo, "outro-documento.pdf", 'd', fiscalId, alfa.Id);
            db.ArquivosImportados.AddRange(pdf, outro);

            var linhaAlfa = new LinhaMedicao
            {
                CompetenciaId = competenciaId, ColaboradorId = alfa.Id, CargoId = cargoId, LinhaPlanilha = 1,
                ValorPosto = 6000m, TotalPosto = 5800m, Glosa = 200m, DiasFaturados = 30m, FaltaDias = 1m,
            };
            db.LinhasMedicao.AddRange(linhaAlfa, new LinhaMedicao
            {
                CompetenciaId = competenciaId, ColaboradorId = beta.Id, CargoId = cargoId, LinhaPlanilha = 2,
                ValorPosto = 6000m, TotalPosto = 6000m, DiasFaturados = 30m, CoberturaDias = 1m,
            });

            var dia3 = new DiaPonto
            {
                Data = Dia(3), DiaSemana = "QUA", Posto = "POSTO FICTICIO", CargaMinutos = 480, TipoDia = TipoDiaPonto.Normal,
                Batidas =
                [
                    new BatidaPonto { Hora = new TimeOnly(7, 58), Ajustada = true }, new BatidaPonto { Hora = new TimeOnly(12, 0) },
                    new BatidaPonto { Hora = new TimeOnly(13, 0) }, new BatidaPonto { Hora = new TimeOnly(17, 2) },
                ],
            };
            var dia4 = new DiaPonto
            {
                Data = Dia(4), DiaSemana = "QUI", Posto = "POSTO FICTICIO", CargaMinutos = 480, SaldoNegativoMinutos = 480,
                ObservacaoBruta = "ATESTADO FICTICIO", TipoDia = TipoDiaPonto.Ocorrencia, TipoOcorrencia = TipoOcorrencia.AtestadoMedico,
                CoberturaTipo = TipoCoberturaPonto.Cob, CoberturaNomeLido = "BETA EXEMP", CoberturaColaboradorId = beta.Id,
            };
            db.CartoesPonto.Add(new CartaoPonto
            {
                CompetenciaId = competenciaId, ArquivoId = pdf.Id, ColaboradorId = alfa.Id, PaginaPdf = 7, Layout = LayoutCartao.Estendido,
                Lotacao = "LOTACAO FICTICIA", Jornada = "08:00 AS 17:00", Assinado = true,
                DiasTrabalhados = 21, SaldoMesMinutos = -195, Faltas = 1, FaltasInjustificadas = 1, Dias = [dia4, dia3],
            });
            db.CartoesPonto.Add(new CartaoPonto
            {
                CompetenciaId = competenciaId, ArquivoId = pdf.Id, ColaboradorId = soCartao.Id, PaginaPdf = 9,
                Layout = LayoutCartao.Simples, Assinado = true, DiasTrabalhados = 20, // saldo e faltas ilegíveis
            });

            var paginaAlfa = new PaginaAnexa(competenciaId, pdf.Id, 300, 300);
            paginaAlfa.Confirmar(alfa.Id, TipoAnexo.AtestadoMedico, fiscalId, agora);
            var paginaSugerida = new PaginaAnexa(competenciaId, pdf.Id, 301, 301);
            paginaSugerida.Sugerir(alfa.Id, OrigemSugestao.Cpf);
            var paginaBeta = new PaginaAnexa(competenciaId, pdf.Id, 302, 302);
            paginaBeta.Confirmar(beta.Id, TipoAnexo.AtestadoMedico, fiscalId, agora);
            db.PaginasAnexas.AddRange(paginaAlfa, paginaSugerida, paginaBeta);

            db.Ocorrencias.Add(new Ocorrencia
            {
                CompetenciaId = competenciaId, ColaboradorId = alfa.Id, DataInicio = Dia(4), DataFim = Dia(4),
                Tipo = TipoOcorrencia.AtestadoMedico, Tratamento = Tratamento.Cobertura, SubstitutoId = beta.Id,
                PaginaAnexaId = paginaAlfa.Id, Origem = OrigemOcorrencia.Ponto, ContaComoAusencia = true,
            });
            db.Coberturas.Add(new Cobertura
            {
                CompetenciaId = competenciaId, Data = Dia(4), TitularId = alfa.Id, SubstitutoId = beta.Id,
                SubstitutoNomeLido = "BETA EXEMP", Motivo = TipoOcorrencia.AtestadoMedico, Origem = OrigemOcorrencia.Ponto,
                Status = StatusConciliacaoCobertura.Conciliada, PrimeiraBatidaSubstituto = new TimeOnly(8, 5), Efetiva = true,
            });

            db.Pendencias.Add(new Pendencia
            {
                CompetenciaId = competenciaId, Regra = RegraId.R01, Severidade = Severidade.Pendencia, ColaboradorId = alfa.Id,
                Datas = [Dia(5)], Titulo = "Título fictício", Texto = "Texto fictício.", SecaoOficio = 3,
                PontosImr = 5, IndicadorImr = IndicadorImr.Cobertura, GlosaSugerida = 200m, CriadaEm = agora, AtualizadaEm = agora,
            });

            var ajuste = new AjusteManual
            {
                CompetenciaId = competenciaId, LinhaMedicaoId = linhaAlfa.Id, Campo = CampoAjustavel.FaltaDias, ValorCalculado = 1m,
                ValorAjustado = 0m, Justificativa = "Justificativa fictícia.", AutorId = fiscalId, Em = agora,
            };
            db.AjustesManuais.AddRange(ajuste, new AjusteManual
            {
                CompetenciaId = competenciaId, LinhaMedicaoId = linhaAlfa.Id, Campo = CampoAjustavel.VaDias, ValorCalculado = 2m,
                ValorAjustado = 3m, Justificativa = "Reversão fictícia.", AutorId = fiscalId, Em = agora, ReverteAjusteId = ajuste.Id,
            });

            await db.SaveChangesAsync();
            return new Base(competenciaId, alfa.Id, beta.Id, semLinha.Id, soCartao.Id, pdf.Id, paginaAlfa.Id);
        });
    }

    private static ArquivoImportado NovoArquivo(
        Guid competenciaId, Guid contratoId, TipoArquivo tipo, string nome, char hash, Guid enviadoPorId, Guid? colaboradorId) =>
        new()
        {
            CompetenciaId = competenciaId, Tipo = tipo, NomeOriginal = nome, CaminhoStorage = $"{contratoId}/{competenciaId}/{nome}",
            TamanhoBytes = 1, Sha256 = new string(hash, 64), EnviadoPorId = enviadoPorId, EnviadoEm = DateTimeOffset.UtcNow,
            ColaboradorId = colaboradorId,
        };
}
