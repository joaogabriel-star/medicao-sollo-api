using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Imr;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Importacao.Processador;

/// <summary>Quem pediu o processamento: vai no <see cref="Processamento"/> e nos LogAcesso das mudanças de cadastro (D3).</summary>
public sealed record ExecutorProcessamento(Guid UsuarioId, string UsuarioNome, Perfil Perfil, string Acao, string Ip);

/// <summary>
/// POST /competencias/{id}/processar, passos 1 a 3 da docs/02 seção 3.6 (etapa 2). Desenho aprovado em 04/12 (D1 a D10):
/// <list type="number">
/// <item>Lê o PDF e a planilha em memória. Erro de estrutura (D9): grava só o <see cref="Processamento"/> com
/// <c>Sucesso = false</c> e NÃO mexe nos dados do processamento anterior.</item>
/// <item>Numa transação: o CPF de cada cartão cria ou atualiza o colaborador (nome, cargo, matrícula; D3, com
/// LogAcesso de cada mudança; admissão vazia quando ilegível, D2); recria cartões e dias; vincula e recria as linhas da
/// planilha (o autor de uma confirmação manual é mantido, D6); recria as páginas anexas e reaplica as decisões
/// guardadas pela chave SHA-256 + página, partindo o item quando as decisões divergem.</item>
/// </list>
/// Avisos e erros citam só página, linha e coluna, nunca nome, CPF ou texto do PDF.
/// </summary>
public sealed class ProcessadorCompetencia(MedicaoSolloDbContext db, ILeitorArquivosProcessamento leitor, TimeProvider tempo)
{
    private static readonly JsonSerializerOptions OpcoesJson = CriarOpcoesJson();

