using System.Diagnostics;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Importacao.Planilha;

/// <summary>
/// A planilha REAL de agosto (dados-locais/, fora do Git). Só CONTAGENS, conferidas com a saída da ferramenta de
/// inspeção: nenhuma asserção, mensagem ou saída cita nome, matrícula ou observação. Pulado onde o arquivo não existe.
/// </summary>
public sealed class LeitorPlanilhaArquivoRealTests(ITestOutputHelper saida)
{
    [FactSkipSemDadosLocais(DadosLocais.PlanilhaAgosto)]
    public void Le_a_planilha_real_de_agosto()
    {
        var cronometro = Stopwatch.StartNew();
        using var arquivo = File.OpenRead(DadosLocais.Caminho(DadosLocais.PlanilhaAgosto));
        var r = LeitorPlanilha.Ler(arquivo, MesCompetencia.De(2026, 8));
        cronometro.Stop();

        var linhas = r.Linhas;
        saida.WriteLine($"Leitura em {cronometro.ElapsedMilliseconds} ms");
        saida.WriteLine($"Erros: {r.Erros.Count}; avisos por código: {string.Join("; ", r.Avisos.GroupBy(a => a.Codigo).Select(g => $"{g.Key} {g.Count()}"))}");
        // Esta mensagem só tem número de linha e data (ou contagem), nunca nome.
        foreach (var aviso in r.Avisos.Where(a => a.Codigo == CodigosAvisoPlanilha.DataForaCompetencia))
        {
            saida.WriteLine($"  {aviso.Codigo}: {aviso.Mensagem}");
        }

        saida.WriteLine($"Linhas: {linhas.Count} (da {linhas.Min(l => l.Linha)} à {linhas.Max(l => l.Linha)})");
        saida.WriteLine($"Preenchidos: matrícula {linhas.Count(l => l.Matricula is not null)}; admissão {linhas.Count(l => l.Admissao is not null)}; " +
                        $"demissão {linhas.Count(l => l.Demissao is not null)}; falta (dia) {linhas.Count(l => l.FaltaDias is not null)}; " +
                        $"cobertura {linhas.Count(l => l.Cobertura is not null)}; observação {linhas.Count(l => l.Observacao is not null)}");
        saida.WriteLine($"VT: não optante {linhas.Count(l => l.OptanteVt == false)}; optante {linhas.Count(l => l.OptanteVt == true)}; " +
                        $"sem leitura {linhas.Count(l => l.OptanteVt is null)}");

        r.Sucesso.ShouldBeTrue();
        r.LinhaCabecalho.ShouldBe(1);
        linhas.Count.ShouldBe(263);
        linhas.Min(l => l.Linha).ShouldBe(2);
        linhas.Max(l => l.Linha).ShouldBe(264);

        linhas.Count(l => l.Cargo is not null).ShouldBe(263);
        linhas.Count(l => l.Matricula is not null).ShouldBe(263);
        linhas.Count(l => l.Admissao is not null).ShouldBe(263);
        linhas.Count(l => l.Demissao is not null).ShouldBe(2);
        linhas.Count(l => l.MesReferencia is not null).ShouldBe(263);

        linhas.Count(l => l.FaltaDias is not null).ShouldBe(49);
        linhas.Count(l => l.FaltaHoras is not null).ShouldBe(0);
        linhas.Count(l => l.FaltaMinutos is not null).ShouldBe(0);
        linhas.Count(l => l.Cobertura is not null).ShouldBe(47);
        linhas.Count(l => l.Observacao is not null).ShouldBe(49);

        // Q23: 240 "NÃO OPTANTE" e 23 com o valor do VT por dia.
        linhas.Count(l => l.OptanteVt == false).ShouldBe(240);
        linhas.Count(l => l.OptanteVt == true && l.ValorVtDia > 0).ShouldBe(23);

        // Colunas que a Sollo calcula (fórmulas): o valor gravado pelo Excel está lá em todas as linhas.
        linhas.Count(l => l.Calculados.TotalPosto is not null).ShouldBe(263);
        linhas.Count(l => l.Calculados.TotalVa is not null).ShouldBe(263);
        linhas.Count(l => l.Calculados.SalarioBruto is not null).ShouldBe(263);
        linhas.Count(l => l.Calculados.TotalProvisionado is not null).ShouldBe(263);

        r.Avisos.Count(a => a.Codigo == CodigosAvisoPlanilha.ValorInvalido).ShouldBe(0);
        r.Avisos.Count(a => a.Codigo == CodigosAvisoPlanilha.NomeDuplicado).ShouldBe(0);
    }
}
