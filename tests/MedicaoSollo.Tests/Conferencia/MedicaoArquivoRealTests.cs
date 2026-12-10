using System.Diagnostics;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Imr;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;
using MedicaoSollo.Infrastructure.Seed;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// Agosto REAL (dados-locais/, fora do Git), aprovado nas condições da D8 em 07/12: tudo em memória, nada no banco de
/// dev, nada no Git, e a saída só com CONTAGENS (por regra, por código de aviso, linhas fora do cálculo). Nenhum nome,
/// CPF ou valor individual. Os passos são os do processador: cadastro pelo CPF do cartão, vínculo da planilha,
/// conferência do ponto, coberturas e linhas da medição, com os cargos e parâmetros do seed.
/// Roda duas vezes: só com os vínculos confirmados sozinhos, e simulando que a fiscalização confirmou a 1ª sugestão.
/// </summary>
public sealed class MedicaoArquivoRealTests(ITestOutputHelper saida)
{
    [FactSkipSemDadosLocais(DadosLocais.PontoAgosto, DadosLocais.PlanilhaAgosto)]
    public void Medicao_real_de_agosto_em_memoria() =>
        Rodar(MesCompetencia.De(2026, 8), DadosLocais.PontoAgosto, DadosLocais.PlanilhaAgosto);

    /// <summary>Novembro real (D31), nas mesmas condições: em memória e só contagens.</summary>
    [FactSkipSemDadosLocais(DadosLocais.PontoNovembro, DadosLocais.PlanilhaNovembro)]
    public void Medicao_real_de_novembro_em_memoria() =>
        Rodar(MesCompetencia.De(2026, 11), DadosLocais.PontoNovembro, DadosLocais.PlanilhaNovembro);

    private void Rodar(MesCompetencia mes, string arquivoPonto, string arquivoPlanilha)
    {
        saida.WriteLine($"Competência {mes}");
        ResultadoLeituraPonto ponto;
        using (var pdf = File.OpenRead(DadosLocais.Caminho(arquivoPonto)))
        {
            ponto = InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(pdf));
        }

        ResultadoLeituraPlanilha planilha;
        using (var xlsx = File.OpenRead(DadosLocais.Caminho(arquivoPlanilha)))
        {
            planilha = LeitorPlanilha.Ler(xlsx, mes);
        }

        saida.WriteLine($"Ponto: {ponto.Cartoes.Count} cartões, {ponto.PaginasNaoCartao.Count} páginas anexas; avisos de leitura: " +
                        $"{Contagem(ponto.Avisos.Select(a => a.Codigo))}");

        // Cargos e parâmetros do seed (D15: valores vigentes a partir de 08/2026).
        var contratoId = Guid.NewGuid();
        var seed = DadosSeed.Cargos;
        var cargos = seed.Select(d =>
        {
            var cargo = new Cargo(contratoId, d.Nome, d.Aliases, d.Requisitos);
            cargo.DefinirNovaVigencia(d.ValorPosto, d.Remuneracao, d.VaDia, DadosSeed.InicioVigenciaValores);
            return cargo;
        }).ToList();
        var parametros = DadosSeed.ParametrosPadrao(cargos.Zip(seed).Where(x => x.Second.SemCoberturaNasFerias).Select(x => x.First.Id));

        var cronometro = Stopwatch.StartNew();

        // Cadastro pelo CPF do cartão (como AtualizarCadastroAsync), só em memória.
        var donoPorPagina = new Dictionary<int, Colaborador>();
        foreach (var grupo in ponto.Cartoes.Where(c => c.Cpf is not null && !string.IsNullOrWhiteSpace(c.Nome)).GroupBy(c => c.Cpf!))
        {
            var primeiro = grupo.MinBy(c => c.Pagina)!;
            var colaborador = new Colaborador(contratoId, grupo.Key, primeiro.Nome!, primeiro.Admissao);
            if (!string.IsNullOrWhiteSpace(primeiro.Matricula))
            {
                colaborador.RegistrarMatricula(primeiro.Matricula);
            }

            foreach (var c in grupo)
            {
                donoPorPagina[c.Pagina] = colaborador;
            }
        }