    public async Task<Processamento> ProcessarAsync(
        Competencia competencia, ArquivoImportado planilha, ArquivoImportado pdf, ExecutorProcessamento quem, CancellationToken ct)
    {
        var inicio = tempo.GetTimestamp();
        var mes = MesCompetencia.Parse(competencia.Mes);
        var processamento = new Processamento
        {
            CompetenciaId = competencia.Id,
            ArquivoPlanilhaId = planilha.Id,
            ArquivoPontoId = pdf.Id,
            ExecutadoPorId = quem.UsuarioId,
            ExecutadoEm = tempo.GetUtcNow(),
        };

        // ---------- Passos 1 e 2: leitura, só em memória ----------
        var erros = new List<ErroImportacao>();
        var avisosPlanilha = new List<ErroImportacao>();
        var avisosPonto = new List<ErroImportacao>();

        var ponto = await LerAsync(() => leitor.LerPontoAsync(pdf, ct), erros,
            ArquivoErroImportacao.Ponto, CodigosAvisoPonto.NaoPdfTexto, "Não foi possível abrir o PDF de ponto. Envie o arquivo de novo.");
        var lida = await LerAsync(() => leitor.LerPlanilhaAsync(planilha, mes, ct), erros,
            ArquivoErroImportacao.Planilha, CodigosAvisoPlanilha.CabecalhoNaoEncontrado, "Não foi possível abrir a planilha. Envie o arquivo de novo.");

        if (ponto is not null)
        {
            foreach (var aviso in ponto.Avisos)
            {
                (aviso.Codigo == CodigosAvisoPonto.NaoPdfTexto ? erros : avisosPonto).Add(DoPonto(aviso));
            }

            erros.AddRange(PeriodosDivergentes(ponto, mes));
        }

        if (lida is not null)
        {
            erros.AddRange(lida.Erros.Select(DaPlanilha));
            avisosPlanilha.AddRange(lida.Avisos.Select(DaPlanilha));
        }

        if (ponto is null || lida is null || erros.Count > 0)
        {
            processamento.Sucesso = false;
            processamento.ErrosLayout = erros;
            processamento.Avisos = [.. avisosPlanilha, .. avisosPonto];
            processamento.DuracaoMs = Duracao(inicio);
            db.Processamentos.Add(processamento);
            await db.SaveChangesAsync(ct);
            return processamento;
        }

        // ---------- Gravação, numa transação ----------
        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        // Trava a linha da competência até o commit: um segundo "processar" simultâneo (clique duplo, duas abas) espera
        // este terminar e então vê os dados já gravados, em vez de duplicar colaboradores, cartões e linhas.
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM competencia WHERE id = {competencia.Id} FOR UPDATE", ct);
        var agora = processamento.ExecutadoEm;

        var cargos = await db.Cargos.AsNoTracking().Include(c => c.Valores)
            .Where(c => c.ContratoId == competencia.ContratoId).ToListAsync(ct);
        var parametros = (await db.Contratos.AsNoTracking().SingleAsync(c => c.Id == competencia.ContratoId, ct)).Parametros;
        var donoPorPagina = await AtualizarCadastroAsync(competencia.ContratoId, ponto, cargos, quem, agora, avisosPonto, ct);

        // Ocorrências do ponto: recriadas (passo 4). As manuais e as da planilha ficam.
        await db.Ocorrencias.Where(o => o.CompetenciaId == competencia.Id && o.Origem == OrigemOcorrencia.Ponto).ExecuteDeleteAsync(ct);

        // Cartões e dias: recriados (os dias saem junto, pela FK em cascata).
        await db.CartoesPonto.Where(c => c.CompetenciaId == competencia.Id).ExecuteDeleteAsync(ct);
        var cartoesNovos = ponto.Cartoes
            .Select(c => (Lido: c, Entidade: NovoCartao(c, competencia.Id, pdf.Id, donoPorPagina.GetValueOrDefault(c.Pagina)?.Id)))
            .ToList();
        db.CartoesPonto.AddRange(cartoesNovos.Select(c => c.Entidade));

        // Passo 3: vínculos da planilha. Candidatos = donos dos cartões (D5) e, desde a v0.8, quem a fiscalização ligou à
        // mão numa linha desta competência sem ter cartão (cadastrar-colaborador ou PUT de vínculo): senão a linha
        // voltaria a SemSugestao e nunca entraria no cálculo.
        var conhecidos = await ColaboradoresConhecidosAsync(competencia.Id, donoPorPagina, ct);
        var candidatos = conhecidos.Values
            .Select(c => new CandidatoColaborador(c.Id, c.Nome, c.Cpf, c.Matriculas, c.NomesAlternativos))
            .ToList();
        var vinculos = VinculadorPlanilha.Vincular(lida.Linhas, candidatos, cargos);
        avisosPlanilha.AddRange(vinculos.Avisos.Select(DaPlanilha));
        var linhas = await RecriarLinhasAsync(competencia.Id, planilha.Id, lida, vinculos, ct);

        // Páginas anexas: sugestão + decisões guardadas (mesmo PDF = mesmo SHA-256).
        await db.PaginasAnexas.Where(p => p.CompetenciaId == competencia.Id).ExecuteDeleteAsync(ct);
        var sugestoes = VinculadorPaginas.Sugerir(
            ponto.PaginasNaoCartao,
            ponto.Cartoes.Where(c => donoPorPagina.ContainsKey(c.Pagina)).Select(c => new CartaoComDono(c.Pagina, donoPorPagina[c.Pagina].Id)).ToList(),
            candidatos);
        var decisoes = await db.DecisoesPaginasAnexas.AsNoTracking()
            .Where(d => d.ContratoId == competencia.ContratoId && d.Sha256Pdf == pdf.Sha256)
            .ToDictionaryAsync(d => d.Pagina, ct);
        var itens = DecisoesPaginas.Aplicar(sugestoes.Itens, decisoes);
        var paginasAnexas = itens.Select(i => i.Criar(competencia.Id, pdf.Id)).ToList();
        var lidasPorPagina = ponto.PaginasNaoCartao.ToDictionary(p => p.Pagina);
        DatasLidasPaginas.Preencher(paginasAnexas, lidasPorPagina, mes.Ano, mes.Mes); // 3c-B
        TitulosPagina.Preencher(paginasAnexas, lidasPorPagina); // 3c-C, B3
        db.PaginasAnexas.AddRange(paginasAnexas);
        avisosPonto.AddRange(itens.Where(DecisoesPaginas.PrecisaDeDono).Select(i => DoPonto(new AvisoPonto(
            CodigosAvisoPonto.PaginaSemDono, i.Item.PaginaInicial, null,
            $"Pág. {i.Item.PaginaInicial}: página sem dono identificado; escolha o colaborador na T03."))));

        var citados = CitadosNaPlanilha(vinculos);
        avisosPonto.AddRange(CartoesSemPosto(ponto, donoPorPagina, citados));

        // Passos 4 e 5: ocorrências do ponto, coberturas e vínculo das páginas anexas às ausências.
        // Os achados de cobertura (R05, R06, R21) ficam em memória: viram pendências junto com as demais regras
        // (etapa 3a, passo 5), que trazem a identidade e o reprocessamento da seção 3.8.
        await db.Coberturas.Where(c => c.CompetenciaId == competencia.Id && c.Origem == OrigemOcorrencia.Ponto).ExecuteDeleteAsync(ct);
        var (ocorrencias, conciliacao, ligacao, conferidos, calendario) = Conferir(competencia.Id, mes, parametros, cartoesNovos, donoPorPagina, citados, ponto, paginasAnexas);
        db.Ocorrencias.AddRange(ocorrencias);
        db.Coberturas.AddRange(conciliacao.Coberturas);

        // Passo 6: linhas da medição (C01–C05) e R19. Os achados (R09 com a proposta, R19) também ficam em memória.
        var dispensas = DispensasPorColaborador(ocorrencias);
        var linhasConferidas = await GravarLinhasMedicaoAsync(
            competencia.Id, mes, linhas, conhecidos, cargos, conferidos, conciliacao, dispensas, parametros, agora, avisosPlanilha, ct);

        // v0.8: dias de ausência de cada titular (fatos; o resultado é calculado na leitura). Recriados.
        await db.AusenciasDia.Where(a => a.CompetenciaId == competencia.Id).ExecuteDeleteAsync(ct);
        db.AusenciasDia.AddRange(DiasDeAusencia(competencia.Id, linhasConferidas, conferidos, ocorrencias, conciliacao));

        // Passo 7: regras e pendências, com a identidade da seção 3.8 (as manuais nunca são tocadas).
        var medidos = linhasConferidas.Select(l => l.Linha.ColaboradorId).ToHashSet();
        var geradas = GeradorPendencias.Gerar(new EntradaRegras(
            mes, linhasConferidas, conciliacao.Achados, dispensas, CartoesSemLinha(ponto, donoPorPagina, citados),
            ocorrencias,
            paginasAnexas.ToDictionary(p => p.Id, p => new AnexoResumo(p.PaginaInicial, p.Status == StatusVinculo.Confirmado, p.ColaboradorId, p.TipoAnexo)),
            linhas
                .Where(l => l.StatusVinculo == StatusVinculo.Confirmado && l.ColaboradorId is { } id && medidos.Contains(id)
                            && l.Demissao is { } d && d >= mes.PrimeiroDia && d <= mes.UltimoDia)
                .Select(l => new Desligamento(l.ColaboradorId!.Value, l.LinhaPlanilha, l.Demissao!.Value))
                .ToList(),
            paginasAnexas
                .Where(p => p.Status == StatusVinculo.Confirmado && p.TipoAnexo == TipoAnexo.Trct && p.ColaboradorId is not null)
                .Select(p => p.ColaboradorId!.Value)
                .ToHashSet(),
            ponto.Cartoes.Where(c => donoPorPagina.ContainsKey(c.Pagina)).Select(c => new CartaoRegras(donoPorPagina[c.Pagina].Id, c)).ToList(),
            linhas.Where(l => l.StatusVinculo == StatusVinculo.Confirmado).ToList(),
            cargos,
            conciliacao.Coberturas,
            conhecidos.Values.ToDictionary(c => c.Id, c => c.Qualificacoes.Escolaridade),
            conhecidos.Values.Where(c => c.CargoAtualId is not null).ToDictionary(c => c.Id, c => c.CargoAtualId!.Value),
            parametros.LimiteJornadaContinuaMinutos,
            calendario.PrimeiroDiaUtil,
            await AnexosAvulsosAsync(competencia.Id, ct),
            parametros.ToleranciaJornadaContinuaMinutos));
        var existentes = await db.Pendencias
            .Where(p => p.CompetenciaId == competencia.Id && p.ChaveIdentidade != null)
            .ToListAsync(ct);
        var pendencias = ReconciliadorPendencias.Reconciliar(competencia.Id, existentes, geradas, agora, pdf.Id);
        db.Pendencias.AddRange(pendencias.Novas);

        // Passo 8: IMR automático (C06). As pendências levam o indicador e os pontos; os itens automáticos são refeitos.
        var automaticas = existentes.Concat(pendencias.Novas).DistinctBy(p => p.Id).ToList();
        foreach (var p in automaticas)
        {
            p.IndicadorImr = CalculadoraImr.Indicador(p.Regra);
            p.PontosImr = CalculadoraImr.PontosDaRegra(p.Regra, parametros.ImrPontos);
        }

        await GravarItensImrAsync(competencia.Id, CalculadoraImr.ItensAutomaticos(
            automaticas.Select(p => new PendenciaImr(p.Id, p.Regra, p.Severidade, p.Status, p.ColaboradorId)), parametros.ImrPontos), ct);
        var anexosSemOcorrencia = AnexosSemOcorrencia(paginasAnexas, ligacao);
        var avisosAnexos = anexosSemOcorrencia.Select(p => new ErroImportacao
        {
            Arquivo = ArquivoErroImportacao.Anexo,
            Local = $"Ponto pág. {p.PaginaInicial}",
            Codigo = CodigosAvisoAnexo.SemOcorrencia,
            Mensagem = $"Pág. {p.PaginaInicial}: anexo sem ocorrência correspondente na data.",
        });

        await db.SaveChangesAsync(ct);

        processamento.Sucesso = true;
        processamento.Avisos = [.. avisosPlanilha, .. avisosPonto, .. avisosAnexos];
        // 3c-B: linha anotada para o ofício (pendência manual com o número da linha) sai dos nomes pendentes.
        var linhasAnotadas = (await db.Pendencias.AsNoTracking()
                .Where(p => p.CompetenciaId == competencia.Id && p.Regra == RegraId.Manual && p.ChaveIdentidade == null && p.LinhaPlanilha != null)
                .Select(p => p.LinhaPlanilha!.Value)
                .ToListAsync(ct))
            .ToHashSet();
        processamento.Contagens = Contar(ponto, lida, linhas, itens, ocorrencias, conciliacao, paginasAnexas, ligacao, linhasAnotadas);
        processamento.Contagens.Pendencias = pendencias.Contagem;
        processamento.DuracaoMs = Duracao(inicio);
        db.Processamentos.Add(processamento);
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return processamento;
    }

