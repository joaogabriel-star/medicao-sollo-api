using System.Diagnostics;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Importacao.Ponto;

/// <summary>
/// O PDF REAL de agosto (dados-locais/, fora do Git). Só CONTAGENS: nenhuma asserção, mensagem ou saída
/// pode citar nome, CPF, matrícula ou texto do PDF. Pulado onde o arquivo não existe.
/// </summary>
public sealed class LeitorPontoArquivoRealTests(ITestOutputHelper saida)
{
    [FactSkipSemDadosLocais(DadosLocais.PontoAgosto)]
    public void Le_o_ponto_real_de_agosto()
    {
        var cronometro = Stopwatch.StartNew();
        using var arquivo = File.OpenRead(DadosLocais.Caminho(DadosLocais.PontoAgosto));
        var resultado = InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(arquivo));
        cronometro.Stop();

        var cartoes = resultado.Cartoes;
        var dias = cartoes.SelectMany(c => c.Dias).ToList();

        // Só números na saída do teste.
        saida.WriteLine($"Leitura em {cronometro.ElapsedMilliseconds} ms");
        saida.WriteLine($"Avisos por código: {string.Join("; ", resultado.Avisos.GroupBy(a => a.Codigo).Select(g => $"{g.Key} {g.Count()}"))}");
        saida.WriteLine($"Dias por tipo: {string.Join("; ", dias.GroupBy(d => d.TipoDia).Select(g => $"{g.Key} {g.Count()}"))}");
        saida.WriteLine($"Ocorrências por tipo: {string.Join("; ", dias.Where(d => d.TipoOcorrencia is not null).GroupBy(d => d.TipoOcorrencia).Select(g => $"{g.Key} {g.Count()}"))}");
        saida.WriteLine($"Batidas por dia: {string.Join("; ", dias.GroupBy(d => d.Batidas.Count).OrderBy(g => g.Key).Select(g => $"{g.Key}: {g.Count()}"))}");
        saida.WriteLine($"Batidas ajustadas (*): {dias.Sum(d => d.Batidas.Count(b => b.Ajustada))}");
        // Para conferir no PDF: só número da página e dia do mês, nunca o texto livre.
        saida.WriteLine("Motivos não reconhecidos (palavra fora da lista fixa → ▒), com página e dia:");
        foreach (var grupo in cartoes
                     .SelectMany(c => c.Dias.Select(d => (c.Pagina, Dia: d)))
                     .Where(x => x.Dia.TipoOcorrencia is null && !string.IsNullOrWhiteSpace(x.Dia.Motivo)
                                 && x.Dia.TipoDia is not (TipoDiaPonto.FolgaEscala or TipoDiaPonto.Feriado))
                     .GroupBy(x => Mascarar(x.Dia.Motivo!))
                     .OrderByDescending(g => g.Count()))
        {
            var onde = string.Join(", ", grupo.Select(x => $"pág. {x.Pagina} dia {x.Dia.Data.Day:00}"));
            saida.WriteLine($"  {grupo.Count(),4}  {grupo.Key}  [{onde}]");
        }

        resultado.TotalPaginas.ShouldBe(473);
        cartoes.Count.ShouldBe(273);
        resultado.DiasLidos.ShouldBe(8463);
        resultado.CartoesSemAssinatura.ShouldBe(6); // Q22: págs. 1-3, 18, 42 e 119
        resultado.PaginasNaoCartao.Count.ShouldBe(200);
        resultado.PaginasNaoCartao.Count(p => !p.TemTexto).ShouldBe(22);

        cartoes.Count(c => c.Layout == LayoutCartao.Estendido).ShouldBe(262);
        cartoes.Select(c => c.Cpf).Distinct().Count().ShouldBe(273);
        cartoes.Count(c => c.Nome is not null).ShouldBe(273);
        cartoes.Count(c => c.PeriodoInicio == new DateOnly(2026, 8, 1) && c.PeriodoFim == new DateOnly(2026, 8, 31)).ShouldBe(273);
        cartoes.Count(c => c.Rodape.DiasTrabalhados is not null).ShouldBe(273);
        cartoes.Count(c => c.Rodape.SaldoMesMinutos is not null).ShouldBe(273);
        cartoes.Count(c => c.Rodape.Faltas is not null).ShouldBe(273);

