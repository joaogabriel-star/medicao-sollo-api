using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Pendencias;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Etapa 3c, passo 5 (docs/02 seção 3.7, v0.8): <c>GET /ausencias</c> e <c>ColaboradorCompetenciaDto.ausencias</c> e
/// <c>.colaborador</c>. Dados fictícios gravados direto no banco: meses 2073-xx; CPFs de <see cref="CpfFicticio"/> a
/// partir de "730nn000x".
/// <para>Cenário (posto 6000; janeiro tem 31 dias, então o dia vale 193,55): Alfa falta no 04 (Glosa), é coberto e
/// conciliado no 05 (SemGlosa), tem cobertura só no ponto dele no 06 com R05 aberta (Pendente) e motivo não reconhecido
/// no 07 (Glosa). Beta tem um dia sem registro no 04 (Glosa). Gama só tem cartão (sem linha).</para>
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class AusenciasApiTests(ApiFixture fixture)
{
    private sealed record Base(Guid CompetenciaId, MesCompetencia Mes, Guid AlfaId, Guid BetaId, Guid GamaId, Guid CargoId, Guid R05Id, Guid PdfId)
    {
        public DateOnly Dia(int d) => new(Mes.Ano, Mes.Mes, d);
    }

    private static string Rota(Base b) => $"/api/v1/competencias/{b.CompetenciaId}/ausencias";

    [FactSkipSemBanco]
    public async Task Lista_com_resultado_explicacao_valor_ordem_e_auditoria()
    {
        var b = await PrepararAsync("2073-01", 1);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.GetAsync(Rota(b));
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var dias = (await resposta.Content.ReadFromJsonAsync<List<AusenciaDiaDto>>(ApiFixture.Json))!;

        // Pendente, depois Glosa, depois SemGlosa; dentro de cada grupo, data e nome.
        dias.Select(d => (d.Resultado, d.Data.Day, d.Titular.Id)).ToArray().ShouldBe(new[]
        {
            (ResultadoAusencia.Pendente, 6, b.AlfaId),
            (ResultadoAusencia.Glosa, 4, b.AlfaId),
            (ResultadoAusencia.Glosa, 4, b.BetaId),
            (ResultadoAusencia.Glosa, 7, b.AlfaId),
            (ResultadoAusencia.SemGlosa, 5, b.AlfaId),
        });

        var pendente = dias[0];
        pendente.Explicacao.ShouldBe("Cobertura registrada só no ponto do titular (R05): pendente. Se a empresa não comprovar, vira glosa.");
        pendente.ValorGlosa.ShouldBe(193.55m);
        pendente.PendenciaIds.ToArray().ShouldBe(new[] { b.R05Id });
        var cobertura = pendente.Cobertura.ShouldNotBeNull();
        (cobertura.Status, cobertura.EmDobro, cobertura.RequisitoOk).ShouldBe((StatusConciliacaoCobertura.SoTitular, false, null));
        cobertura.Substituto.ShouldBe(new SubstitutoCoberturaDto(null, "NOME LIDO FICTICIO"));
        cobertura.Cartao.ShouldBeNull(); // quem cobriu não foi identificado
        pendente.Titular.Cargo!.Id.ShouldBe(b.CargoId);

        dias[1].Motivo.ShouldBe("FaltaInjustificada");
        dias[2].Motivo.ShouldBe("SemRegistro");
        dias[3].Motivo.ShouldBe("NaoReconhecido");
        dias[3].Explicacao.ShouldContain("não reconhecido");
        dias.Where(d => d.Resultado == ResultadoAusencia.Glosa).ShouldAllBe(d => d.ValorGlosa == 193.55m && d.Fracao == 1m);

        var conciliada = dias[4];
        conciliada.ValorGlosa.ShouldBeNull();
        conciliada.Explicacao.ShouldBe("Coberto, confirmado no ponto de quem cobriu: sem glosa.");
        conciliada.Cobertura!.RequisitoOk.ShouldBe(true); // efetiva e sem R07
        conciliada.Cobertura.Substituto.Id.ShouldBe(b.GamaId);
        conciliada.Cobertura.Cartao.ShouldBe(new CartaoPaginaDto(b.PdfId, 12)); // 3c-B: o cartão de quem cobriu que tem o dia
        dias.ShouldAllBe(d => d.Documento == SituacaoDocumento.NaoExige && d.ExigeCobertura);
        dias.ShouldAllBe(d => !d.Explicacao.Contains("FICTICI"));

        var leituras = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .CountAsync(l => l.EntidadeId == b.CompetenciaId.ToString() && l.Entidade == "Colaborador" && l.Acao.Contains("ausencias")));
        leituras.ShouldBe(1);
    }

    [FactSkipSemBanco]
    public async Task Filtros_por_resultado_nome_cargo_e_data()
    {
        var b = await PrepararAsync("2073-02", 2);
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        async Task<List<AusenciaDiaDto>> Listar(string consulta) =>
            (await leitura.GetFromJsonAsync<List<AusenciaDiaDto>>(Rota(b) + consulta, ApiFixture.Json))!;

        (await Listar("?resultado=Glosa")).Count.ShouldBe(3);
        (await Listar("?resultado=SemGlosa")).ShouldHaveSingleItem().Data.ShouldBe(b.Dia(5));
        (await Listar("?q=beta")).ShouldHaveSingleItem().Titular.Id.ShouldBe(b.BetaId);
        (await Listar($"?data={b.Dia(4):yyyy-MM-dd}")).Count.ShouldBe(2);
        (await Listar($"?cargoId={b.CargoId}")).Count.ShouldBe(5);
        (await Listar($"?cargoId={Guid.NewGuid()}")).ShouldBeEmpty();
        (await leitura.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}/ausencias")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [FactSkipSemBanco]
    public async Task Resolver_a_pendencia_de_cobertura_muda_o_dia_na_leitura()
    {
        var b = await PrepararAsync("2073-03", 3);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // Uma R05 também no dia conciliado (ex.: quem cobriu sem marcação): vira Pendente; resolvida, volta a SemGlosa.
        var r05 = await fixture.NoBancoAsync(async db =>
        {
            var p = NovaPendencia(b.CompetenciaId, b.AlfaId, RegraId.R05, b.Dia(5));
            db.Pendencias.Add(p);
            await db.SaveChangesAsync();
            return p.Id;
        });
        (await fiscal.GetFromJsonAsync<List<AusenciaDiaDto>>(Rota(b) + $"?data={b.Dia(5):yyyy-MM-dd}", ApiFixture.Json))!
            .Single().Resultado.ShouldBe(ResultadoAusencia.Pendente);

        await fixture.NoBancoAsync(db => db.Pendencias.Where(p => p.Id == r05)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.Status, StatusPendencia.Sanada)));
        (await fiscal.GetFromJsonAsync<List<AusenciaDiaDto>>(Rota(b) + $"?data={b.Dia(5):yyyy-MM-dd}", ApiFixture.Json))!
            .Single().Resultado.ShouldBe(ResultadoAusencia.SemGlosa);
    }

    [FactSkipSemBanco]
    public async Task Visao_do_colaborador_traz_colaborador_e_ausencias_inclusive_sem_linha()
    {
        var b = await PrepararAsync("2073-04", 4);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var alfa = (await fiscal.GetFromJsonAsync<ColaboradorCompetenciaDto>(
            $"/api/v1/competencias/{b.CompetenciaId}/colaboradores/{b.AlfaId}", ApiFixture.Json))!;
        alfa.Colaborador.Id.ShouldBe(b.AlfaId);
        alfa.Colaborador.Nome.ShouldBe("ALFA FICTICIA 2073-04");
        alfa.Colaborador.CpfMascarado.ShouldEndWith("XX");
        alfa.Colaborador.Cargo!.Id.ShouldBe(b.CargoId);
        alfa.Ausencias.Select(a => a.Data.Day).ToArray().ShouldBe(new[] { 6, 4, 7, 5 }); // mesma ordem da lista

        // Gama: só cartão (R14), sem linha e sem cargo no cadastro.
        var gama = (await fiscal.GetFromJsonAsync<ColaboradorCompetenciaDto>(
            $"/api/v1/competencias/{b.CompetenciaId}/colaboradores/{b.GamaId}", ApiFixture.Json))!;
        gama.Linha.ShouldBeNull();
        gama.Colaborador.Id.ShouldBe(b.GamaId);
        gama.Colaborador.Cargo.ShouldBeNull();
        gama.Ausencias.ShouldBeEmpty();
    }

    // ---------- Apoio ----------

    private static Pendencia NovaPendencia(Guid competenciaId, Guid colaboradorId, RegraId regra, DateOnly data) => new()
    {
        CompetenciaId = competenciaId, ColaboradorId = colaboradorId, Regra = regra, Severidade = Severidade.Pendencia,
        Datas = [data], Titulo = "Título fictício", Texto = "Texto fictício.", SecaoOficio = 2,
        CriadaEm = DateTimeOffset.UtcNow, AtualizadaEm = DateTimeOffset.UtcNow,
    };

    private async Task<Base> PrepararAsync(string mesTexto, int n)
    {
        var mes = MesCompetencia.Parse(mesTexto);
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = mesTexto });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
        DateOnly Dia(int d) => new(mes.Ano, mes.Mes, d);

        return await fixture.NoBancoAsync(async db =>
        {
            var cargoId = (await db.Cargos.OrderBy(c => c.Nome).FirstAsync(c => c.ContratoId == contratoId)).Id;
            var alfa = new Colaborador(contratoId, CpfFicticio.Gerar($"730{n:00}0001"), $"ALFA FICTICIA {mesTexto}", null);
            var beta = new Colaborador(contratoId, CpfFicticio.Gerar($"730{n:00}0002"), $"BETA FICTICIA {mesTexto}", null);
            var gama = new Colaborador(contratoId, CpfFicticio.Gerar($"730{n:00}0003"), $"GAMA FICTICIA {mesTexto}", null);
            db.Colaboradores.AddRange(alfa, beta, gama);

            foreach (var (c, linha) in new[] { (alfa, 1), (beta, 2) })
            {
                db.LinhasMedicao.Add(new LinhaMedicao
                {
                    CompetenciaId = competenciaId, ColaboradorId = c.Id, CargoId = cargoId, LinhaPlanilha = linha,
                    ValorPosto = 6000m, TotalPosto = 5000m, Glosa = 1000m, DiasFaturados = 31m,
                });
            }

            var pdf = new ArquivoImportado
            {
                CompetenciaId = competenciaId, Tipo = TipoArquivo.PontoPdf, NomeOriginal = "ficticio.pdf",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio.pdf", TamanhoBytes = 1, Sha256 = $"73{n:00}".PadRight(64, 'f'),
                EnviadoPorId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id, EnviadoEm = DateTimeOffset.UtcNow,
            };
            db.ArquivosImportados.Add(pdf);
            // Gama tem dois cartões: o da página 9 não traz o dia 5; o da 12 traz (é o que a cobertura aponta).
            db.CartoesPonto.AddRange(
                new CartaoPonto
                {
                    CompetenciaId = competenciaId, ArquivoId = pdf.Id, ColaboradorId = gama.Id, PaginaPdf = 9, Layout = LayoutCartao.Estendido,
                    Dias = [new DiaPonto { Data = Dia(1), DiaSemana = "QUI", TipoDia = TipoDiaPonto.Normal }],
                },
                new CartaoPonto
                {
                    CompetenciaId = competenciaId, ArquivoId = pdf.Id, ColaboradorId = gama.Id, PaginaPdf = 12, Layout = LayoutCartao.Estendido,
                    Dias = [new DiaPonto { Data = Dia(5), DiaSemana = "SEG", TipoDia = TipoDiaPonto.Normal }],
                });

            var conciliada = new Cobertura
            {
                CompetenciaId = competenciaId, Data = Dia(5), TitularId = alfa.Id, SubstitutoId = gama.Id, SubstitutoNomeLido = "GAMA",
                Status = StatusConciliacaoCobertura.Conciliada, Efetiva = true, SubstitutoComBatida = true, Origem = OrigemOcorrencia.Ponto,
            };
            var soTitular = new Cobertura
            {
                CompetenciaId = competenciaId, Data = Dia(6), TitularId = alfa.Id, SubstitutoNomeLido = "NOME LIDO FICTICIO",
                Status = StatusConciliacaoCobertura.SoTitular, Efetiva = true, Origem = OrigemOcorrencia.Ponto,
            };
            db.Coberturas.AddRange(conciliada, soTitular);
            var r05 = NovaPendencia(competenciaId, alfa.Id, RegraId.R05, Dia(6));
            db.Pendencias.Add(r05);

            AusenciaDia Ausencia(Colaborador c, int dia, OrigemAusenciaDia origem, TipoOcorrencia? motivo, Tratamento tratamento, Cobertura? cobertura = null) => new()
            {
                CompetenciaId = competenciaId, ColaboradorId = c.Id, Data = Dia(dia), Origem = origem, Motivo = motivo,
                Tratamento = tratamento, CoberturaId = cobertura?.Id,
            };
            db.AusenciasDia.AddRange(
                Ausencia(alfa, 4, OrigemAusenciaDia.Ocorrencia, TipoOcorrencia.FaltaInjustificada, Tratamento.SemCobertura),
                Ausencia(alfa, 5, OrigemAusenciaDia.Ocorrencia, TipoOcorrencia.FaltaInjustificada, Tratamento.Cobertura, conciliada),
                Ausencia(alfa, 6, OrigemAusenciaDia.Ocorrencia, TipoOcorrencia.FaltaInjustificada, Tratamento.Cobertura, soTitular),
                Ausencia(alfa, 7, OrigemAusenciaDia.NaoReconhecido, null, Tratamento.SemCobertura),
                Ausencia(beta, 4, OrigemAusenciaDia.SemRegistro, null, Tratamento.SemCobertura));

            await db.SaveChangesAsync();
            return new Base(competenciaId, mes, alfa.Id, beta.Id, gama.Id, cargoId, r05.Id, pdf.Id);
        });
    }
}