    // ------------------------------------------------------------------ leitura

    private static async Task<T?> LerAsync<T>(
        Func<Task<T>> ler, List<ErroImportacao> erros, ArquivoErroImportacao arquivo, string codigo, string mensagem)
        where T : class
    {
        try
        {
            return await ler();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A mensagem da exceção não é repassada: pode citar trechos do arquivo.
            erros.Add(new ErroImportacao { Arquivo = arquivo, Local = arquivo.ToString(), Codigo = codigo, Mensagem = mensagem });
            return null;
        }
    }

    /// <summary>PONTO_PERIODO_DIVERGENTE (bloqueia): o período do cartão precisa ser o mês da competência.</summary>
    private static IEnumerable<ErroImportacao> PeriodosDivergentes(ResultadoLeituraPonto ponto, MesCompetencia mes)
    {
        var divergentes = ponto.Cartoes
            .Where(c => c.PeriodoInicio is { } i && c.PeriodoFim is { } f && (i != mes.PrimeiroDia || f != mes.UltimoDia))
            .OrderBy(c => c.Pagina)
            .ToList();
        if (divergentes.Count == 0)
        {
            yield break;
        }

        // Um único erro para o arquivo (docs/02 seção 5): a contagem e até 3 páginas de exemplo.
        var exemplos = string.Join("; ", divergentes.Take(3).Select(c =>
            $"o da pág. {c.Pagina} é de {Data(c.PeriodoInicio!.Value, "dd/MM")} a {Data(c.PeriodoFim!.Value, "dd/MM/yyyy")}"));
        var quantidade = divergentes.Count == 1 ? "1 cartão tem" : $"{divergentes.Count} cartões têm";
        yield return DoPonto(new AvisoPonto(CodigosAvisoPonto.PeriodoDivergente, null, null,
            $"{quantidade} período diferente de {mes.Mes:00}/{mes.Ano:0000} (por exemplo, {exemplos})."));
    }

    // ------------------------------------------------------------------ cadastro (D2, D3)

