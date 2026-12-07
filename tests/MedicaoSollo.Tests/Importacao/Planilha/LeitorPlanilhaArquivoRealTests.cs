using System.Diagnostics;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Processador;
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

    /// <summary>
    /// Etapa 3a, antes do passo 4: como a Sollo calcula e arredonda. Imprime, por coluna, o título, a fórmula da primeira
    /// linha de dados (texto entre aspas vira "▒") e só CONTAGENS: células numéricas, com mais de 2 casas decimais,
    /// digitadas em vez de calculadas, e com fórmula diferente da primeira linha (comparada em R1C1). Nenhum valor sai.
    /// </summary>
    [FactSkipSemDadosLocais(DadosLocais.PlanilhaAgosto)]
    public void Formulas_e_arredondamento_da_planilha_real()
    {
        ResultadoLeituraPlanilha leitura;
        using (var arquivo = File.OpenRead(DadosLocais.Caminho(DadosLocais.PlanilhaAgosto)))
        {
            leitura = LeitorPlanilha.Ler(arquivo, MesCompetencia.De(2026, 8));
        }

        using var livro = new XLWorkbook(DadosLocais.Caminho(DadosLocais.PlanilhaAgosto));
        var cabecalho = leitura.LinhaCabecalho!.Value;
        var aba = livro.Worksheets.First(a => ColunasPlanilha.PareceCabecalho(
            a.Row(cabecalho).CellsUsed().Select(c => ColunasPlanilha.Normalizar(c.GetString()))));
        var linhas = leitura.Linhas.Select(l => l.Linha).ToList();
        var primeira = linhas.Min();

        var comFormula = 0;
        for (var col = 1; col <= aba.LastColumnUsed()!.ColumnNumber(); col++)
        {
            var titulo = ColunasPlanilha.Normalizar(aba.Cell(cabecalho, col).GetString());
            if (titulo.Length == 0)
            {
                continue;
            }

            var celulas = linhas.Select(l => aba.Cell(l, col)).ToList();
            var numericas = celulas.Where(c => c.Value.IsNumber).ToList();
            var maisDeDuasCasas = numericas.Count(c => { var d = (decimal)c.Value.GetNumber(); return decimal.Round(d, 2) != d; });
            var formulaR1C1 = aba.Cell(primeira, col).HasFormula ? aba.Cell(primeira, col).FormulaR1C1 : null;
            var formula = formulaR1C1 is null ? "(sem fórmula)" : Mascarar(aba.Cell(primeira, col).FormulaA1);
            var linhaTexto = $"{aba.Cell(cabecalho, col).Address.ColumnLetter,-3} {Cortar(titulo, 38),-38} {formula}";
            if (formulaR1C1 is not null)
            {
                comFormula++;
                var digitadas = celulas.Count(c => !c.HasFormula && !c.IsEmpty());
                var diferentes = celulas.Where(c => c.HasFormula && c.FormulaR1C1 != formulaR1C1).Select(c => c.Address.RowNumber).ToList();
                linhaTexto += $"  | digitadas {digitadas}; fórmula diferente {diferentes.Count}";
                if (diferentes.Count > 0)
                {
                    linhaTexto += $" (linhas {string.Join(", ", diferentes)})"; // só o número da linha
                }
            }

            saida.WriteLine($"{linhaTexto}  | numéricas {numericas.Count}; > 2 casas {maisDeDuasCasas}");
        }

        comFormula.ShouldBeGreaterThan(0);
    }

    /// <summary>
    /// R19 na planilha real de agosto: campo e número da linha de cada divergência (sem valores, sem nome). O esperado é
    /// achar as conhecidas Y155, Y176 e T121, e dizer o que é a T37.
    /// </summary>
    [FactSkipSemDadosLocais(DadosLocais.PlanilhaAgosto)]
    public void Formulas_conferidas_na_planilha_real()
    {
        using var arquivo = File.OpenRead(DadosLocais.Caminho(DadosLocais.PlanilhaAgosto));
        var mes = MesCompetencia.De(2026, 8);
        var leitura = LeitorPlanilha.Ler(arquivo, mes);
        var percentuais = new Domain.Contratos.PercentuaisProvisao { DecimoTerceiro = 8.33m, Ferias = 12.10m, FgtsRescisao = 5m, GrupoA = 7.39m };

        var divergencias = leitura.Linhas
            .Select(l => (l.Linha, Divergencias: Infrastructure.Conferencia.ConferenciaFormulasPlanilha.Conferir(
                ProcessadorCompetencia.NovoLancamento(l, Guid.Empty, Guid.Empty), mes.DiasNoMes, 8.8m, percentuais, 0.05m)))
            .SelectMany(x => x.Divergencias.Select(d => (x.Linha, d.Campo)))
            .ToList();

        saida.WriteLine($"Linhas conferidas: {leitura.Linhas.Count}; divergências: {divergencias.Count}");
        foreach (var grupo in divergencias.GroupBy(d => d.Campo))
        {
            saida.WriteLine($"  {grupo.Key}: linhas {string.Join(", ", grupo.Select(d => d.Linha))}");
        }

        divergencias.ShouldContain((155, CampoPlanilha.SalarioBruto));
        divergencias.ShouldContain((176, CampoPlanilha.SalarioBruto));
        divergencias.ShouldContain((121, CampoPlanilha.TotalVa));
    }

    private static string Mascarar(string formula) => Regex.Replace(formula, "\"[^\"]*\"", "\"▒\"");

    private static string Cortar(string texto, int tamanho) => texto.Length <= tamanho ? texto : texto[..tamanho];
}