        var colaboradores = donoPorPagina.Values.DistinctBy(c => c.Id).ToList();
        var vinculos = VinculadorPlanilha.Vincular(
            planilha.Linhas,
            colaboradores.Select(c => new CandidatoColaborador(c.Id, c.Nome, c.Cpf, c.Matriculas, c.NomesAlternativos)).ToList(),
            cargos);
        var competenciaId = Guid.NewGuid();
        var lancamentos = planilha.Linhas.Zip(vinculos.Vinculos).Select(x =>
        {
            var lancamento = ProcessadorCompetencia.NovoLancamento(x.First, competenciaId, Guid.Empty);
            x.Second.AplicarEm(lancamento);
            return lancamento;
        }).ToList();

        // Conferência do ponto e coberturas (como o Conferir do processador).
        var citados = vinculos.Vinculos
            .SelectMany(v => v.Sugestoes.Select(s => (Guid?)s.ColaboradorId).Append(v.ColaboradorId))
            .OfType<Guid>().ToHashSet();
        var daPlanilha = ponto.Cartoes.Where(c => donoPorPagina.TryGetValue(c.Pagina, out var d) && citados.Contains(d.Id)).ToList();
        var calendario = CalendarioCompetencia.Montar(mes, daPlanilha.Count > 0 ? daPlanilha : ponto.Cartoes, parametros.FeriadosExtras);
        var conferidos = ponto.Cartoes
            .Where(c => donoPorPagina.ContainsKey(c.Pagina))
            .Select(c =>
            {
                var dono = donoPorPagina[c.Pagina];
                return new CartaoConferencia(c.Pagina, dono.Id, [dono.Nome, .. dono.NomesAlternativos], citados.Contains(dono.Id),
                    AvaliadorDias.Avaliar(c, calendario, parametros.MeioPeriodoSemBatidaEhAusencia), new Dictionary<DateOnly, Guid>());
            })
            .ToList();
        var conciliacao = ConciliadorCoberturas.Conciliar(competenciaId, conferidos);

        // Ocorrências e páginas anexas, como o processador. Em memória ninguém confirmou página: todas ficam sugeridas
        // (ou sem dono), então nenhum documento comprova e as R08 mostram o pior caso, antes da T03.
        var paginasAnexas = DecisoesPaginas.Aplicar(
                VinculadorPaginas.Sugerir(
                    ponto.PaginasNaoCartao,
                    ponto.Cartoes.Where(c => donoPorPagina.ContainsKey(c.Pagina)).Select(c => new CartaoComDono(c.Pagina, donoPorPagina[c.Pagina].Id)).ToList(),
                    colaboradores.Select(c => new CandidatoColaborador(c.Id, c.Nome, c.Cpf, c.Matriculas, c.NomesAlternativos)).ToList()).Itens,
                new Dictionary<int, DecisaoPaginaAnexa>())
            .Select(i => i.Criar(competenciaId, Guid.Empty))
            .ToList();
        var ocorrencias = conferidos
            .SelectMany(c => GeradorOcorrencias.Gerar(competenciaId, c.ColaboradorId, c.Pagina, c.Dias, new Dictionary<DateOnly, Guid>()))
            .ToList();
        ConciliadorCoberturas.AplicarNasOcorrencias(ocorrencias, conciliacao);
        var lidas = ponto.PaginasNaoCartao.ToDictionary(p => p.Pagina);
        DatasLidasPaginas.Preencher(paginasAnexas, lidas, mes.Ano, mes.Mes);
        var candidatos = paginasAnexas.Select(p => AnexoCandidato.De(p, lidas)).OfType<AnexoCandidato>().ToList();