    /// <summary>
    /// O CPF do cartão identifica o colaborador (D10). CPF novo cria o cadastro; CPF conhecido atualiza nome, cargo e
    /// matrícula pelo cartão (D3) e preenche a admissão se ela estava vazia. Cada criação ou mudança gera um LogAcesso.
    /// Devolve o dono de cada página de cartão.
    /// </summary>
    private async Task<Dictionary<int, Colaborador>> AtualizarCadastroAsync(
        Guid contratoId, ResultadoLeituraPonto ponto, List<Cargo> cargos, ExecutorProcessamento quem, DateTimeOffset agora,
        List<ErroImportacao> avisos, CancellationToken ct)
    {
        var cadastro = await db.Colaboradores.Where(c => c.ContratoId == contratoId).ToListAsync(ct);
        var porCpf = cadastro
            .GroupBy(c => InterpretadorPonto.CpfCanonico(c.Cpf))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var donoPorPagina = new Dictionary<int, Colaborador>();

        foreach (var grupo in ponto.Cartoes.Where(c => c.Cpf is not null).GroupBy(c => c.Cpf!).OrderBy(g => g.Min(c => c.Pagina)))
        {
            var cartao = grupo.MinBy(c => c.Pagina)!;
            var cargo = cargos.FirstOrDefault(c => c.Corresponde(cartao.Cargo));

            if (!porCpf.TryGetValue(grupo.Key, out var colaborador))
            {
                if (string.IsNullOrWhiteSpace(cartao.Nome))
                {
                    avisos.Add(DoPonto(new AvisoPonto(CodigosAvisoPonto.CartaoIlegivel, cartao.Pagina, null,
                        $"Pág. {cartao.Pagina}: não foi possível ler o nome do cartão; o colaborador não foi cadastrado.")));
                    continue;
                }

                colaborador = new Colaborador(contratoId, grupo.Key, Cortar(cartao.Nome, 200)!, cartao.Admissao);
                if (!string.IsNullOrWhiteSpace(cartao.Matricula))
                {
                    colaborador.RegistrarMatricula(Cortar(cartao.Matricula, 40)!);
                }

                colaborador.DefinirCargo(cargo?.Id);
                db.Colaboradores.Add(colaborador);
                porCpf[grupo.Key] = colaborador;

                db.LogsAcesso.Add(Log(quem, agora, colaborador.Id, "Colaborador criado pelo cartão de ponto", new
                {
                    pagina = cartao.Pagina,
                    nome = colaborador.Nome,
                    matricula = colaborador.Matriculas.FirstOrDefault(),
                    cargoId = colaborador.CargoAtualId,
                    admissao = colaborador.Admissao,
                }));

                if (cartao.Admissao is null)
                {
                    avisos.Add(DoPonto(new AvisoPonto(CodigosAvisoPonto.AdmissaoAusente, cartao.Pagina, null,
                        $"Pág. {cartao.Pagina}: cartão sem data de admissão legível; colaborador criado sem admissão.")));
                }
            }
            else
            {
                var mudancas = AtualizarPeloCartao(colaborador, cartao, cargo);
                if (mudancas.Count > 0)
                {
                    db.LogsAcesso.Add(Log(quem, agora, colaborador.Id, "Cadastro atualizado pelo cartão de ponto",
                        new { pagina = cartao.Pagina, mudancas }));
                }
            }

            foreach (var c in grupo)
            {
                donoPorPagina[c.Pagina] = colaborador;
            }
        }

        return donoPorPagina;
    }

    /// <summary>
    /// Donos dos cartões e, sem cartão neste mês, os colaboradores confirmados à mão (autor gravado) numa linha da planilha
    /// desta competência. Chame ANTES de recriar as linhas: a confirmação anterior é lida delas.
    /// </summary>
    private async Task<Dictionary<Guid, Colaborador>> ColaboradoresConhecidosAsync(
        Guid competenciaId, Dictionary<int, Colaborador> donoPorPagina, CancellationToken ct)
    {
        var conhecidos = donoPorPagina.Values.DistinctBy(c => c.Id).ToDictionary(c => c.Id);
        var confirmadosAMao = await db.LancamentosPlanilha.AsNoTracking()
            .Where(l => l.CompetenciaId == competenciaId && l.StatusVinculo == StatusVinculo.Confirmado
                        && l.ConfirmadoPorId != null && l.ColaboradorId != null)
            .Select(l => l.ColaboradorId!.Value)
            .Distinct()
            .ToListAsync(ct);
        var faltam = confirmadosAMao.Where(id => !conhecidos.ContainsKey(id)).ToList();
        if (faltam.Count > 0)
        {
            foreach (var c in await db.Colaboradores.Where(c => faltam.Contains(c.Id)).ToListAsync(ct))
            {
                conhecidos[c.Id] = c;
            }
        }

        return conhecidos;
    }

    private sealed record Mudanca(string Campo, object? Anterior, object? Novo);

    private static List<Mudanca> AtualizarPeloCartao(Colaborador colaborador, CartaoLido cartao, Cargo? cargo)
    {
        var mudancas = new List<Mudanca>();

        var nome = Cortar(TextoNormalizado.LimparEspacos(cartao.Nome), 200);
        if (!string.IsNullOrEmpty(nome) && nome != colaborador.Nome)
        {
            mudancas.Add(new Mudanca("nome", colaborador.Nome, nome));
            colaborador.AtualizarNome(nome);
        }

        var matricula = Cortar(TextoNormalizado.LimparEspacos(cartao.Matricula), 40);
        if (!string.IsNullOrEmpty(matricula) && !colaborador.Matriculas.Contains(matricula))
        {
            mudancas.Add(new Mudanca("matricula", colaborador.Matriculas.FirstOrDefault(), matricula));
            colaborador.RegistrarMatricula(matricula);
        }

        if (cargo is not null && cargo.Id != colaborador.CargoAtualId)
        {
            mudancas.Add(new Mudanca("cargoId", colaborador.CargoAtualId, cargo.Id));
            colaborador.DefinirCargo(cargo.Id);
        }

        // Admissão: só preenche quando estava vazia (D2); não sobrescreve a que já existe.
        if (colaborador.Admissao is null && cartao.Admissao is { } admissao &&
            (colaborador.Demissao is null || colaborador.Demissao >= admissao))
        {
            mudancas.Add(new Mudanca("admissao", null, admissao));
            colaborador.DefinirAdmissaoEDemissao(admissao, colaborador.Demissao);
        }

        return mudancas;
    }

    private static LogAcesso Log(ExecutorProcessamento quem, DateTimeOffset agora, Guid colaboradorId, string finalidade, object detalhes) => new()
    {
        UsuarioId = quem.UsuarioId,
        UsuarioNome = quem.UsuarioNome,
        Perfil = quem.Perfil,
        Acao = quem.Acao,
        Entidade = "Colaborador",
        EntidadeId = colaboradorId.ToString(),
        Finalidade = finalidade,
        Ip = quem.Ip,
        Em = agora,
        StatusHttp = 200,
        Detalhes = JsonSerializer.Serialize(detalhes, OpcoesJson),
    };

    // ------------------------------------------------------------------ cartões