        dias.Count(d => d.CoberturaTipo == TipoCoberturaPonto.Cob).ShouldBe(57);
        dias.Count(d => d.CoberturaTipo == TipoCoberturaPonto.Sub).ShouldBe(58);
        resultado.Avisos.Count(a => a.Codigo == CodigosAvisoPonto.CartaoIlegivel).ShouldBe(0);

        cronometro.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// Etapa 3a, passo 2, com o PDF real: calendário, dias avaliados e ocorrências, em memória. Só contagens.
    /// Todos os cartões entram na detecção de feriado (aqui não há planilha). O vínculo de anexos fica para o passo 8.
    /// </summary>
    [FactSkipSemDadosLocais(DadosLocais.PontoAgosto)]
    public void Ocorrencias_do_ponto_real_de_agosto()
    {
        using var arquivo = File.OpenRead(DadosLocais.Caminho(DadosLocais.PontoAgosto));
        var ponto = InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(arquivo));
        var mes = MesCompetencia.De(2026, 8);
        var cronometro = Stopwatch.StartNew();

        var calendario = CalendarioCompetencia.Montar(mes, ponto.Cartoes, []);
        var avaliados = ponto.Cartoes
            .Select(c => (Cartao: c, Dias: AvaliadorDias.Avaliar(c, calendario, meioPeriodoSemBatidaEhAusencia: true)))
            .ToList();
        var ocorrencias = avaliados
            .SelectMany(a => GeradorOcorrencias.Gerar(Guid.Empty, Guid.Empty, a.Cartao.Pagina, a.Dias, new Dictionary<DateOnly, Guid>()))
            .ToList();
        cronometro.Stop();

        var dias = avaliados.SelectMany(a => a.Dias).ToList();
        var classificados = ponto.Cartoes.SelectMany(c => c.Dias).Select(d => OcorrenciasPonto.Classificar(d.Motivo)).OfType<ClassificacaoMotivo>().ToList();
        saida.WriteLine($"Conferência em memória: {cronometro.ElapsedMilliseconds} ms");
        saida.WriteLine($"Feriados detectados: {calendario.FeriadosDetectados.Count}; dias úteis: {calendario.DiasUteis.Count()}");
        saida.WriteLine($"Motivos por categoria: {string.Join("; ", classificados.GroupBy(c => c.Categoria).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))}");
        saida.WriteLine($"Reconhecidos só por palavra-chave: {string.Join("; ", classificados.Where(c => c.PorPalavraChave).GroupBy(c => c.Tipo?.ToString() ?? c.Categoria.ToString()).Select(g => $"{g.Key} {g.Count()}"))}");
        saida.WriteLine($"Ocorrências: {ocorrencias.Count} ({string.Join("; ", ocorrencias.GroupBy(o => o.Tipo).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))})");
        saida.WriteLine($"Ocorrências que exigem documento: {ocorrencias.Count(o => o.DocumentoExigido is not null)}; " +
                        $"contam como ausência: {ocorrencias.Count(o => o.ContaComoAusencia)}; meio período: {ocorrencias.Count(o => o.Fracao == 0.5m)}");
        saida.WriteLine($"Tratamento inicial: {string.Join("; ", ocorrencias.GroupBy(o => o.Tratamento).Select(g => $"{g.Key} {g.Count()}"))}");
        saida.WriteLine($"Dias úteis ausentes: {dias.Count(d => d.Ausente)} ({string.Join("; ", dias.Where(d => d.Ausente).GroupBy(d => d.Motivo).Select(g => $"{g.Key} {g.Count()}"))})");
        saida.WriteLine($"Dias úteis sem VA: {dias.Count(d => d.SemVa)}; compensados: {dias.Count(d => d.Compensado)}");