        // 3c-B: a ligação de antes (sem as datas lidas) × a de agora, nas mesmas ocorrências. Em memória nada foi
        // confirmado, então o Ligar só mexe no PaginaAnexaId: dá para zerar e ligar de novo.
        VinculadorAnexos.Ligar(ocorrencias, candidatos.Select(c => c with { DatasLidas = null }).ToList());
        var antes = ocorrencias.ToDictionary(o => o, o => o.PaginaAnexaId);
        ocorrencias.ForEach(o => o.PaginaAnexaId = null);
        VinculadorAnexos.Ligar(ocorrencias, candidatos);
        var comDataNoMes = ponto.PaginasNaoCartao.Count(p => DatasLidasPaginas.DoMes(p.DatasCompletasNaPagina, mes.Ano, mes.Mes).Count > 0);
        var diasMudaram = ocorrencias.Count(o => o.PaginaAnexaId != antes[o]);
        var paginasMudaram = candidatos.Count(c =>
            !ocorrencias.Where(o => o.PaginaAnexaId == c.Id).Select(o => o.DataInicio).ToHashSet()
                .SetEquals(ocorrencias.Where(o => antes[o] == c.Id).Select(o => o.DataInicio)));
        saida.WriteLine($"Datas lidas (3c-B): {ponto.PaginasNaoCartao.Count(p => p.TemTexto)} de {ponto.PaginasNaoCartao.Count} páginas com texto; " +
                        $"{comDataNoMes} com data dd/mm/aaaa do mês; {ponto.PaginasNaoCartao.Count(p => p.DatasCompletasNaPagina.Count > 0)} com alguma data completa; " +
                        $"itens com datasLidas: {paginasAnexas.Count(p => p.DatasLidas.Count > 0)} de {paginasAnexas.Count}");
        saida.WriteLine($"  Ligação pelas datas lidas: {paginasMudaram} páginas mudaram de dia ({diasMudaram} dias de ocorrência com outra página); " +
                        $"páginas ligadas antes {antes.Values.OfType<Guid>().Distinct().Count()}, agora {ocorrencias.Select(o => o.PaginaAnexaId).OfType<Guid>().Distinct().Count()}");
        // 3c-C, B3: título (do catálogo) e tipo detectados, e quantos dias mudam de página com o desempate pelo tipo.
        TitulosPagina.Preencher(paginasAnexas, lidas);
        var comTipo = paginasAnexas.Select(p => AnexoCandidato.De(p, lidas)).OfType<AnexoCandidato>().ToList();
        var semDesempate = ocorrencias.ToDictionary(o => o, o => o.PaginaAnexaId); // a ligação acima foi sem o tipo detectado
        ocorrencias.ForEach(o => o.PaginaAnexaId = null);
        VinculadorAnexos.Ligar(ocorrencias, comTipo);
        saida.WriteLine($"Títulos (3c-C, B3): {paginasAnexas.Count(p => p.TituloDetectado is not null)} de {paginasAnexas.Count} itens com título; " +
                        $"por título: {Contagem(paginasAnexas.Select(p => p.TituloDetectado ?? "(sem título)"))}");
        saida.WriteLine($"  tipo detectado: {Contagem(paginasAnexas.Select(p => p.TipoDetectado?.ToString() ?? "(nenhum)"))}");
        saida.WriteLine($"  desempate pelo tipo: {ocorrencias.Count(o => o.PaginaAnexaId != semDesempate[o])} dias de ocorrência com outra página");
        var anexos = paginasAnexas.ToDictionary(p => p.Id, p => new AnexoResumo(p.PaginaInicial, p.Status == StatusVinculo.Confirmado, p.ColaboradorId, p.TipoAnexo));
        cronometro.Stop();

        saida.WriteLine($"Leitura + conferência em memória: {cronometro.ElapsedMilliseconds} ms (sem o cálculo das linhas)");
        saida.WriteLine($"Linhas da planilha: {lancamentos.Count} ({string.Join("; ", lancamentos.GroupBy(l => l.StatusVinculo).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))})");
        saida.WriteLine($"Avisos do vínculo: {Contagem(vinculos.Avisos.Select(a => a.Codigo))}");

        var soConfirmados = Calcular("Só os vínculos confirmados sozinhos", lancamentos);