    private static CartaoPonto NovoCartao(CartaoLido c, Guid competenciaId, Guid arquivoId, Guid? colaboradorId) => new()
    {
        CompetenciaId = competenciaId,
        ArquivoId = arquivoId,
        ColaboradorId = colaboradorId,
        PaginaPdf = c.Pagina,
        Layout = c.Layout,
        NomeLido = Cortar(c.Nome, 200),
        MatriculaLida = Cortar(c.Matricula, 40),
        CargoLido = Cortar(c.Cargo, 100),
        CpfLido = Cortar(c.Cpf, 14),
        AdmissaoLida = c.Admissao,
        Lotacao = Cortar(c.Lotacao, 200),
        Jornada = Cortar(c.Jornada, 100),
        Assinado = c.Assinado,
        DiasTrabalhados = c.Rodape.DiasTrabalhados,
        SaldoMesMinutos = c.Rodape.SaldoMesMinutos,
        Faltas = c.Rodape.Faltas,
        FaltasInjustificadas = c.Rodape.FaltasInjustificadas,
        FaltasJustificadas = c.Rodape.FaltasJustificadas,
        Dias = c.Dias.Select(d => new DiaPonto
        {
            Data = d.Data,
            DiaSemana = Cortar(d.DiaSemana, 10) ?? string.Empty,
            Posto = Cortar(d.Posto, 100),
            CargaMinutos = d.CargaMinutos,
            Batidas = d.Batidas.Select(b => new BatidaPonto { Hora = b.Hora, Ajustada = b.Ajustada }).ToList(),
            SaldoNegativoMinutos = d.SaldoNegativoMinutos,
            SaldoPositivoMinutos = d.SaldoPositivoMinutos,
            HoraExtraMinutos = d.HoraExtraMinutos,
            BancoHorasMinutos = d.BancoHorasMinutos,
            BancoSaldoMinutos = d.BancoSaldoMinutos,
            ObservacaoBruta = d.ObservacaoBruta,
            TipoDia = d.TipoDia,
            TipoOcorrencia = d.TipoOcorrencia,
            CoberturaTipo = d.CoberturaTipo,
            CoberturaNomeLido = Cortar(d.CoberturaNome, 200),
        }).ToList(),
    };

    /// <summary>Colaboradores confirmados OU sugeridos em alguma linha da planilha.</summary>
    private static HashSet<Guid> CitadosNaPlanilha(ResultadoVinculoPlanilha vinculos) =>
        vinculos.Vinculos
            .SelectMany(v => v.Sugestoes.Select(s => (Guid?)s.ColaboradorId).Append(v.ColaboradorId))
            .OfType<Guid>()
            .ToHashSet();

    /// <summary>
    /// PONTO_CPF_SEM_POSTO (regra de 04/12): o colaborador do cartão não está confirmado NEM sugerido em nenhuma linha.
    /// </summary>
    private static IEnumerable<ErroImportacao> CartoesSemPosto(
        ResultadoLeituraPonto ponto, Dictionary<int, Colaborador> donoPorPagina, HashSet<Guid> citados)
    {
        return ponto.Cartoes
            .Where(c => donoPorPagina.TryGetValue(c.Pagina, out var dono) && !citados.Contains(dono.Id))
            .Select(c => DoPonto(new AvisoPonto(CodigosAvisoPonto.CpfSemPosto, c.Pagina, null,
                $"Pág. {c.Pagina}: cartão MCID de colaborador sem linha na planilha.")));
    }

    // ------------------------------------------------------------------ ocorrências e anexos (passo 4)

    private sealed record ResultadoConferencia(
        List<Ocorrencia> Ocorrencias, ResultadoConciliacao Conciliacao, ResultadoVinculoAnexos Ligacao,
        List<CartaoConferencia> Conferidos, CalendarioCompetencia Calendario);

    /// <summary>
    /// Passos 4 e 5 da seção 3.6, em memória: calendário (feriados detectados nos cartões dos colaboradores da planilha, ou
    /// em todos se nenhum estiver citado, mais <c>feriadosExtras</c>); ocorrências de cada cartão com dono; conciliação das
    /// coberturas (que marca as ocorrências cobertas e o colaborador da outra ponta no DiaPonto); e, por último, o vínculo
    /// das páginas anexas (a dispensa só vale para ausência que ficou sem cobertura).
    /// </summary>
    private static ResultadoConferencia Conferir(
        Guid competenciaId, MesCompetencia mes, ParametrosContrato parametros,
        List<(CartaoLido Lido, CartaoPonto Entidade)> cartoes, Dictionary<int, Colaborador> donoPorPagina,
        HashSet<Guid> citados, ResultadoLeituraPonto ponto, List<PaginaAnexa> paginasAnexas)
    {
        var daPlanilha = cartoes
            .Where(c => donoPorPagina.TryGetValue(c.Lido.Pagina, out var dono) && citados.Contains(dono.Id))
            .Select(c => c.Lido)
            .ToList();
        var calendario = CalendarioCompetencia.Montar(mes, daPlanilha.Count > 0 ? daPlanilha : cartoes.Select(c => c.Lido), parametros.FeriadosExtras);

        var ocorrencias = new List<Ocorrencia>();
        var conferidos = new List<CartaoConferencia>();
        foreach (var (lido, entidade) in cartoes)
        {
            if (!donoPorPagina.TryGetValue(lido.Pagina, out var dono))
            {
                continue;
            }

            var dias = AvaliadorDias.Avaliar(lido, calendario, parametros.MeioPeriodoSemBatidaEhAusencia);
            var diaPontoPorData = entidade.Dias.GroupBy(d => d.Data).ToDictionary(g => g.Key, g => g.First().Id);
            ocorrencias.AddRange(GeradorOcorrencias.Gerar(competenciaId, dono.Id, lido.Pagina, dias, diaPontoPorData));
            conferidos.Add(new CartaoConferencia(
                lido.Pagina, dono.Id, [dono.Nome, .. dono.NomesAlternativos], citados.Contains(dono.Id), dias, diaPontoPorData));
        }

        var conciliacao = ConciliadorCoberturas.Conciliar(competenciaId, conferidos);
        ConciliadorCoberturas.AplicarNasOcorrencias(ocorrencias, conciliacao);
        MarcarOutraPonta(cartoes, conferidos);

        var lidas = ponto.PaginasNaoCartao.ToDictionary(p => p.Pagina);
        var anexos = paginasAnexas.Select(p => AnexoCandidato.De(p, lidas)).OfType<AnexoCandidato>().ToList();
        return new ResultadoConferencia(ocorrencias, conciliacao, VinculadorAnexos.Ligar(ocorrencias, anexos), conferidos, calendario);
    }