        ocorrencias.ShouldNotBeEmpty();
        ocorrencias.ShouldAllBe(o => o.LocalOrigem!.StartsWith("Ponto pág. "));
        cronometro.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Etapa 3a, passo 3, com o PDF real: conciliação "Cob.:" × "Sub.:" em memória. Só contagens. Sem planilha aqui,
    /// "tem linha na planilha" (R21) usa o layout estendido como aproximação; os nomes ficam só em memória.
    /// </summary>
    [FactSkipSemDadosLocais(DadosLocais.PontoAgosto)]
    public void Coberturas_do_ponto_real_de_agosto()
    {
        using var arquivo = File.OpenRead(DadosLocais.Caminho(DadosLocais.PontoAgosto));
        var ponto = InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(arquivo));
        var mes = MesCompetencia.De(2026, 8);
        var cronometro = Stopwatch.StartNew();

        var calendario = CalendarioCompetencia.Montar(mes, ponto.Cartoes, []);
        var conferidos = ponto.Cartoes
            .Select(c => new CartaoConferencia(
                c.Pagina, Guid.NewGuid(), c.Nome is null ? Array.Empty<string>() : new[] { c.Nome }, c.Layout == LayoutCartao.Estendido,
                AvaliadorDias.Avaliar(c, calendario, meioPeriodoSemBatidaEhAusencia: true),
                new Dictionary<DateOnly, Guid>()))
            .ToList();
        var r = ConciliadorCoberturas.Conciliar(Guid.Empty, conferidos);
        cronometro.Stop();

        var uteis = conferidos.SelectMany(c => c.Dias).Where(d => d.Util).ToList();
        saida.WriteLine($"Conciliação em memória: {cronometro.ElapsedMilliseconds} ms");
        saida.WriteLine($"Em dias úteis: Cob {uteis.Count(d => d.Dia?.CoberturaTipo == TipoCoberturaPonto.Cob)}; " +
                        $"Sub {uteis.Count(d => d.Dia?.CoberturaTipo == TipoCoberturaPonto.Sub)}");
        saida.WriteLine($"Coberturas: {r.Coberturas.Count} ({string.Join("; ", r.Coberturas.GroupBy(c => c.Status).OrderBy(g => g.Key).Select(g => $"{g.Key} {g.Count()}"))})");
        saida.WriteLine($"Efetivas: {r.Coberturas.Count(c => c.Efetiva)}; substituto com batida: {r.Coberturas.Count(c => c.SubstitutoComBatida)}; " +
                        $"\"Sub.:\" sem titular identificado: {r.SubSemTitular}");
        saida.WriteLine($"Achados: {string.Join("; ", r.Achados.GroupBy(a => (a.Regra, a.Motivo)).OrderBy(g => g.Key).Select(g => $"{g.Key.Regra}/{g.Key.Motivo} {g.Count()}"))}");

        r.Coberturas.ShouldNotBeEmpty();
        r.Coberturas.ShouldAllBe(c => c.SubstitutoNomeLido.Length <= 200);
        cronometro.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// Palavras de motivo já reveladas pela ferramenta de inspeção (03/12), sem nome de pessoa.
    /// Qualquer outra palavra sai como ▒, para a saída do teste nunca mostrar texto livre do PDF.
    /// </summary>
    private static readonly HashSet<string> PalavrasDeMotivo =
    [
        "FOLGA", "ESCALA", "ATESTADO", "COMPARECIMENTO", "MEDICO", "COMPENSACAO", "ATEST", "ACOMP", "DESLIGAMENTO",
        "INSS", "TRAB", "EXTERNO", "DECLARACAO", "COMP", "DE", "DA", "DO", "OBITO", "FALTA", "ABONO", "LIC", "CASAMENTO",
        "DP", "SUSPENSAO", "FERIAS", "RESSALVA", "JUDICIAL", "SEM", "JUSTIFICADA", "INJUSTIFICADA", "AFASTAMENTO",
    ];

    private static string Mascarar(string motivo) =>
        string.Join(' ', TextoPdf.Norm(motivo.Replace('.', ' ').Replace('-', ' '))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => PalavrasDeMotivo.Contains(p) ? p : "▒"));
}
