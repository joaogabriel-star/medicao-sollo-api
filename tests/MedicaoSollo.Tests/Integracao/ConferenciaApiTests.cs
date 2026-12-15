using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/04 4-E (M3-b): <c>GET /conferencia</c>, <c>/conferencia/resumo</c>, <c>PUT /conferencia/decisao</c> e a
/// confirmação e devolução do registro de ausência. Meses 2079-03 (fluxo) e 2079-11 (mês cheio, tempo); CPFs
/// <c>CpfFicticio.Gerar("821nn000k")</c>. Só dados fictícios.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ConferenciaApiTests(ApiFixture fixture, ITestOutputHelper saida)
{
    private const string RotaImportar = "/api/v1/ponto/importar";
    private const string RotaRegistros = "/api/v1/registros-ausencia";
    private const string RotaConferencia = "/api/v1/conferencia";
    private const string RotaDecisao = "/api/v1/conferencia/decisao";

    private static MultipartFormDataContent FormPonto(byte[] xlsx, string mes)
    {
        var arquivo = new ByteArrayContent(xlsx);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { arquivo, "arquivo", "ponto.xlsx" }, { new StringContent(mes), "mes" } };
    }

    /// <summary>multipart do registro de ausência (sem arquivos).</summary>
    private static MultipartFormDataContent FormRegistro(
        Guid colaboradorId, string data, string tipo, string fracao = "1", bool houve = false, string? substitutoNome = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(colaboradorId.ToString()), "colaboradorId" },
            { new StringContent(data), "dataInicio" },
            { new StringContent(data), "dataFim" },
            { new StringContent(fracao), "fracao" },
            { new StringContent(tipo), "tipoDocumento" },
            { new StringContent(houve ? "true" : "false"), "houveCobertura" },
        };
        if (substitutoNome is not null)
        {
            form.Add(new StringContent(substitutoNome), "substitutoNome");
        }

        return form;
    }

    private static async Task<Guid> ColaboradorAsync(HttpClient preposta, string nome, int n, int k, string matricula)
    {
        var cargos = (await preposta.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        var resposta = await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome, cpf = CpfFicticio.Gerar($"821{n:00}000{k}"), matricula, cargoId = cargos[0].Id, admissao = "2078-01-03",
        });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<ColaboradorAtivoDto>(ApiFixture.Json))!.Id;
    }

    private static async Task<RegistroAusenciaDto> RegistrarAsync(HttpClient preposta, MultipartFormDataContent form)
    {
        var resposta = await preposta.PostAsync(RotaRegistros, form);
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!;
    }

    private static async Task<List<DiaConferenciaDto>> ConferenciaAsync(HttpClient cliente, string consulta)
    {
        var resposta = await cliente.GetAsync($"{RotaConferencia}?{consulta}");
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<List<DiaConferenciaDto>>(ApiFixture.Json))!;
    }

    private static async Task<ResumoConferenciaDto> ResumoAsync(HttpClient cliente, string mes)
    {
        var resposta = await cliente.GetAsync($"{RotaConferencia}/resumo?mes={mes}");
        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await resposta.Content.ReadFromJsonAsync<ResumoConferenciaDto>(ApiFixture.Json))!;
    }

    private static async Task<RegistroAusenciaDto> RegistroAsync(HttpClient cliente, Guid colaboradorId, Guid registroId) =>
        (await cliente.GetFromJsonAsync<List<RegistroAusenciaDto>>($"{RotaRegistros}?colaboradorId={colaboradorId}", ApiFixture.Json))!
        .Single(r => r.Id == registroId);

    [FactSkipSemBanco]
    public async Task Conferencia_decisao_reimportacao_e_confirmacao_do_registro()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        const string ana = "Ana M3B Conferencia Teste";
        const string bia = "Bia M3B Conferencia Teste";
        var anaId = await ColaboradorAsync(preposta, ana, 1, 1, "M3B-0101");
        var biaId = await ColaboradorAsync(preposta, bia, 1, 2, "M3B-0102");
        static string Data(int dia) => $"{dia:00}/03/2079";
        static string Iso(int dia) => $"2079-03-{dia:00}";

        // Sem ponto importado: não há conferência.
        (await ResumoAsync(fiscal, "2079-03")).SemPonto.ShouldBeTrue();
        (await ConferenciaAsync(fiscal, "mes=2079-03")).ShouldBeEmpty();

        // Erros de mês; Leitura fora.
        (await fiscal.GetAsync($"{RotaConferencia}?mes=2079-3")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.GetAsync($"{RotaConferencia}/resumo")).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await leitura.GetAsync($"{RotaConferencia}?mes=2079-03")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var importacao = await preposta.PostAsync(RotaImportar, FormPonto(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado(ana, "M3B-0101", new DateOnly(2079, 3, 1)),
            PlanilhaPonto.Dia(ana, "M3B-0101", Data(2)),                                                        // falta pura
            PlanilhaPonto.Dia(ana, "M3B-0101", Data(5), obs: "Lanç. Operacional - MCID - ATESTADO COMPARECIMENTO"),
            PlanilhaPonto.Dia(ana, "M3B-0101", Data(6), obs: "FERIADO - FINADOS"),
            PlanilhaPonto.Dia(ana, "M3B-0101", Data(7), e1: "08:00", s1: "10:00", e2: "11:00", s2: "17:00",
                obs: "Lanç. Operacional - MCID - DECLARAÇÃO COMP."),
            PlanilhaPonto.Trabalhado(ana, "M3B-0101", new DateOnly(2079, 3, 8)),                               // corte
            PlanilhaPonto.Trabalhado(bia, "M3B-0102", new DateOnly(2079, 3, 1)),
        ]), "2079-03"));
        importacao.StatusCode.ShouldBe(HttpStatusCode.OK);

        var r1 = await RegistrarAsync(preposta, FormRegistro(anaId, Iso(1), "Comparecimento", fracao: "0.5"));
        var r5 = await RegistrarAsync(preposta, FormRegistro(anaId, Iso(5), "AtestadoMedico"));
        var rb = await RegistrarAsync(preposta, FormRegistro(biaId, Iso(3), "AtestadoMedico", houve: true, substitutoNome: "Pessoa Externa Ficticia M3B"));

        // ---- Leitura (a preposta vê) ----
        var dias = await ConferenciaAsync(preposta, "mes=2079-03");
        dias.Select(d => (d.Colaborador.Nome, d.Data.Day, d.Resultado, d.Glosa.Gera, d.Glosa.Motivo)).ShouldBe(
        [
            (ana, 1, ResultadoConferencia.RegistroSemOcorrenciaNoPonto, false, null),
            (ana, 2, ResultadoConferencia.FaltaSemRegistro, true, ConferenciaDiaPonto.MotivoFaltaSemJustificativa),
            (ana, 5, ResultadoConferencia.Justificada, true, ConferenciaDiaPonto.MotivoAtestadoMedico),
            (ana, 7, ResultadoConferencia.OcorrenciaSemRegistro, false, null),
            (bia, 3, ResultadoConferencia.RegistroSemOcorrenciaNoPonto, false, null),
        ]);
        dias[0].Colaborador.Matricula.ShouldBe("M3B-0101");
        dias[0].Colaborador.Cargo.ShouldNotBeNullOrWhiteSpace();
        dias[0].Registros.ShouldBe([new RegistroConferenciaDto(r1.Id, TipoDocumentoAusencia.Comparecimento, 0.5m,
            StatusRegistroAusencia.Registrado, false, false, false)]);
        dias[2].Ponto.ShouldBe(new PontoConferenciaDto(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Atestado,
            "Lanç. Operacional - MCID - ATESTADO COMPARECIMENTO"));
        dias[4].Ponto.ShouldBeNull(); // Bia não tem o dia 3 no ponto
        dias[4].Registros.Single().ShouldBe(new RegistroConferenciaDto(rb.Id, TipoDocumentoAusencia.AtestadoMedico, 1m,
            StatusRegistroAusencia.Registrado, true, false, true));
        dias.ShouldAllBe(d => d.Decisao == null);

        var json = await (await preposta.GetAsync($"{RotaConferencia}?mes=2079-03&colaboradorId={anaId}&resultado=RegistroSemOcorrenciaNoPonto")).Content.ReadAsStringAsync();
        json.ShouldContain("\"fracao\":0.5");
        json.ShouldContain("\"decisao\":null");

        // Filtros.
        (await ConferenciaAsync(fiscal, $"mes=2079-03&colaboradorId={biaId}")).Single().Data.Day.ShouldBe(3);
        (await ConferenciaAsync(fiscal, "mes=2079-03&resultado=FaltaSemRegistro")).Where(d => d.Colaborador.Id == anaId)
            .Single().Data.Day.ShouldBe(2);

        var resumo = await ResumoAsync(preposta, "2079-03");
        resumo.ShouldBe(new ResumoConferenciaDto(5, new PorResultadoConferenciaDto(1, 1, 2, 1), 5, 0, 0, 2, false));

        // ---- Decisão ----
        (await preposta.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(2), status = "Confirmado" }))
            .StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(2), status = "Devolvido" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // Devolvido exige anotação
        (await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(2), status = "Pendente" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = "02/03/2079", status = "Confirmado" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(6), status = "Confirmado" }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound); // feriado: SemOcorrencia, fora da conferência

        const string anotacaoFicticia = "Anotacao ficticia M3B da fiscalizacao";
        // 204 (4-E, decisão (h)); o dia decidido se lê na lista.
        var confirmado = await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(2), status = "Confirmado", paraOficio = true });
        confirmado.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await confirmado.Content.ReadAsStringAsync()).ShouldBeEmpty();
        var dia2 = (await ConferenciaAsync(fiscal, $"mes=2079-03&colaboradorId={anaId}")).Single(d => d.Data.Day == 2);
        dia2.Decisao.ShouldNotBeNull();
        (dia2.Decisao.Status, dia2.Decisao.ParaOficio, dia2.Decisao.Anotacao).ShouldBe((StatusConferencia.Confirmado, true, (string?)null));
        dia2.Decisao.DecididoPor.ShouldNotBeNullOrWhiteSpace();
        dia2.Decisao.DecididoEm.ShouldNotBeNull();

        var devolvido = await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(5), status = "Devolvido", anotacao = anotacaoFicticia });
        devolvido.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Decidir de novo substitui (uma decisão por dia).
        (await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(7), status = "Devolvido", anotacao = anotacaoFicticia }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await fiscal.PutAsJsonAsync(RotaDecisao, new { colaboradorId = anaId, data = Iso(7), status = "Confirmado" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await fixture.NoBancoAsync(db => db.DecisoesConferencia.CountAsync(d => d.ColaboradorId == anaId && d.Data == new DateOnly(2079, 3, 7))))
            .ShouldBe(1);

        (await ResumoAsync(fiscal, "2079-03")).ShouldBe(new ResumoConferenciaDto(5, new PorResultadoConferenciaDto(1, 1, 2, 1), 2, 2, 1, 2, false));
        (await ConferenciaAsync(fiscal, $"mes=2079-03&colaboradorId={anaId}&pendentes=true")).Select(d => d.Data.Day).ShouldBe([1]);
        (await ConferenciaAsync(fiscal, $"mes=2079-03&colaboradorId={anaId}&pendentes=false")).Select(d => d.Data.Day).ShouldBe([2, 5, 7]);

        // ---- Reimportar mantém as decisões; a do dia 5 volta a Pendente porque o resultado mudou ----
        var reimportacao = await preposta.PostAsync(RotaImportar, FormPonto(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado(ana, "M3B-0101", new DateOnly(2079, 3, 1)),
            PlanilhaPonto.Dia(ana, "M3B-0101", Data(2), obs: "FALTA"),                     // ainda falta sem registro
            PlanilhaPonto.Trabalhado(ana, "M3B-0101", new DateOnly(2079, 3, 5)),           // agora trabalhado
            PlanilhaPonto.Dia(ana, "M3B-0101", Data(6), obs: "FERIADO - FINADOS"),
            PlanilhaPonto.Dia(ana, "M3B-0101", Data(7), e1: "08:00", s1: "10:00", e2: "11:00", s2: "17:00",
                obs: "Lanç. Operacional - MCID - DECLARAÇÃO COMP."),
            PlanilhaPonto.Trabalhado(ana, "M3B-0101", new DateOnly(2079, 3, 8)),
        ]), "2079-03"));
        reimportacao.StatusCode.ShouldBe(HttpStatusCode.OK);

        var depois = await ConferenciaAsync(fiscal, $"mes=2079-03&colaboradorId={anaId}");
        depois.Select(d => (d.Data.Day, d.Resultado, d.Decisao?.Status)).ShouldBe(
        [
            (1, ResultadoConferencia.RegistroSemOcorrenciaNoPonto, (StatusConferencia?)null),
            (2, ResultadoConferencia.FaltaSemRegistro, StatusConferencia.Confirmado),
            (5, ResultadoConferencia.RegistroSemOcorrenciaNoPonto, StatusConferencia.Pendente),
            (7, ResultadoConferencia.OcorrenciaSemRegistro, StatusConferencia.Confirmado),
        ]);
        depois[1].Ponto!.OcorrenciaTipo.ShouldBe(TipoTraducaoPonto.Falta);
        depois[2].Decisao!.Anotacao.ShouldBe(anotacaoFicticia); // a decisão fica guardada

        // ---- Editar o registro apaga as decisões dos dias dele e o volta a Registrado ----
        var edicao = await preposta.PutAsync($"{RotaRegistros}/{r5.Id}", FormRegistro(anaId, Iso(5), "Declaracao"));
        edicao.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ConferenciaAsync(fiscal, $"mes=2079-03&colaboradorId={anaId}")).Select(d => (d.Data.Day, d.Decisao?.Status)).ShouldBe(
            [(1, (StatusConferencia?)null), (2, StatusConferencia.Confirmado), (5, null), (7, StatusConferencia.Confirmado)]);

        // ---- Confirmar o registro ----
        (await preposta.PostAsync($"{RotaRegistros}/{r5.Id}/confirmar", null)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PostAsync($"{RotaRegistros}/{Guid.NewGuid()}/confirmar", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        // Antes: a fiscalização vê Confirmar e Devolver; a preposta, Editar e Excluir; o gestor, tudo (4-E, decisão (g)).
        (await RegistroAsync(fiscal, anaId, r5.Id)).AcoesPermitidas.ShouldBe([AcaoRegistroAusencia.Confirmar, AcaoRegistroAusencia.Devolver]);
        (await RegistroAsync(preposta, anaId, r5.Id)).AcoesPermitidas.ShouldBe([AcaoRegistroAusencia.Editar, AcaoRegistroAusencia.Excluir]);
        using (var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local"))
        {
            (await RegistroAsync(gestor, anaId, r5.Id)).AcoesPermitidas.ShouldBe(
                [AcaoRegistroAusencia.Editar, AcaoRegistroAusencia.Excluir, AcaoRegistroAusencia.Confirmar, AcaoRegistroAusencia.Devolver]);
        }

        var confirmacao = await fiscal.PostAsync($"{RotaRegistros}/{r5.Id}/confirmar", null);
        confirmacao.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var r5Preposta = await RegistroAsync(preposta, anaId, r5.Id);
        (r5Preposta.Status, r5Preposta.AcoesPermitidas.Count).ShouldBe((StatusRegistroAusencia.Confirmado, 0)); // sem Editar nem Excluir
        (await RegistroAsync(fiscal, anaId, r5.Id)).AcoesPermitidas.ShouldBeEmpty(); // nem Confirmar nem Devolver
        (await preposta.PutAsync($"{RotaRegistros}/{r5.Id}", FormRegistro(anaId, Iso(5), "Declaracao"))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await preposta.DeleteAsync($"{RotaRegistros}/{r5.Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await fiscal.PostAsync($"{RotaRegistros}/{r5.Id}/confirmar", null)).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await fiscal.PostAsJsonAsync($"{RotaRegistros}/{r5.Id}/devolver", new { motivo = "x" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // ---- Devolver o registro: a correção o volta a Registrado ----
        const string motivoFicticio = "Motivo ficticio M3B da devolucao";
        (await preposta.PostAsJsonAsync($"{RotaRegistros}/{r1.Id}/devolver", new { motivo = motivoFicticio })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await fiscal.PostAsJsonAsync($"{RotaRegistros}/{r1.Id}/devolver", new { motivo = "  " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await fiscal.PostAsJsonAsync($"{RotaRegistros}/{r1.Id}/devolver", new { motivo = new string('m', 1001) })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var devolucao = await fiscal.PostAsJsonAsync($"{RotaRegistros}/{r1.Id}/devolver", new { motivo = motivoFicticio });
        devolucao.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await fiscal.PostAsJsonAsync($"{RotaRegistros}/{r1.Id}/devolver", new { motivo = motivoFicticio })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // A preposta vê o motivo (4-E, decisão (f)) e pode corrigir; a fiscalização ainda pode confirmar.
        var r1Devolvido = await RegistroAsync(preposta, anaId, r1.Id);
        r1Devolvido.Status.ShouldBe(StatusRegistroAusencia.Devolvido);
        r1Devolvido.MotivoDevolucao.ShouldBe(motivoFicticio);
        r1Devolvido.AcoesPermitidas.ShouldBe([AcaoRegistroAusencia.Editar]);
        (await RegistroAsync(fiscal, anaId, r1.Id)).AcoesPermitidas.ShouldBe([AcaoRegistroAusencia.Confirmar]);
        (await ConferenciaAsync(fiscal, $"mes=2079-03&colaboradorId={anaId}")).First().Registros.Single().Status.ShouldBe(StatusRegistroAusencia.Devolvido);
        (await fixture.NoBancoAsync(db => db.RegistrosAusencia.AsNoTracking().Where(r => r.Id == r1.Id).Select(r => r.MotivoDevolucao).SingleAsync()))
            .ShouldBe(motivoFicticio);

        var correcao = await preposta.PutAsync($"{RotaRegistros}/{r1.Id}", FormRegistro(anaId, Iso(1), "Comparecimento", fracao: "0.5"));
        correcao.StatusCode.ShouldBe(HttpStatusCode.OK);
        var corrigido = (await correcao.Content.ReadFromJsonAsync<RegistroAusenciaDto>(ApiFixture.Json))!;
        corrigido.Status.ShouldBe(StatusRegistroAusencia.Registrado);
        corrigido.MotivoDevolucao.ShouldBeNull(); // só sai enquanto Devolvido

        // Devolvido também pode ser confirmado direto.
        (await fiscal.PostAsJsonAsync($"{RotaRegistros}/{rb.Id}/devolver", new { motivo = motivoFicticio })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await fiscal.PostAsync($"{RotaRegistros}/{rb.Id}/confirmar", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await RegistroAsync(fiscal, biaId, rb.Id)).Status.ShouldBe(StatusRegistroAusencia.Confirmado);

        // ---- Auditoria: nunca a anotação, o motivo ou a observação do ponto ----
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "DecisaoConferencia" || l.Entidade == "RegistroAusencia" || l.Entidade == "Colaborador")
            .Select(l => l.Detalhes)
            .ToListAsync());
        logs.ShouldNotBeEmpty();
        foreach (var log in logs.OfType<string>())
        {
            log.ShouldNotContain("ficticia M3B");
            log.ShouldNotContain("ficticio M3B");
            log.ShouldNotContain("ATESTADO COMPARECIMENTO");
            log.ShouldNotContain(ana);
        }

        var decisoes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Entidade == "DecisaoConferencia" && l.StatusHttp == 204)
            .Select(l => l.Detalhes)
            .ToListAsync());
        decisoes.ShouldContain(d => d!.Replace(" ", string.Empty).Contains("\"tamanhoAnotacao\":" + anotacaoFicticia.Length));
    }

    /// <summary>
    /// Um mês cheio (267 colaboradores × 30 dias, como novembro), gravado direto no banco (colaboradores fictícios já
    /// desligados, para não aparecerem nas listas de ativos dos outros testes). O banco de testes é remoto: o tempo de
    /// parede depende da rede até ele (em 15/12 variou de 0,8 s a 19 s com o mesmo código). Por isso o limite é 2 s mais
    /// <see cref="IdasEVoltasPermitidas"/> vezes a latência medida na hora: a rede lenta não reprova, mas uma consulta por
    /// colaborador (centenas de idas e voltas) reprova. A regra pura tem o limite fixo de 2 s
    /// (<c>ConferenciaDiaPontoTests.Montar_um_mes_cheio_e_rapido</c>).
    /// </summary>
    [FactSkipSemBanco]
    public async Task Mes_cheio_responde_em_menos_de_2_segundos()
    {
        const int pessoas = 267;
        var mes = MesCompetencia.De(2079, 11);
        await fixture.NoBancoAsync(async db =>
        {
            var gestor = await db.Usuarios.AsNoTracking().SingleAsync(u => u.Email == "gestor@teste.local");
            var contratoId = await db.UsuariosContratos.AsNoTracking().Where(u => u.UsuarioId == gestor.Id).Select(u => u.ContratoId).FirstAsync();
            var colaboradores = Enumerable.Range(1, pessoas).Select(i =>
            {
                var c = new Colaborador(contratoId, CpfFicticio.Gerar($"8219{i:00000}"), $"Pessoa Mes Cheio M3B {i:000}", new DateOnly(2019, 1, 2));
                c.DefinirAdmissaoEDemissao(new DateOnly(2019, 1, 2), new DateOnly(2019, 12, 31));
                return c;
            }).ToList();
            db.Colaboradores.AddRange(colaboradores);
            var importacao = new ImportacaoPonto(contratoId, mes, mes.UltimoDia, new string('0', 64),
                new ContagensImportacaoPonto(pessoas, pessoas * 30, 0, 0, 0), gestor.Id, DateTimeOffset.UtcNow);
            db.ImportacoesPonto.Add(importacao);
            db.DiasPontoExcel.AddRange(colaboradores.SelectMany((c, i) => Enumerable.Range(1, 30).Select(d =>
            {
                var falta = (i + d) % 9 == 0;
                var dados = new DadosDiaPontoExcel(new DateOnly(2079, 11, d), null, null,
                    falta ? null : 480, falta ? null : 720, falta ? null : 780, falta ? null : 1020,
                    480, null, null, null, null, null);
                return new DiaPontoExcel(contratoId, importacao.Id, c.Id, dados, falta ? SituacaoDiaPonto.SemBatida : SituacaoDiaPonto.Trabalhado);
            })));
            db.RegistrosAusencia.AddRange(colaboradores.Where((_, i) => i % 3 == 0).Select((c, i) => new RegistroAusencia(contratoId, c.Id,
                new DadosRegistroAusencia(new DateOnly(2079, 11, 1 + i % 25), new DateOnly(2079, 11, 3 + i % 25), 1m,
                    TipoDocumentoAusencia.AtestadoMedico, false, null, null), gestor.Id, DateTimeOffset.UtcNow)));
            await db.SaveChangesAsync();
            return 0;
        });

        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        await ResumoAsync(fiscal, "2079-10"); // aquece (JIT, conexões)
        var latencia = await LatenciaDoBancoAsync();

        var cronometro = Stopwatch.StartNew();
        var dias = await ConferenciaAsync(fiscal, "mes=2079-11");
        var tempoLista = cronometro.Elapsed;
        cronometro.Restart();
        var resumo = await ResumoAsync(fiscal, "2079-11");
        var tempoResumo = cronometro.Elapsed;

        var limite = TimeSpan.FromSeconds(2) + latencia * IdasEVoltasPermitidas;
        saida.WriteLine($"Latência do banco de testes (média de 10 SELECT 1): {latencia.TotalMilliseconds:0} ms; limite: {limite.TotalMilliseconds:0} ms");
        saida.WriteLine($"GET /conferencia ({pessoas * 30} dias do ponto, {dias.Count} na conferência): {tempoLista.TotalMilliseconds:0} ms");
        saida.WriteLine($"GET /conferencia/resumo: {tempoResumo.TotalMilliseconds:0} ms");
        resumo.TotalDias.ShouldBe(dias.Count);
        dias.Count.ShouldBeGreaterThan(500);
        tempoLista.ShouldBeLessThan(limite);
        tempoResumo.ShouldBeLessThan(limite);
    }

    /// <summary>
    /// Folga de idas e voltas ao banco por requisição: as 4 consultas da conferência, as 3 da montagem do DTO, a trava
    /// de troca de senha, a gravação da auditoria e margem.
    /// </summary>
    private const int IdasEVoltasPermitidas = 15;

    /// <summary>Média de 10 <c>SELECT 1</c> numa conexão já aberta (a ida e volta da máquina até o banco de testes).</summary>
    private async Task<TimeSpan> LatenciaDoBancoAsync() => await fixture.NoBancoAsync(async db =>
    {
        await db.Database.OpenConnectionAsync();
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT 1");
            var cronometro = Stopwatch.StartNew();
            for (var i = 0; i < 10; i++)
            {
                await db.Database.ExecuteSqlRawAsync("SELECT 1");
            }

            return cronometro.Elapsed / 10;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    });
}