    // ------------------------------------------------------------------ linhas da medição (passo 6)

    /// <summary>
    /// Uma linha da medição por linha da planilha CONFIRMADA. Ficam fora (com o aviso que o vínculo já deu): linha sem
    /// vínculo confirmado (PLAN_NOME_SEM_VINCULO) e cargo desconhecido (PLAN_CARGO_DESCONHECIDO). Cargo sem valor vigente
    /// no dia 1 também fica fora, com CARGO_SEM_VALOR_VIGENTE; cargo com vigência nova dentro do mês gera
    /// CARGO_VIGENCIA_NO_MES, uma vez por cargo (Q29). A linha é atualizada no lugar pela chave (competência,
    /// colaborador), para o id ficar estável; a que sumiu é apagada, salvo se tiver ajuste manual (etapa 4).
    /// </summary>
    private async Task<List<LinhaConferida>> GravarLinhasMedicaoAsync(
        Guid competenciaId, MesCompetencia mes, List<LancamentoPlanilha> lancamentos, IReadOnlyDictionary<Guid, Colaborador> colaboradores,
        List<Cargo> cargos, List<CartaoConferencia> conferidos, ResultadoConciliacao conciliacao,
        IReadOnlyDictionary<Guid, IReadOnlySet<DateOnly>> dispensas,
        ParametrosContrato parametros, DateTimeOffset agora, List<ErroImportacao> avisos, CancellationToken ct)
    {
        var cartaoDe = conferidos.GroupBy(c => c.ColaboradorId).ToDictionary(g => g.Key, g => g.MinBy(c => c.Pagina)!);
        var conferidas = new List<LinhaConferida>();
        var cargosUsados = new List<Cargo>();

        foreach (var lancamento in lancamentos.Where(l => l.StatusVinculo == StatusVinculo.Confirmado).OrderBy(l => l.LinhaPlanilha))
        {
            if (lancamento.ColaboradorId is not { } colaboradorId || !colaboradores.TryGetValue(colaboradorId, out var colaborador))
            {
                continue;
            }

            var cargo = cargos.FirstOrDefault(c => c.Corresponde(lancamento.CargoNaPlanilha));
            if (cargo is null)
            {
                continue; // o vínculo já avisou (PLAN_CARGO_DESCONHECIDO)
            }

            if (ValoresCargoNoMes.NoMes(cargo, mes) is not { } tabela)
            {
                avisos.Add(DaPlanilha(ValoresCargoNoMes.SemValorVigente(lancamento.LinhaPlanilha, mes)));
                continue;
            }

            cargosUsados.Add(cargo);
            conferidas.Add(MontadorLinhaMedicao.Montar(
                competenciaId, mes, lancamento, colaborador, cargo.Id, tabela, cartaoDe.GetValueOrDefault(colaboradorId),
                conciliacao, parametros, agora, dispensas.GetValueOrDefault(colaboradorId)));
        }

        avisos.AddRange(ValoresCargoNoMes.VigenciasNoMes(cargosUsados, mes).Select(DaPlanilha));

        var existentes = await db.LinhasMedicao.Where(l => l.CompetenciaId == competenciaId).ToListAsync(ct);
        var porColaborador = existentes.ToDictionary(l => l.ColaboradorId);
        foreach (var nova in conferidas.Select(c => c.Linha))
        {
            if (porColaborador.Remove(nova.ColaboradorId, out var gravada))
            {
                MontadorLinhaMedicao.CopiarValores(nova, gravada);
            }
            else
            {
                db.LinhasMedicao.Add(nova);
            }
        }

        var sumiram = porColaborador.Values.Select(l => l.Id).ToList();
        var comAjuste = await db.AjustesManuais.Where(a => sumiram.Contains(a.LinhaMedicaoId)).Select(a => a.LinhaMedicaoId).Distinct().ToListAsync(ct);
        db.LinhasMedicao.RemoveRange(porColaborador.Values.Where(l => !comAjuste.Contains(l.Id)));
        return conferidas;
    }

    /// <summary>
    /// Atualiza no lugar os itens automáticos do IMR, um por indicador (índice único competência + indicador).
    /// Itens manuais nunca são tocados.
    /// </summary>
    private async Task GravarItensImrAsync(Guid competenciaId, IReadOnlyList<ItemImrCalculado> calculados, CancellationToken ct)
    {
        var gravados = await db.ItensImr.Where(i => i.CompetenciaId == competenciaId).ToDictionaryAsync(i => i.Indicador, ct);
        foreach (var c in calculados)
        {
            if (!gravados.TryGetValue(c.Indicador, out var item))
            {
                item = new ItemImr { CompetenciaId = competenciaId, Indicador = c.Indicador, Origem = OrigemItemImr.Automatico };
                db.ItensImr.Add(item);
            }
            else if (item.Origem == OrigemItemImr.Manual)
            {
                continue;
            }

            item.PontosPorOcorrencia = c.PontosPorOcorrencia;
            item.Ocorrencias = c.Ocorrencias;
            item.OcorrenciasPossiveis = c.OcorrenciasPossiveis;
            item.PendenciaIds = c.PendenciaIds.ToList();
        }
    }

    /// <summary>Por colaborador, as datas em que a ausência ficou com tratamento Dispensa (Q5): D5 no montador, R01/R03 nas regras.</summary>
    private static Dictionary<Guid, IReadOnlySet<DateOnly>> DispensasPorColaborador(List<Ocorrencia> ocorrencias) =>
        ocorrencias
            .Where(o => o.Tratamento == Tratamento.Dispensa)
            .GroupBy(o => o.ColaboradorId)
            .ToDictionary(g => g.Key, g => (IReadOnlySet<DateOnly>)g.Select(o => o.DataInicio).ToHashSet());