        // Simulação: a fiscalização confirma a 1ª sugestão de cada linha (sem repetir colaborador).
        var usados = lancamentos.Where(l => l.StatusVinculo == StatusVinculo.Confirmado).Select(l => l.ColaboradorId!.Value).ToHashSet();
        foreach (var l in lancamentos.Where(l => l.StatusVinculo == StatusVinculo.Sugerido && l.ColaboradorId is { } id && usados.Add(id)))
        {
            l.Confirmar(l.ColaboradorId!.Value, Guid.Empty, DateTimeOffset.UnixEpoch);
        }

        var comSugestoes = Calcular("Confirmando a 1ª sugestão", lancamentos);

        soConfirmados.ShouldBeGreaterThan(0);
        comSugestoes.ShouldBeGreaterThanOrEqualTo(soConfirmados);
        cronometro.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));

        int Calcular(string titulo, List<LancamentoPlanilha> todas)
        {
            var cartaoDe = conferidos.GroupBy(c => c.ColaboradorId).ToDictionary(g => g.Key, g => g.MinBy(c => c.Pagina)!);
            var porId = colaboradores.ToDictionary(c => c.Id);
            var linhas = new List<LinhaConferida>();
            var avisos = new List<string>();
            int semVinculo = 0, cargoDesconhecido = 0, semCartao = 0;
            var cargosUsados = new List<Cargo>();

            foreach (var lancamento in todas)
            {
                if (lancamento.StatusVinculo != StatusVinculo.Confirmado)
                {
                    semVinculo++;
                    continue;
                }

                var cargo = cargos.FirstOrDefault(c => c.Corresponde(lancamento.CargoNaPlanilha));
                if (cargo is null)
                {
                    cargoDesconhecido++;
                    continue;
                }

                if (ValoresCargoNoMes.NoMes(cargo, mes) is not { } tabela)
                {
                    avisos.Add(CodigosAvisoPlanilha.CargoSemValorVigente);
                    continue;
                }

                cargosUsados.Add(cargo);
                var cartao = cartaoDe.GetValueOrDefault(lancamento.ColaboradorId!.Value);
                if (cartao is null)
                {
                    semCartao++;
                }

                linhas.Add(MontadorLinhaMedicao.Montar(competenciaId, mes, lancamento, porId[lancamento.ColaboradorId!.Value],
                    cargo.Id, tabela, cartao, conciliacao, parametros, DateTimeOffset.UnixEpoch));
            }

            avisos.AddRange(ValoresCargoNoMes.VigenciasNoMes(cargosUsados, mes).Select(a => a.Codigo));
            var dias = linhas.Select(l => l.Dias).OfType<DivergenciaDias>().ToList();

            saida.WriteLine("");
            saida.WriteLine($"== {titulo} ==");
            saida.WriteLine($"Linhas da medição calculadas: {linhas.Count}; sem cartão no PDF (dias como a planilha, R14): {semCartao}");
            saida.WriteLine($"Fora do cálculo: sem vínculo confirmado {semVinculo}; cargo desconhecido {cargoDesconhecido}; " +
                            $"cargo sem valor vigente {avisos.Count(a => a == CodigosAvisoPlanilha.CargoSemValorVigente)}");
            saida.WriteLine($"Avisos de cargo: {Contagem(avisos)}");
            saida.WriteLine($"Dias: prevalece o ponto em {linhas.Count(l => l.Conta is not null && l.Linha.DiasPagosPonto <= l.Linha.DiasPagosMedicao)} linhas; " +
                            $"fica a planilha (ponto pagaria mais) em {linhas.Count(l => l.Conta is not null && l.Linha.DiasPagosPonto > l.Linha.DiasPagosMedicao)}");
            saida.WriteLine($"R09 faturado a mais (P): {dias.Count(d => d.FaturadoAMais)} linhas, {dias.Where(d => d.FaturadoAMais).Sum(d => d.Diferenca)} dias; " +
                            $"faturado abaixo do ponto (A): {dias.Count(d => !d.FaturadoAMais)} linhas, {-dias.Where(d => !d.FaturadoAMais).Sum(d => d.Diferenca)} dias");
            saida.WriteLine($"R09 proposta: tira cobertura em {dias.Count(d => d.CoberturaProposta < d.CoberturaSollo)} linhas; " +
                            $"sobe a falta em {dias.Count(d => d.FaltaProposta > d.FaltaSollo)}");
            saida.WriteLine($"R01 (dias de ausência sem cobertura no vínculo): {linhas.Sum(l => l.Conta?.AusenciasSemCobertura.Count ?? 0)} dias em " +
                            $"{linhas.Count(l => l.Conta?.AusenciasSemCobertura.Count > 0)} linhas");
            saida.WriteLine($"R19 (a) cálculo da planilha: {Contagem(linhas.SelectMany(l => l.Calculo).Select(d => d.Campo.ToString()))}");
            saida.WriteLine($"R19 (b) fora da tabela do cargo: {Contagem(linhas.SelectMany(l => l.ValoresCargo).Select(d => d.Campo.ToString()))}");
            saida.WriteLine($"Linhas com glosa: {linhas.Count(l => l.Linha.Glosa > 0)}; com VA abaixo do lançado: " +
                            $"{linhas.Count(l => l.Linha.VaDias < (todas.First(t => t.LinhaPlanilha == l.Linha.LinhaPlanilha).Calculados.DiasVa ?? 0))}");

            // Passo 5: pendências e avisos por regra (sem dispensas: exigem e-mail confirmado pela fiscalização).
            var semLinha = conferidos.Where(c => !c.TemLinhaNaPlanilha).Select(c => new CartaoSemLinha(c.ColaboradorId, c.Pagina)).ToList();
            var medidos = linhas.Select(l => l.Linha.ColaboradorId).ToHashSet();
            var desligamentos = todas
                .Where(l => l.StatusVinculo == StatusVinculo.Confirmado && medidos.Contains(l.ColaboradorId!.Value)
                            && l.Demissao is { } d && d >= mes.PrimeiroDia && d <= mes.UltimoDia)
                .Select(l => new Desligamento(l.ColaboradorId!.Value, l.LinhaPlanilha, l.Demissao!.Value))
                .ToList();
            var geradas = GeradorPendencias.Gerar(new EntradaRegras(
                mes, linhas, conciliacao.Achados, new Dictionary<Guid, IReadOnlySet<DateOnly>>(), semLinha,
                ocorrencias, anexos, desligamentos, new HashSet<Guid>(),
                ponto.Cartoes.Where(c => donoPorPagina.ContainsKey(c.Pagina)).Select(c => new CartaoRegras(donoPorPagina[c.Pagina].Id, c)).ToList(),
                todas.Where(l => l.StatusVinculo == StatusVinculo.Confirmado).ToList(),
                cargos,
                conciliacao.Coberturas,
                colaboradores.ToDictionary(c => c.Id, c => c.Qualificacoes.Escolaridade),
                colaboradores.Where(c => c.CargoAtualId is not null).ToDictionary(c => c.Id, c => c.CargoAtualId!.Value),
                LimiteJornadaContinuaMinutos: parametros.LimiteJornadaContinuaMinutos,
                ToleranciaJornadaContinuaMinutos: parametros.ToleranciaJornadaContinuaMinutos));
            saida.WriteLine($"R12: {geradas.Count(g => g.Regra == RegraId.R12)} dias, {geradas.Count(g => g.Advertencia)} com advertência; " +
                            $"R07 (escolaridade presumida pelo cargo do substituto): {geradas.Count(g => g.Regra == RegraId.R07)} substitutos");
            // Diagnóstico da R11 (só faixas, nenhum valor individual): o saldo do 1º cartão de quem tem R11.
            var comR11 = geradas.Where(g => g.Regra == RegraId.R11).Select(g => g.ColaboradorId).ToHashSet();
            var saldos = ponto.Cartoes.Where(c => donoPorPagina.ContainsKey(c.Pagina) && comR11.Contains(donoPorPagina[c.Pagina].Id))
                .GroupBy(c => donoPorPagina[c.Pagina].Id).Select(g => g.OrderBy(c => c.Pagina).First().Rodape.SaldoMesMinutos!.Value).ToList();
            saida.WriteLine($"R11 por faixa do saldo: até 10 min {saldos.Count(s => Math.Abs(s) <= 10)}; 11 a 60 min " +
                            $"{saldos.Count(s => Math.Abs(s) is > 10 and <= 60)}; mais de 60 min {saldos.Count(s => Math.Abs(s) > 60)}; " +
                            $"positivos {saldos.Count(s => s > 0)}, negativos {saldos.Count(s => s < 0)}");
            var r12 = geradas.Where(g => g.Regra == RegraId.R12).ToList();
            saida.WriteLine($"R12 por colaborador: {r12.Select(g => g.ColaboradorId).Distinct().Count()} colaboradores; " +
                            $"com 5 ou mais dias: {r12.GroupBy(g => g.ColaboradorId).Count(g => g.Count() >= 5)}");
            var r08 = geradas.Where(g => g.Regra == RegraId.R08).ToList();
            saida.WriteLine($"R08: {r08.Count} períodos, {r08.Count(g => g.Texto.Contains("sugestão de página"))} com página sugerida " +
                            $"(comprovam quando a fiscalização confirmar); demissões no mês: {desligamentos.Count}");
            saida.WriteLine($"Pendências (P) por regra: {Contagem(geradas.Where(g => g.Severidade == Severidade.Pendencia).Select(Rotulo))}");
            saida.WriteLine($"Avisos (A) por regra: {Contagem(geradas.Where(g => g.Severidade == Severidade.Aviso).Select(Rotulo))}");
            saida.WriteLine($"Colaboradores com alguma pendência (P): {geradas.Where(g => g.Severidade == Severidade.Pendencia).Select(g => g.ColaboradorId).Distinct().Count()}");

            // Passo 6: IMR automático (todas as pendências como Aberta). Só pontos, faixa e percentual; nenhum valor em R$.
            var paraImr = geradas.Select(g => new PendenciaImr(Guid.NewGuid(), g.Regra, g.Severidade, StatusPendencia.Aberta, g.ColaboradorId)).ToList();
            var itensImr = CalculadoraImr.ItensAutomaticos(paraImr, parametros.ImrPontos);
            var imr = CalculadoraImr.Calcular(itensImr, parametros.ImrFaixas, 0m);
            saida.WriteLine($"IMR: {string.Join("; ", itensImr.Select(i => $"{i.Indicador} {i.Ocorrencias} × {i.PontosPorOcorrencia} = {i.Subtotal}"))}; " +
                            $"total {imr.PontosTotal} pts, faixa {imr.Faixa}, desconto {imr.DescontoPercentual}%; " +
                            $"possíveis (Q30, fora da faixa) {imr.PontosPossiveis} pts");

            // Etapa 3c, passo 6 (v0.8): R12 ampliada e R30, natureza e ausências por dia. Só contagens e frases fixas.
            saida.WriteLine($"R12 (v0.8, trecho contínuo > {parametros.LimiteJornadaContinuaMinutos} min + tolerância " +
                            $"{parametros.ToleranciaJornadaContinuaMinutos} min, Q34): " +
                            $"{geradas.Count(g => g.Regra == RegraId.R12)} dias; R30 (aviso, registro inconsistente): " +
                            $"{geradas.Count(g => g.Regra == RegraId.R30)} dias");
            // Q34 (coordenação, 09/12): a divisão dos dias da R12, para decidir tolerância × intervalo pré-assinalado.
            // O dia de cada R12 é o mesmo que a regra leu: por colaborador, o 1º cartão (pela página) que traz a data com batidas.
            var diaDoCartao = ponto.Cartoes
                .Where(c => donoPorPagina.ContainsKey(c.Pagina))
                .OrderBy(c => c.Pagina)
                .SelectMany(c => c.Dias.Where(d => d.Batidas.Count > 0).Select(d => (Colaborador: donoPorPagina[c.Pagina].Id, Dia: d)))
                .DistinctBy(x => (x.Colaborador, x.Dia.Data))
                .ToDictionary(x => (x.Colaborador, x.Dia.Data), x => x.Dia);
            var limite = parametros.LimiteJornadaContinuaMinutos;
            var r12Dias = geradas.Where(g => g.Regra == RegraId.R12)
                .Select(g => diaDoCartao[(g.ColaboradorId!.Value, g.Datas[0])])
                .Select(d => (
                    Tipo: d.Batidas.Count switch { 2 => "2 batidas", >= 4 => "4 ou mais batidas", var n => $"{n} batidas" },
                    Excesso: AnaliseBatidas.TrechosAcimaDoLimite(d.Batidas, limite).Max(t => t.Minutos) - limite))
                .ToList();
            static string Faixa(int excesso) => excesso switch
            {
                <= 15 => "a) até 15 min",
                <= 30 => "b) de 16 a 30 min",
                <= 60 => "c) de 31 a 60 min",
                _ => "d) mais de 60 min",
            };
            saida.WriteLine($"R12 por tipo (Q34): {Contagem(r12Dias.Select(x => x.Tipo))}");
            saida.WriteLine($"R12 por excesso sobre {AnaliseBatidas.Duracao(limite)} (Q34): {Contagem(r12Dias.Select(x => Faixa(x.Excesso)))}");
            foreach (var tipo in r12Dias.GroupBy(x => x.Tipo).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                saida.WriteLine($"  {tipo.Key}: {Contagem(tipo.Select(x => Faixa(x.Excesso)))}");
            }

            // Q33: R02 só em dia que conta como ausência.
            var r02 = geradas.Where(g => g.Regra == RegraId.R02).ToList();
            var abonosDeHoras = ocorrencias.Count(o => o.DocumentoExigido == TipoAnexo.EmailDispensa && !o.ContaComoAusencia
                                                       && medidos.Contains(o.ColaboradorId));
            saida.WriteLine($"R02 (Q33): {r02.Count} períodos, {r02.Sum(g => g.Datas.Count)} dias; abonos em dia com batidas " +
                            $"(fora da R02): {abonosDeHoras} dias");

            saida.WriteLine($"Pendências (P) por natureza:{Contagem(geradas.Where(g => g.Severidade == Severidade.Pendencia).Select(g => g.Natureza.ToString()))}");
            saida.WriteLine($"Avisos (A) por natureza: {Contagem(geradas.Where(g => g.Severidade == Severidade.Aviso).Select(g => g.Natureza.ToString()))}");

            var comConta = linhas.Where(l => l.Conta is not null).ToList();
            var diasAusencia = comConta
                .SelectMany(l => MontadorAusencias.Montar(competenciaId, l.Linha.ColaboradorId, l.Conta!,
                    cartaoDe[l.Linha.ColaboradorId].Dias, ocorrencias, conciliacao.Coberturas))
                .ToList();
            var ausentes = diasAusencia.Count(d => d.Isencao != IsencaoAusencia.MeioPeriodo && d.Tratamento != Tratamento.Compensacao);
            ausentes.ShouldBe(comConta.Sum(l => l.Conta!.Faltas + l.Conta.AusenciasIsentas.Count), "dias ausentes = L + isentos");

            var dispensaGeraGlosa = !(MesCompetencia.TryParse(parametros.VigenciaGlosaDispensa, out var vigencia) && mes < vigencia);
            var avaliadas = ResultadoAusencias.AvaliarDias(
                diasAusencia,
                conciliacao.Coberturas.ToDictionary(c => c.Id),
                ocorrencias,
                SituacaoDocumentos.Calcular(ocorrencias, paginasAnexas),
                geradas.Where(g => g.ColaboradorId is not null)
                    .Select(g => new PendenciaDoDia(Guid.NewGuid(), g.ColaboradorId!.Value, g.Regra, StatusPendencia.Aberta, g.Datas)),
                dispensaGeraGlosa);
            saida.WriteLine($"Ausências por dia: {avaliadas.Count} dias de {avaliadas.Select(a => a.Dia.ColaboradorId).Distinct().Count()} titulares " +
                            $"(ausentes {ausentes}; meio período {diasAusencia.Count(d => d.Isencao == IsencaoAusencia.MeioPeriodo)}; " +
                            $"compensação {diasAusencia.Count(d => d.Tratamento == Tratamento.Compensacao)})");
            saida.WriteLine($"Ausências por resultado: {Contagem(avaliadas.Select(a => a.Avaliacao.Resultado.ToString()))}");
            saida.WriteLine($"Ausências por origem: {Contagem(avaliadas.Select(a => a.Dia.Origem.ToString()))}; " +
                            $"isentas: {Contagem(avaliadas.Where(a => a.Dia.Isencao is not null).Select(a => a.Dia.Isencao!.Value.ToString()))}");
            saida.WriteLine("Ausências por explicação:");
            foreach (var grupo in avaliadas.GroupBy(a => (a.Avaliacao.Resultado, a.Avaliacao.Explicacao))
                         .OrderBy(g => g.Key.Resultado).ThenByDescending(g => g.Count()))
            {
                saida.WriteLine($"  {grupo.Key.Resultado} {grupo.Count()}: {grupo.Key.Explicacao}");
            }

            // 3c-C (10/12): cobertura.cartao nos dias de ausência com "Cob.:" no titular, pela MESMA função do
            // GET /ausencias e do GET /colaboradores/{id} (ConsultasAusencias.CartaoDoDia). Só contagens e um exemplo por página.
            var cartoesSub = conferidos
                .Select(c => new ConsultasAusencias.CartaoComDias(c.ColaboradorId, Guid.Empty, c.Pagina, c.Dias.Select(d => d.Data).ToList()))
                .ToLookup(c => c.ColaboradorId);
            var coberturaPorId = conciliacao.Coberturas.ToDictionary(c => c.Id);
            var comCob = diasAusencia
                .Where(d => d.CoberturaId is { } cid && coberturaPorId.ContainsKey(cid)
                            && conferidos.Any(c => c.ColaboradorId == d.ColaboradorId
                                                   && c.Dias.Any(x => x.Data == d.Data && x.Dia?.CoberturaTipo == TipoCoberturaPonto.Cob)))
                .Select(d =>
                {
                    var cobertura = coberturaPorId[d.CoberturaId!.Value];
                    return (Dia: d, Cobertura: cobertura, Cartao: ConsultasAusencias.CartaoDoDia(cartoesSub, cobertura.SubstitutoId, d.Data));
                })
                .ToList();
            saida.WriteLine($"cobertura.cartao (3c-C) nos dias de ausência com Cob. no titular: {comCob.Count} dias; " +
                            $"preenchido {comCob.Count(x => x.Cartao is not null)}; nulo {comCob.Count(x => x.Cartao is null)} " +
                            $"(sem substituto identificado {comCob.Count(x => x.Cobertura.SubstitutoId is null)}); " +
                            $"por motivo: {Contagem(comCob.Select(x => $"{x.Dia.Motivo?.ToString() ?? "sem motivo"} {(x.Cartao is null ? "nulo" : "preenchido")}"))}");
            var exemplo = comCob.FirstOrDefault(x => x.Dia.Motivo == TipoOcorrencia.AtestadoMedico && x.Cartao is not null);
            if (exemplo.Dia is not null)
            {
                saida.WriteLine($"  exemplo (atestado médico): titular na pág. {cartaoDe[exemplo.Dia.ColaboradorId].Pagina}, dia {exemplo.Dia.Data:dd/MM}; " +
                                $"cobertura.cartao = pág. {exemplo.Cartao!.PaginaPdf}");
            }

            return linhas.Count;

            static string Rotulo(PendenciaGerada g) => g.Variante is null ? g.Regra.ToString() : $"{g.Regra}:{g.Variante}";
        }
    }

    private static string Contagem(IEnumerable<string> codigos)
    {
        var grupos = codigos.GroupBy(c => c).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}").ToList();
        return grupos.Count == 0 ? "nenhum" : string.Join("; ", grupos);
    }
}
