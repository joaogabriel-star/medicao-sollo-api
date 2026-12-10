using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;
using MedicaoSollo.Infrastructure.Seed;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// Bloco 3c-C, B1 (10/12): medição dos "Cob.:"/"Sub.:" de novembro REAL (dados-locais/, fora do Git), antes de mexer na
/// conciliação. Em memória e só CONTAGENS: nenhum nome (nem o lido, nem o do cartão), CPF ou página.
/// "Liga a um colaborador" = o nome lido acha UMA pessoa conhecida (dono de cartão ou linha da planilha) com semelhança
/// ≥ 0,88 e sem empate, como o Conferidor; "tem cartão" = essa pessoa tem cartão no PDF (é o que a conciliação usa hoje).
/// "Parece cortado" = o nome lido, compactado, é começo de um nome conhecido mais comprido.
/// </summary>
public sealed class CoberturasArquivoRealTests(ITestOutputHelper saida)
{
    private sealed record Pessoa(int Chave, List<string> Nomes, bool TemCartao);

    [FactSkipSemDadosLocais(DadosLocais.PontoNovembro, DadosLocais.PlanilhaNovembro)]
    public void Coberturas_de_novembro_real_so_contagens()
    {
        var mes = MesCompetencia.De(2026, 11);
        ResultadoLeituraPonto ponto;
        using (var pdf = File.OpenRead(DadosLocais.Caminho(DadosLocais.PontoNovembro)))
        {
            ponto = InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(pdf));
        }

        ResultadoLeituraPlanilha planilha;
        using (var xlsx = File.OpenRead(DadosLocais.Caminho(DadosLocais.PlanilhaNovembro)))
        {
            planilha = LeitorPlanilha.Ler(xlsx, mes);
        }

        // Cadastro pelo CPF do cartão e vínculo da planilha, como em MedicaoArquivoRealTests.
        var contratoId = Guid.NewGuid();
        var seed = DadosSeed.Cargos;
        var cargos = seed.Select(d =>
        {
            var cargo = new Cargo(contratoId, d.Nome, d.Aliases, d.Requisitos);
            cargo.DefinirNovaVigencia(d.ValorPosto, d.Remuneracao, d.VaDia, DadosSeed.InicioVigenciaValores);
            return cargo;
        }).ToList();
        var parametros = DadosSeed.ParametrosPadrao(cargos.Zip(seed).Where(x => x.Second.SemCoberturaNasFerias).Select(x => x.First.Id));