    /// <summary>Dias de ausência (v0.8) de quem tem linha com conta do ponto, pelo mesmo cartão usado na linha.</summary>
    private static IEnumerable<AusenciaDia> DiasDeAusencia(
        Guid competenciaId, List<LinhaConferida> linhas, List<CartaoConferencia> conferidos, List<Ocorrencia> ocorrencias,
        ResultadoConciliacao conciliacao)
    {
        var cartaoDe = conferidos.GroupBy(c => c.ColaboradorId).ToDictionary(g => g.Key, g => g.MinBy(c => c.Pagina)!);
        return linhas
            .Where(l => l.Conta is not null && cartaoDe.ContainsKey(l.Linha.ColaboradorId))
            .SelectMany(l => MontadorAusencias.Montar(
                competenciaId, l.Linha.ColaboradorId, l.Conta!, cartaoDe[l.Linha.ColaboradorId].Dias, ocorrencias,
                conciliacao.Coberturas))
            .ToList();
    }

    /// <summary>"Outros documentos" da competência com colaborador e data (R08, coordenação 09/12).</summary>
    private Task<List<AnexoAvulso>> AnexosAvulsosAsync(Guid competenciaId, CancellationToken ct) =>
        db.ArquivosImportados.AsNoTracking()
            .Where(a => a.CompetenciaId == competenciaId && a.Tipo == TipoArquivo.Anexo && !a.Excluido
                        && a.ColaboradorId != null && a.Data != null)
            .Select(a => new AnexoAvulso(a.Id, a.ColaboradorId!.Value, a.Data!.Value, a.TipoAnexo))
            .ToListAsync(ct);

    /// <summary>R14 "colaborador não medido": mesmo critério do PONTO_CPF_SEM_POSTO (nem confirmado nem sugerido).</summary>
    private static List<CartaoSemLinha> CartoesSemLinha(
        ResultadoLeituraPonto ponto, Dictionary<int, Colaborador> donoPorPagina, HashSet<Guid> citados) =>
        ponto.Cartoes
            .Where(c => donoPorPagina.TryGetValue(c.Pagina, out var dono) && !citados.Contains(dono.Id))
            .Select(c => new CartaoSemLinha(donoPorPagina[c.Pagina].Id, c.Pagina))
            .ToList();

    /// <summary>
    /// DiaPonto.CoberturaColaboradorId: quem o nome lido NAQUELE dia aponta ("Cob.:" → o substituto; "Sub.:" → o titular).
    /// Vem da leitura, não da conciliação: numa divergência, cada ponta continua apontando quem ela mesma citou.
    /// </summary>
    private static void MarcarOutraPonta(List<(CartaoLido Lido, CartaoPonto Entidade)> cartoes, List<CartaoConferencia> conferidos)
    {
        var dias = cartoes.SelectMany(c => c.Entidade.Dias).ToDictionary(d => d.Id);
        foreach (var cartao in conferidos)
        {
            foreach (var dia in cartao.Dias.Where(d => d.Dia is { CoberturaTipo: not null }))
            {
                if (cartao.DiaPontoPorData.TryGetValue(dia.Data, out var id) && dias.TryGetValue(id, out var diaPonto))
                {
                    diaPonto.CoberturaColaboradorId =
                        ConciliadorCoberturas.IdentificarPorNome(dia.Dia!.CoberturaNome, cartao.ColaboradorId, conferidos);
                }
            }
        }
    }

    /// <summary>Tipos de anexo que só existem para comprovar uma ausência (os outros, como TRCT, não geram aviso).</summary>
    private static readonly HashSet<TipoAnexo> TiposDeAusencia =
    [
        TipoAnexo.AtestadoMedico, TipoAnexo.AtestadoComparecimento, TipoAnexo.AtestadoAcompanhamento,
        TipoAnexo.DeclaracaoComparecimento, TipoAnexo.AtestadoObito, TipoAnexo.EmailDispensa, TipoAnexo.AcordoCompensacao,
    ];

    /// <summary>
    /// ANEXO_SEM_OCORRENCIA (docs/02 seção 5, aviso): página CONFIRMADA pela fiscalização como documento de ausência que
    /// não ficou ligada a nenhuma ocorrência. As só sugeridas não geram aviso (seriam dezenas, e ninguém decidiu ainda).
    /// </summary>
    private static List<PaginaAnexa> AnexosSemOcorrencia(List<PaginaAnexa> paginas, ResultadoVinculoAnexos ligacao) =>
        paginas
            .Where(p => p.Status == StatusVinculo.Confirmado && p.TipoAnexo is { } tipo && TiposDeAusencia.Contains(tipo))
            .Where(p => !ligacao.AnexosLigados.Contains(p.Id))
            .OrderBy(p => p.PaginaInicial)
            .ToList();

    // ------------------------------------------------------------------ planilha

    /// <summary>
    /// Recria as linhas da planilha. Uma confirmação manual volta sozinha pelo nome alternativo (nome idêntico); aqui só
    /// se devolve o autor e a data dela (D6), quando a linha nova casa com a antiga pelo nome normalizado e o colaborador.
    /// </summary>
    private async Task<List<LancamentoPlanilha>> RecriarLinhasAsync(
        Guid competenciaId, Guid arquivoId, ResultadoLeituraPlanilha lida, ResultadoVinculoPlanilha vinculos, CancellationToken ct)
    {
        var manuais = await db.LancamentosPlanilha.AsNoTracking()
            .Where(l => l.CompetenciaId == competenciaId && l.StatusVinculo == StatusVinculo.Confirmado && l.ConfirmadoPorId != null)
            .Select(l => new { l.NomeNormalizado, l.ColaboradorId, l.ConfirmadoPorId, l.ConfirmadoEm })
            .ToListAsync(ct);
        await db.LancamentosPlanilha.Where(l => l.CompetenciaId == competenciaId).ExecuteDeleteAsync(ct);

        var linhas = new List<LancamentoPlanilha>(lida.Linhas.Count);
        foreach (var (linha, vinculo) in lida.Linhas.Zip(vinculos.Vinculos))
        {
            var lancamento = NovoLancamento(linha, competenciaId, arquivoId);
            vinculo.AplicarEm(lancamento);

            if (lancamento.StatusVinculo == StatusVinculo.Confirmado &&
                manuais.FirstOrDefault(m => m.ColaboradorId == lancamento.ColaboradorId &&
                                            TextoNormalizado.NormalizarNome(m.NomeNormalizado) == lancamento.NomeNormalizado)
                    is { ConfirmadoPorId: { } por, ConfirmadoEm: { } em })
            {
                lancamento.Confirmar(lancamento.ColaboradorId!.Value, por, em);
            }

            linhas.Add(lancamento);
        }

        db.LancamentosPlanilha.AddRange(linhas);
        return linhas;
    }

