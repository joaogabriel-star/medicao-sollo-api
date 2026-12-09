using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Tests.Importacao.Processador;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Etapa 3c, passo 3 (docs/02 3.5-A, v0.8): <c>POST .../planilha/vinculos/{vinculoId}/cadastrar-colaborador</c> cria o
/// colaborador a partir da linha sem cartão e confirma o vínculo; no próximo processamento a linha entra no cálculo,
/// com a R14 "ponto ausente", salvo para quem foi demitido sem dia útil trabalhado. Dados fictícios: meses 2071-xx;
/// CPFs gerados por <see cref="CpfFicticio"/> a partir de "710nn...." e, no processamento, 971.* e 972.* (n = 71, 72).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class CadastrarColaboradorApiTests(ApiFixture fixture)
{
    private sealed record Base(Guid ContratoId, Guid CompetenciaId, Guid AlfaId, string CpfAlfa, Guid LinhaConfirmada, Guid LinhaSemCartao, Guid LinhaCargoDesconhecido);

    private static string Rota(Base b, Guid linha) =>
        $"/api/v1/competencias/{b.CompetenciaId}/planilha/vinculos/{linha}/cadastrar-colaborador";

    [FactSkipSemBanco]
    public async Task Cadastra_a_partir_da_linha_e_confirma_o_vinculo_numa_transacao()
    {
        var b = await PrepararAsync("2071-01", 1);
        var cpf = CpfFicticio.Gerar("710010002");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsJsonAsync(Rota(b, b.LinhaSemCartao), new { cpf = CpfFicticio.SoDigitos(cpf) });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var texto = await resposta.Content.ReadAsStringAsync();
        texto.ShouldNotContain(cpf);                          // só o cpfMascarado volta
        texto.ShouldNotContain(CpfFicticio.SoDigitos(cpf));
        var dto = JsonSerializer.Deserialize<VinculoLinhaPlanilhaDto>(texto, ApiFixture.Json)!;
        dto.Id.ShouldBe(b.LinhaSemCartao);
        dto.Status.ShouldBe(StatusVinculo.Confirmado);
        dto.Colaborador.ShouldNotBeNull();
        dto.Colaborador.CpfMascarado.ShouldBe(Cpf.Mascarar(cpf));
        dto.Colaborador.Matricula.ShouldBe("M-7101");

        var colaborador = await fixture.NoBancoAsync(db => db.Colaboradores.AsNoTracking().SingleAsync(c => c.Id == dto.Colaborador.Id));
        var recepcionista = await CargoAsync("RECEPCIONISTA");
        colaborador.ContratoId.ShouldBe(b.ContratoId);
        colaborador.Cpf.ShouldBe(cpf); // gravado no formato do cartão: "000.000.000-00"
        colaborador.Nome.ShouldBe("ZETA F. SEM CARTAO 2071-01");
        colaborador.Matriculas.ToArray().ShouldBe(new[] { "M-7101" });
        colaborador.CargoAtualId.ShouldBe(recepcionista);
        colaborador.Admissao.ShouldBe(new DateOnly(2070, 5, 4));
        colaborador.Demissao.ShouldBe(new DateOnly(2071, 1, 2));

        var linha = await fixture.NoBancoAsync(db => db.LancamentosPlanilha.AsNoTracking().SingleAsync(l => l.Id == b.LinhaSemCartao));
        linha.StatusVinculo.ShouldBe(StatusVinculo.Confirmado);
        linha.ColaboradorId.ShouldBe(colaborador.Id);
        linha.ConfirmadoPorId.ShouldNotBeNull();

        // Auditado, com o id do colaborador criado e sem o CPF nem o nome nos detalhes.
        var log = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking().SingleAsync(l => l.EntidadeId == colaborador.Id.ToString()));
        log.Entidade.ShouldBe("Colaborador");
        log.StatusHttp.ShouldBe(201);
        log.Detalhes.ShouldNotBeNull();
        log.Detalhes.ShouldContain(b.LinhaSemCartao.ToString());
        log.Detalhes.ShouldNotContain(CpfFicticio.SoDigitos(cpf));
        log.Detalhes.ShouldNotContain(cpf);
        log.Detalhes.ShouldNotContain("ZETA");
    }

    [FactSkipSemBanco]
    public async Task Cpf_invalido_responde_400_e_nao_cria_nada()
    {
        var b = await PrepararAsync("2071-02", 2);
        var valido = CpfFicticio.Gerar("710020002");
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        foreach (var cpf in new[] { "7100200", CpfFicticio.SoDigitos(valido) + "1", CpfFicticio.ComDigitoErrado(valido), "222.222.222-22", "", null })
        {
            var resposta = await fiscal.PostAsJsonAsync(Rota(b, b.LinhaSemCartao), new { cpf });
            resposta.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"CPF de teste nº {cpf?.Length}");
            (await resposta.Content.ReadAsStringAsync()).ShouldContain("\"cpf\"");
        }

        (await StatusDaLinhaAsync(b.LinhaSemCartao)).ShouldBe(StatusVinculo.SemSugestao);
        (await fixture.NoBancoAsync(db => db.Colaboradores.CountAsync(c => c.ContratoId == b.ContratoId && c.Nome.StartsWith("ZETA") && c.Nome.EndsWith("2071-02"))))
            .ShouldBe(0);
    }

    [FactSkipSemBanco]
    public async Task Cpf_existente_responde_409_CPF_EXISTENTE_com_o_colaborador_que_ja_tem_o_cpf()
    {
        var b = await PrepararAsync("2071-03", 3);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        // Digitado sem pontuação; o cadastro guarda com pontuação: os dois formatos são o mesmo CPF.
        var resposta = await fiscal.PostAsJsonAsync(Rota(b, b.LinhaSemCartao), new { cpf = CpfFicticio.SoDigitos(b.CpfAlfa) });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var texto = await resposta.Content.ReadAsStringAsync();
        texto.ShouldNotContain(b.CpfAlfa);
        texto.ShouldNotContain(CpfFicticio.SoDigitos(b.CpfAlfa));
        using var json = JsonDocument.Parse(texto);
        json.RootElement.GetProperty("status").GetInt32().ShouldBe(409);
        json.RootElement.GetProperty("codigo").GetString().ShouldBe("CPF_EXISTENTE");
        var existente = json.RootElement.GetProperty("colaborador").Deserialize<ColaboradorRefDto>(ApiFixture.Json)!;
        existente.Id.ShouldBe(b.AlfaId);
        existente.Nome.ShouldBe("ALFA FICTICIA 2071-03");
        existente.CpfMascarado.ShouldBe(Cpf.Mascarar(b.CpfAlfa));
        existente.Matricula.ShouldBe(string.Empty);

        (await StatusDaLinhaAsync(b.LinhaSemCartao)).ShouldBe(StatusVinculo.SemSugestao);
        (await fixture.NoBancoAsync(db => db.Colaboradores.CountAsync(c => c.ContratoId == b.ContratoId && c.Cpf == b.CpfAlfa))).ShouldBe(1);
    }

    [FactSkipSemBanco]
    public async Task Fora_de_Rascunho_EmSaneamento_e_Respondida_responde_409_STATUS_INVALIDO()
    {
        var b = await PrepararAsync("2071-04", 4);
        await fixture.NoBancoAsync(db => db.Competencias.Where(c => c.Id == b.CompetenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, StatusCompetencia.EmConferencia)));
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var resposta = await fiscal.PostAsJsonAsync(Rota(b, b.LinhaSemCartao), new { cpf = CpfFicticio.Gerar("710040002") });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var json = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("codigo").GetString().ShouldBe("STATUS_INVALIDO");
        json.RootElement.TryGetProperty("colaborador", out _).ShouldBeFalse();
        (await StatusDaLinhaAsync(b.LinhaSemCartao)).ShouldBe(StatusVinculo.SemSugestao);
    }

    [FactSkipSemBanco]
    public async Task Linha_ja_confirmada_ou_cargo_desconhecido_responde_422_e_permissoes()
    {
        var b = await PrepararAsync("2071-05", 5);
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        using var sollo = await fixture.CriarClienteAutenticadoAsync("sollo@teste.local");
        var corpo = new { cpf = CpfFicticio.Gerar("710050002") };

        var confirmada = await fiscal.PostAsJsonAsync(Rota(b, b.LinhaConfirmada), corpo);
        confirmada.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await confirmada.Content.ReadAsStringAsync()).ShouldContain("linha 10");

        var semCargo = await fiscal.PostAsJsonAsync(Rota(b, b.LinhaCargoDesconhecido), corpo);
        semCargo.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var textoCargo = await semCargo.Content.ReadAsStringAsync();
        textoCargo.ShouldContain("linha 13");
        textoCargo.ShouldNotContain("OMEGA");

        (await fiscal.PostAsJsonAsync(Rota(b, Guid.NewGuid()), corpo)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await leitura.PostAsJsonAsync(Rota(b, b.LinhaSemCartao), corpo)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await sollo.PostAsJsonAsync(Rota(b, b.LinhaSemCartao), corpo)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await StatusDaLinhaAsync(b.LinhaSemCartao)).ShouldBe(StatusVinculo.SemSugestao);
    }

    // ---------- Processamento seguinte (a linha entra no cálculo) ----------

    /// <summary>
    /// Processa (a linha 3 fica sem vínculo: não há cartão), cadastra o colaborador pela linha e processa de novo: a linha
    /// continua Confirmada, ganha a linha da medição e, sem demissão, a R14 "ponto ausente".
    /// </summary>
    [FactSkipSemBanco]
    public async Task Proximo_processamento_mantem_o_vinculo_e_mede_a_linha_com_R14()
    {
        var mes = MesCompetencia.De(2071, 7);
        var (linhaMedicao, r14) = await ProcessarCadastrarEProcessarAsync(mes, 71, demissao: null);

        linhaMedicao.ShouldBeTrue();
        r14.ShouldBe(new[] { "sem-cartao" });
    }

    /// <summary>docs/01 R14 (v0.8): demitido no 1º dia útil ou antes não gera R14, mas a linha continua medida.</summary>
    [FactSkipSemBanco]
    public async Task Demitido_sem_dia_util_trabalhado_e_medido_sem_R14()
    {
        var mes = MesCompetencia.De(2071, 8);
        var (linhaMedicao, r14) = await ProcessarCadastrarEProcessarAsync(mes, 72, demissao: mes.PrimeiroDia);

        linhaMedicao.ShouldBeTrue();
        r14.ShouldBeEmpty();
    }

    private async Task<(bool LinhaMedicao, string?[] R14)> ProcessarCadastrarEProcessarAsync(MesCompetencia mes, int n, DateOnly? demissao)
    {
        var competenciaId = await CriarCompetenciaComArquivosAsync(mes);
        var nomeZeta = $"ZETA F. SEM CARTAO {mes}";
        var planilha = DadosProcessamento.Planilha(
            DadosProcessamento.Linha(2, DadosProcessamento.NomeAlfa),
            DadosProcessamento.Linha(3, nomeZeta, $"M-{n}") with { Admissao = new DateOnly(2070, 5, 4), Demissao = demissao });
        await using var api = new ApiComLeitorFixo(fixture, new LeitorFixo(DadosProcessamento.Ponto(mes, n), planilha));
        using var fiscal = await api.ClienteAsync("fiscal@teste.local");

        (await fiscal.PostAsync($"/api/v1/competencias/{competenciaId}/processar", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var linha3 = await fixture.NoBancoAsync(db => db.LancamentosPlanilha.AsNoTracking()
            .SingleAsync(l => l.CompetenciaId == competenciaId && l.LinhaPlanilha == 3));
        linha3.StatusVinculo.ShouldNotBe(StatusVinculo.Confirmado); // sem cartão, ninguém a reconhece

        var cadastro = await fiscal.PostAsJsonAsync(
            $"/api/v1/competencias/{competenciaId}/planilha/vinculos/{linha3.Id}/cadastrar-colaborador",
            new { cpf = CpfFicticio.Gerar($"7{n:00}000003") });
        cadastro.StatusCode.ShouldBe(HttpStatusCode.Created);
        var colaboradorId = (await cadastro.Content.ReadFromJsonAsync<VinculoLinhaPlanilhaDto>(ApiFixture.Json))!.Colaborador!.Id;

        // Antes de processar de novo, a linha ainda não está na medição (decisão 7 do passo 0).
        (await fixture.NoBancoAsync(db => db.LinhasMedicao.AnyAsync(l => l.CompetenciaId == competenciaId && l.ColaboradorId == colaboradorId)))
            .ShouldBeFalse();

        (await fiscal.PostAsync($"/api/v1/competencias/{competenciaId}/processar", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var depois = await fixture.NoBancoAsync(db => db.LancamentosPlanilha.AsNoTracking()
            .SingleAsync(l => l.CompetenciaId == competenciaId && l.LinhaPlanilha == 3));
        depois.StatusVinculo.ShouldBe(StatusVinculo.Confirmado);
        depois.ColaboradorId.ShouldBe(colaboradorId);
        depois.ConfirmadoPorId.ShouldNotBeNull(); // autor e data da confirmação manual preservados (D6)

        var medida = await fixture.NoBancoAsync(db => db.LinhasMedicao.AnyAsync(l => l.CompetenciaId == competenciaId && l.ColaboradorId == colaboradorId));
        var r14 = await fixture.NoBancoAsync(db => db.Pendencias.AsNoTracking()
            .Where(p => p.CompetenciaId == competenciaId && p.ColaboradorId == colaboradorId && p.Regra == RegraId.R14
                        && p.Status != StatusPendencia.ResolvidaPorReprocessamento)
            .Select(p => p.ChaveIdentidade)
            .ToListAsync());
        return (medida, r14.Select(c => c is null ? null : c.Split('|')[0].Split(':').ElementAtOrDefault(1)).ToArray());
    }

    // ---------- Apoio ----------

    private Task<StatusVinculo> StatusDaLinhaAsync(Guid linhaId) =>
        fixture.NoBancoAsync(db => db.LancamentosPlanilha.AsNoTracking().Where(l => l.Id == linhaId).Select(l => l.StatusVinculo).SingleAsync());

    private Task<Guid> CargoAsync(string nomeLido) =>
        fixture.NoBancoAsync(async db =>
        {
            var contratoId = await fixture.ContratoSeedIdAsync();
            var cargos = await db.Cargos.AsNoTracking().Where(c => c.ContratoId == contratoId).ToListAsync();
            return cargos.First(c => c.Corresponde(nomeLido)).Id;
        });

    /// <summary>
    /// Competência (pela API) e, direto no banco: a planilha, Alfa (com CPF fictício gerado) e quatro linhas:
    /// 10 confirmada em Alfa, 11 sugerida a ninguém (não usada), 12 sem cartão e sem sugestão (RECEPCIONISTA, com
    /// matrícula, admissão e demissão) e 13 com um cargo que o contrato não tem.
    /// </summary>
    private async Task<Base> PrepararAsync(string mes, int n)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var cpfAlfa = CpfFicticio.Gerar($"710{n:00}0001");
        var competenciaId = await CriarCompetenciaComArquivosAsync(MesCompetencia.Parse(mes));

        return await fixture.NoBancoAsync(async db =>
        {
            var planilhaId = await db.ArquivosImportados.Where(a => a.CompetenciaId == competenciaId && a.Tipo == TipoArquivo.PlanilhaMedicao)
                .Select(a => a.Id).SingleAsync();
            var alfa = new Colaborador(contratoId, cpfAlfa, $"ALFA FICTICIA {mes}", new DateOnly(2025, 1, 10));
            db.Colaboradores.Add(alfa);

            LancamentoPlanilha Linha(int numero, string nome, string cargo, Action<LancamentoPlanilha> vincular)
            {
                var l = new LancamentoPlanilha
                {
                    CompetenciaId = competenciaId, ArquivoId = planilhaId, LinhaPlanilha = numero,
                    NomeNaPlanilha = nome, NomeNormalizado = nome.ToUpperInvariant(), CargoNaPlanilha = cargo,
                };
                vincular(l);
                return l;
            }

            var confirmada = Linha(10, "ALFA F. DA PLANILHA", "RECEPCIONISTA", l => l.VincularAutomaticamente(alfa.Id));
            var semCartao = Linha(12, $"ZETA F. SEM CARTAO {mes}", "RECEPCIONISTA", l => l.Sugerir([]));
            semCartao.MatriculaNaPlanilha = $"M-710{n}";
            semCartao.Admissao = new DateOnly(2070, 5, 4);
            semCartao.Demissao = new DateOnly(2071, n, 2);
            var cargoDesconhecido = Linha(13, $"OMEGA F. CARGO NOVO {mes}", "CARGO QUE NAO EXISTE", l => l.Sugerir([]));
            db.LancamentosPlanilha.AddRange(confirmada, semCartao, cargoDesconhecido);
            await db.SaveChangesAsync();

            return new Base(contratoId, competenciaId, alfa.Id, cpfAlfa, confirmada.Id, semCartao.Id, cargoDesconhecido.Id);
        });
    }

    /// <summary>Competência criada pela API (como Fiscal) e os dois arquivos vigentes, registrados direto no banco.</summary>
    private async Task<Guid> CriarCompetenciaComArquivosAsync(MesCompetencia mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var resposta = await fiscal.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes = mes.ToString() });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        var competenciaId = (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;

        await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = (await db.Usuarios.SingleAsync(u => u.Email == "fiscal@teste.local")).Id;
            ArquivoImportado Arquivo(TipoArquivo tipo, string extensao, char preenchimento) => new()
            {
                CompetenciaId = competenciaId, Tipo = tipo, NomeOriginal = $"ficticio{extensao}",
                CaminhoStorage = $"{contratoId}/{competenciaId}/ficticio{extensao}", TamanhoBytes = 1,
                Sha256 = $"{mes.Ano}{mes.Mes:00}".PadRight(64, preenchimento), EnviadoPorId = usuarioId, EnviadoEm = DateTimeOffset.UtcNow,
            };
            db.ArquivosImportados.AddRange(Arquivo(TipoArquivo.PlanilhaMedicao, ".xlsx", 'c'), Arquivo(TipoArquivo.PontoPdf, ".pdf", 'd'));
            await db.SaveChangesAsync();
            return 0;
        });
        return competenciaId;
    }

    /// <summary>Cópia da API com a leitura de arquivos trocada (como em <see cref="ProcessamentoApiTests"/>).</summary>
    private sealed class ApiComLeitorFixo(ApiFixture fixture, LeitorFixo leitor) : IAsyncDisposable
    {
        private readonly WebApplicationFactory<Program> _fabrica = fixture.Fabrica.WithWebHostBuilder(b =>
            b.ConfigureTestServices(s => s.AddScoped<ILeitorArquivosProcessamento>(_ => leitor)));

        public async Task<HttpClient> ClienteAsync(string email)
        {
            using var principal = await fixture.CriarClienteAutenticadoAsync(email);
            var cliente = _fabrica.CreateClient();
            cliente.DefaultRequestHeaders.Authorization = principal.DefaultRequestHeaders.Authorization;
            return cliente;
        }

        public ValueTask DisposeAsync() => _fabrica.DisposeAsync();
    }
}