        var donoPorPagina = new Dictionary<int, Colaborador>();
        foreach (var grupo in ponto.Cartoes.Where(c => c.Cpf is not null && !string.IsNullOrWhiteSpace(c.Nome)).GroupBy(c => c.Cpf!))
        {
            var primeiro = grupo.MinBy(c => c.Pagina)!;
            var colaborador = new Colaborador(contratoId, grupo.Key, primeiro.Nome!, primeiro.Admissao);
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

        // Pessoas conhecidas: cada dono de cartão (nomes dos cartões + nome da linha ligada a ele) e cada linha da planilha
        // sem colaborador (só o nome da linha). A chave é interna e nunca sai na tela.
        var pessoas = new List<Pessoa>();
        var pessoaDoColaborador = new Dictionary<Guid, Pessoa>();
        foreach (var grupo in ponto.Cartoes.Where(c => donoPorPagina.ContainsKey(c.Pagina)).GroupBy(c => donoPorPagina[c.Pagina].Id))
        {
            var pessoa = new Pessoa(pessoas.Count, grupo.Select(c => c.Nome!).Distinct().ToList(), true);
            pessoas.Add(pessoa);
            pessoaDoColaborador[grupo.Key] = pessoa;
        }

        foreach (var (linha, lancamento) in planilha.Linhas.Zip(lancamentos))
        {
            if (lancamento.ColaboradorId is { } id && pessoaDoColaborador.TryGetValue(id, out var dono))
            {
                dono.Nomes.Add(linha.Nome);
            }
            else if (!string.IsNullOrWhiteSpace(linha.Nome))
            {
                pessoas.Add(new Pessoa(pessoas.Count, [linha.Nome], false));
            }
        }

        var nomesCompactos = pessoas.SelectMany(p => p.Nomes).Select(SemelhancaNome.Compactar).Where(n => n.Length > 0).ToHashSet();

        // Dias úteis pelo mesmo calendário do processador.
        var citados = lancamentos.Select(l => l.ColaboradorId).OfType<Guid>().ToHashSet();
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

        var registros = conferidos
            .SelectMany(c => c.Dias.Where(d => d.Dia?.CoberturaTipo is not null).Select(d => (Cartao: c, Dia: d)))
            .ToList();

        saida.WriteLine($"Competência {mes}: {ponto.Cartoes.Count} cartões; pessoas conhecidas {pessoas.Count} " +
                        $"({pessoas.Count(p => p.TemCartao)} com cartão, {pessoas.Count(p => !p.TemCartao)} só na planilha)");
        saida.WriteLine($"Dias com Cob./Sub. (todos): {registros.Count} ({Contagem(registros.Select(r => r.Dia.Dia!.CoberturaTipo!.Value.ToString()))})");
        var uteis = registros.Where(r => r.Dia.Util).ToList();
        saida.WriteLine($"  em dia útil (a conciliação só olha estes): {uteis.Count} ({Contagem(uteis.Select(r => r.Dia.Dia!.CoberturaTipo!.Value.ToString()))}); " +
                        $"cartões com algum: {registros.Select(r => r.Cartao.ColaboradorId).Distinct().Count()}");

        var analise = uteis.Select(r => Analisar(r.Dia.Dia!.CoberturaTipo!.Value, r.Dia.Dia!.CoberturaNome, r.Cartao.ColaboradorId)).ToList();

        saida.WriteLine("");
        saida.WriteLine("Dias úteis, por tipo (Cob = no titular, aponta quem cobriu; Sub = no substituto, aponta o titular):");
        foreach (var tipo in analise.GroupBy(a => a.Tipo).OrderBy(g => g.Key))
        {
            var lista = tipo.ToList();
            saida.WriteLine($"== {tipo.Key}: {lista.Count} dias ==");
            saida.WriteLine($"  sem nome lido: {lista.Count(a => a.SemNome)}");
            saida.WriteLine($"  ligam a um colaborador: {lista.Count(a => a.Ligado)} " +
                            $"(com cartão {lista.Count(a => a.ComCartao)}; só na planilha, sem cartão {lista.Count(a => a.Ligado && !a.ComCartao)})");
            saida.WriteLine($"  não ligam: {lista.Count(a => !a.SemNome && !a.Ligado)} " +
                            $"(nenhum ≥ 0,88 {lista.Count(a => a.Falha == "nenhum")}; empate {lista.Count(a => a.Falha == "empate")})");
            saida.WriteLine($"  hoje (só cartões) acham o cartão: {lista.Count(a => a.AchaCartaoHoje)}");
            saida.WriteLine($"  nome igual a um nome conhecido: {lista.Count(a => a.Forma == "igual")}; " +
                            $"parece cortado (começo de um nome conhecido): {lista.Count(a => a.Forma.StartsWith("cortado", StringComparison.Ordinal))} " +
                            $"(com 10+ letras {lista.Count(a => a.Forma == "cortado 10+")}, com menos {lista.Count(a => a.Forma == "cortado <10")}); " +
                            $"outro {lista.Count(a => a.Forma == "outro")}");
            saida.WriteLine($"    cortados que ligam: {lista.Count(a => a.Forma.StartsWith("cortado", StringComparison.Ordinal) && a.Ligado)}; " +
                            $"que não ligam: {lista.Count(a => a.Forma.StartsWith("cortado", StringComparison.Ordinal) && !a.Ligado)}");
            saida.WriteLine($"    'outro' com a última palavra de 1 letra (inicial): {lista.Count(a => a.Forma == "outro" && a.UltimaPalavraInicial)}; " +
                            $"'outro' que ligam (diferença de grafia): {lista.Count(a => a.Forma == "outro" && a.Ligado)}");
        }

        var tamanhos = analise.Where(a => !a.SemNome).Select(a => a.Tamanho).ToList();
        if (tamanhos.Count > 0)
        {
            var maximo = tamanhos.Max();
            saida.WriteLine("");
            saida.WriteLine($"Tamanho do nome lido (caracteres): máximo {maximo}, com esse tamanho {tamanhos.Count(t => t == maximo)}; " +
                            $"faixas: {Contagem(tamanhos.Select(t => t switch { <= 10 => "a) até 10", <= 20 => "b) 11 a 20", <= 30 => "c) 21 a 30", _ => "d) mais de 30" }))}");
        }

        // A conciliação de hoje, para comparar depois do B2 e seguintes.
        var conciliacao = ConciliadorCoberturas.Conciliar(competenciaId, conferidos);
        saida.WriteLine("");
        saida.WriteLine($"Conciliação atual: {conciliacao.Coberturas.Count} coberturas ({Contagem(conciliacao.Coberturas.Select(c => c.Status.ToString()))}); " +
                        $"efetivas {conciliacao.Coberturas.Count(c => c.Efetiva)}; Sub sem titular identificado {conciliacao.SubSemTitular}");
        saida.WriteLine($"Achados: {Contagem(conciliacao.Achados.Select(a => $"{a.Regra} {a.Motivo}"))}");

        registros.Count.ShouldBeGreaterThan(0);

        Analise Analisar(TipoCoberturaPonto tipo, string? nomeLido, Guid dono)
        {
            var compacto = SemelhancaNome.Compactar(nomeLido);
            if (compacto.Length == 0)
            {
                return new Analise(tipo, true, false, false, null, false, "vazio", false, 0);
            }

            var proprio = pessoaDoColaborador[dono];
            var notas = pessoas
                .Where(p => p != proprio)
                .Select(p => (Pessoa: p, Nota: p.Nomes.Max(n => SemelhancaNome.Calcular(nomeLido, n))))
                .Where(x => x.Nota >= SemelhancaNome.Minima)
                .OrderByDescending(x => x.Nota)
                .ToList();
            var unico = notas.Count == 1 || (notas.Count > 1 && notas[0].Nota > notas[1].Nota) ? notas[0].Pessoa : null;
            var falha = unico is not null ? null : notas.Count == 0 ? "nenhum" : "empate";

            var acha = ConciliadorCoberturas.IdentificarPorNome(nomeLido, dono, conferidos) is not null;
            var forma = nomesCompactos.Contains(compacto) ? "igual"
                : nomesCompactos.Any(n => n.Length > compacto.Length && n.StartsWith(compacto, StringComparison.Ordinal))
                    ? compacto.Length >= 10 ? "cortado 10+" : "cortado <10"
                    : "outro";
            var palavras = TextoNormalizado.NormalizarNome(nomeLido).Split(' ', StringSplitOptions.RemoveEmptyEntries);

            return new Analise(tipo, false, unico is not null, unico?.TemCartao == true, falha, acha, forma,
                palavras.Length > 1 && palavras[^1].Length == 1, nomeLido!.Trim().Length);
        }
    }

    private sealed record Analise(
        TipoCoberturaPonto Tipo,
        bool SemNome,
        bool Ligado,
        bool ComCartao,
        string? Falha,
        bool AchaCartaoHoje,
        string Forma,
        bool UltimaPalavraInicial,
        int Tamanho);

    private static string Contagem(IEnumerable<string> codigos)
    {
        var grupos = codigos.GroupBy(c => c).OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key} {g.Count()}").ToList();
        return grupos.Count == 0 ? "nenhum" : string.Join("; ", grupos);
    }
}