    internal static LancamentoPlanilha NovoLancamento(LinhaPlanilhaLida l, Guid competenciaId, Guid arquivoId) => new()
    {
        CompetenciaId = competenciaId,
        ArquivoId = arquivoId,
        LinhaPlanilha = l.Linha,
        NomeNaPlanilha = Cortar(l.Nome, 200) ?? string.Empty,
        NomeNormalizado = Cortar(TextoNormalizado.NormalizarNome(l.Nome), 200) ?? string.Empty,
        MatriculaNaPlanilha = Cortar(l.Matricula, 40),
        CargoNaPlanilha = Cortar(l.Cargo, 100),
        PostoNaPlanilha = Cortar(l.Posto, 100),
        MesReferencia = l.MesReferencia,
        Admissao = l.Admissao,
        Demissao = l.Demissao,
        FaltaDias = l.FaltaDias,
        FaltaHoras = l.FaltaHoras,
        FaltaMinutos = l.FaltaMinutos,
        Cobertura = l.Cobertura,
        OptanteVt = l.OptanteVt,
        ValorVtDia = l.ValorVtDia,
        Observacao = Cortar(l.Observacao, 2000),
        Calculados = new ValoresPlanilhaSollo
        {
            ValorPosto = l.Calculados.ValorPosto,
            Remuneracao = l.Calculados.Remuneracao,
            DiasFaturados = l.Calculados.DiasFaturados,
            TotalPosto = l.Calculados.TotalPosto,
            ValorVaDia = l.Calculados.ValorVaDia,
            DiasVa = l.Calculados.DiasVa,
            TotalVa = l.Calculados.TotalVa,
            DescontoVaDias = l.Calculados.DescontoVaDias,
            ValorVtGo = l.Calculados.ValorVtGo,
            DescontoVtDias = l.Calculados.DescontoVtDias,
            SalarioBruto = l.Calculados.SalarioBruto,
            DecimoTerceiro = l.Calculados.DecimoTerceiro,
            Ferias = l.Calculados.Ferias,
            AdicionalFgts = l.Calculados.AdicionalFgts,
            GrupoA = l.Calculados.GrupoA,
            TotalProvisionado = l.Calculados.TotalProvisionado,
        },
    };

    // ------------------------------------------------------------------ contagens e avisos

    private static ContagensProcessamento Contar(
        ResultadoLeituraPonto ponto, ResultadoLeituraPlanilha lida, List<LancamentoPlanilha> linhas, IReadOnlyList<ItemComDecisao> itens,
        List<Ocorrencia> ocorrencias, ResultadoConciliacao conciliacao, List<PaginaAnexa> paginasAnexas, ResultadoVinculoAnexos ligacao,
        IReadOnlySet<int> linhasAnotadas)
    {
        var dias = ponto.Cartoes.SelectMany(c => c.Dias).ToList();
        var status = itens.Select(DecisoesPaginas.StatusFinal).ToList();
        return new ContagensProcessamento
        {
            ColaboradoresPlanilha = lida.Linhas.Count,
            CartoesLidos = ponto.Cartoes.Count,
            DiasLidos = dias.Count,
            Ocorrencias = ocorrencias.Count,
            Coberturas = conciliacao.Coberturas.Count, // etapa 3a: coberturas conciliadas (antes, dias com Cob./Sub.)
            // Páginas anexas (itens) ligadas a alguma ocorrência / com dono (confirmado ou sugerido) e sem ligação.
            AnexosVinculados = ligacao.AnexosLigados.Count,
            AnexosSemVinculo = paginasAnexas.Count(p =>
                p.Status is StatusVinculo.Confirmado or StatusVinculo.Sugerido && !ligacao.AnexosLigados.Contains(p.Id)),
            PaginasPdf = ponto.TotalPaginas,
            LinhasPlanilhaConfirmadas = linhas.Count(l => l.StatusVinculo == StatusVinculo.Confirmado),
            LinhasPlanilhaPendentes = ObservacaoOficio.NomesPendentes(linhas.Select(l => (l.StatusVinculo, l.LinhaPlanilha)), linhasAnotadas),
            PaginasAnexasConfirmadas = status.Count(s => s == StatusVinculo.Confirmado),
            PaginasAnexasPendentes = status.Count(s => s is StatusVinculo.Sugerido or StatusVinculo.SemSugestao),
            CartoesSemAssinatura = ponto.CartoesSemAssinatura,
        };
    }

    private static ErroImportacao DoPonto(AvisoPonto a) => new()
    {
        Arquivo = ArquivoErroImportacao.Ponto,
        Local = a.Pagina is { } p ? $"Ponto pág. {p}" : "Ponto",
        Codigo = a.Codigo,
        Mensagem = a.Mensagem,
    };

    private static ErroImportacao DaPlanilha(AvisoPlanilha a) => new()
    {
        Arquivo = ArquivoErroImportacao.Planilha,
        Local = (a.Linha, a.Coluna) switch
        {
            ({ } linha, { } coluna) => $"Planilha linha {linha}, coluna {coluna}",
            ({ } linha, null) => $"Planilha linha {linha}",
            (null, { } coluna) => $"Planilha, coluna {coluna}",
            _ => "Planilha",
        },
        Codigo = a.Codigo,
        Mensagem = a.Mensagem,
    };

    private long Duracao(long inicio) => (long)tempo.GetElapsedTime(inicio).TotalMilliseconds;

    private static string Data(DateOnly data, string formato) => data.ToString(formato, CultureInfo.InvariantCulture);

    private static string? Cortar(string? texto, int maximo) =>
        texto is null ? null : texto.Length <= maximo ? texto : texto[..maximo];

    private static JsonSerializerOptions CriarOpcoesJson()
    {
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opcoes.Converters.Add(new JsonStringEnumConverter());
        return opcoes;
    }
}
