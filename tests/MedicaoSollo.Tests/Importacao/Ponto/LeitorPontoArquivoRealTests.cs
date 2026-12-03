using System.Diagnostics;
using MedicaoSollo.Domain.Enums;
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
}
