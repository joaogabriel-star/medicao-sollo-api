using System.Globalization;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Infrastructure.Medicao;

/// <summary>Diferenças de uma coluna entre a planilha gerada e a da Sollo, só nas linhas pareadas.</summary>
/// <param name="SomaDiferencas">Σ (sistema − Sollo).</param>
public sealed record DiferencaColuna(
    string Letra, string Titulo, int Comparadas, int Diferentes, decimal SomaDiferencas, decimal MaiorDiferenca,
    decimal TotalSistema, decimal TotalSollo);

/// <summary>Resultado da comparação: só contagens e somas, nunca nome, matrícula ou linha identificável por pessoa.</summary>
public sealed record RelatorioComparacaoMedicao(
    int LinhasSollo,
    int LinhasSistema,
    int PareadasPorMatricula,
    int PareadasPorNome,
    int SoNaSollo,
    int SoNoSistema,
    int Ambiguas,
    IReadOnlyList<DiferencaColuna> Colunas,
    IReadOnlyList<(int Coluna, string Titulo)> CabecalhoSollo);

/// <summary>
/// docs/04 4-F (M4, passo 3): compara, linha a linha, a medição gerada com a planilha da Sollo do mesmo mês (é o que
/// valida novembro). Pareia pela matrícula (sem zeros à esquerda; só com 3 caracteres ou mais) e depois pelo nome
/// normalizado; mais de um candidato = ambígua (fica fora). Para cada coluna de valor, conta quantas linhas diferem
/// (dias: qualquer diferença; dinheiro: mais de meio centavo) e soma as diferenças. Vazio conta como zero. Puro.
/// </summary>
public static class ComparacaoMedicao
{
    private const decimal ToleranciaMoeda = 0.005m;

    private sealed record Coluna(string Letra, string Titulo, bool Moeda, Func<LinhaMedicaoGerada, decimal?> Sistema, Func<LinhaPlanilhaLida, decimal?> Sollo);

    private static readonly Coluna[] Colunas =
    [
        new("E", "Valor do posto", true, l => l.Colaborador.ValorPosto, s => s.Calculados.ValorPosto),
        new("F", "Remuneração", true, l => l.Colaborador.Remuneracao, s => s.Calculados.Remuneracao),
        new("K", "Dias faturados", false, l => l.DiasFaturados, s => s.Calculados.DiasFaturados),
        new("L", "Falta (dia)", false, l => l.FaltaDias, s => s.FaltaDias),
        new("M", "Falta (hora)", false, l => l.FaltaHoras, s => s.FaltaHoras),
        new("N", "Falta (minuto)", false, l => l.FaltaMinutos, s => s.FaltaMinutos),
        new("O", "Cobertura", false, l => l.CoberturaDias, s => s.Cobertura),
        new("P", "Total do posto", true, l => l.Valores?.TotalPosto, s => s.Calculados.TotalPosto),
        new("R", "VA por dia", true, l => l.VaDia, s => s.Calculados.ValorVaDia),
        new("S", "Dias de VA", false, l => l.VaDias, s => s.Calculados.DiasVa),
        new("T", "VA total", true, l => l.VaTotal, s => s.Calculados.TotalVa),
        new("V", "VT GO", true, l => l.VtGo, s => s.Calculados.ValorVtGo ?? (s.OptanteVt == true ? s.ValorVtDia : null)),
        new("Y", "Salário bruto", true, l => l.Valores?.SalarioBruto, s => s.Calculados.SalarioBruto),
        new("Z", "13º", true, l => l.Valores?.DecimoTerceiro, s => s.Calculados.DecimoTerceiro),
        new("AA", "Férias", true, l => l.Valores?.Ferias, s => s.Calculados.Ferias),
        new("AB", "FGTS", true, l => l.Valores?.FgtsRescisao, s => s.Calculados.AdicionalFgts),
        new("AC", "Grupo A", true, l => l.Valores?.GrupoA, s => s.Calculados.GrupoA),
        new("AD", "Total provisionado", true, l => l.Valores?.ProvisaoTotal, s => s.Calculados.TotalProvisionado),
    ];

    public static RelatorioComparacaoMedicao Comparar(IReadOnlyList<LinhaMedicaoGerada> sistema, ResultadoLeituraPlanilha sollo)
    {
        var porMatricula = sistema
            .Where(l => l.Colaborador.Matricula is not null)
            .Select(l => (Chave: ImportacaoPontoExcel.ChaveMatricula(l.Colaborador.Matricula), Linha: l))
            .Where(x => ImportacaoPontoExcel.VinculaPelaMatricula(x.Chave))
            .GroupBy(x => x.Chave)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Linha).ToList());
        var porNome = sistema
            .GroupBy(l => TextoNormalizado.NormalizarNome(l.Colaborador.Nome))
            .ToDictionary(g => g.Key, g => g.ToList());

        var pares = new List<(LinhaMedicaoGerada Sistema, LinhaPlanilhaLida Sollo)>();
        var usadas = new HashSet<Guid>();
        int pelaMatricula = 0, peloNome = 0, ambiguas = 0, soNaSollo = 0;
        foreach (var linha in sollo.Linhas)
        {
            LinhaMedicaoGerada? achada = null;
            var ambigua = false;
            var pelaChave = false;
            var chave = ImportacaoPontoExcel.ChaveMatricula(linha.Matricula);
            if (ImportacaoPontoExcel.VinculaPelaMatricula(chave) && porMatricula.TryGetValue(chave, out var candidatos))
            {
                ambigua = candidatos.Count > 1;
                achada = ambigua ? null : candidatos[0];
                pelaChave = achada is not null;
            }

            if (achada is null && !ambigua && porNome.TryGetValue(TextoNormalizado.NormalizarNome(linha.Nome), out var mesmoNome))
            {
                ambigua = mesmoNome.Count > 1;
                achada = ambigua ? null : mesmoNome[0];
            }

            if (achada is not null && usadas.Add(achada.Colaborador.Id))
            {
                pares.Add((achada, linha));
                if (pelaChave)
                {
                    pelaMatricula++;
                }
                else
                {
                    peloNome++;
                }
            }
            else if (achada is not null || ambigua)
            {
                // Mais de um candidato, ou uma segunda linha da Sollo no mesmo colaborador: fica fora.
                ambiguas++;
            }
            else
            {
                soNaSollo++;
            }
        }

        var colunas = Colunas.Select(c =>
        {
            var diferentes = 0;
            decimal soma = 0, maior = 0, totalSistema = 0, totalSollo = 0;
            foreach (var (s, p) in pares)
            {
                var valorSistema = c.Sistema(s) ?? 0;
                var valorSollo = c.Sollo(p) ?? 0;
                totalSistema += valorSistema;
                totalSollo += valorSollo;
                var diferenca = valorSistema - valorSollo;
                if (Math.Abs(diferenca) > (c.Moeda ? ToleranciaMoeda : 0))
                {
                    diferentes++;
                    soma += diferenca;
                    maior = Math.Max(maior, Math.Abs(diferenca));
                }
            }

            return new DiferencaColuna(c.Letra, c.Titulo, pares.Count, diferentes, soma, maior, totalSistema, totalSollo);
        }).ToList();

        return new RelatorioComparacaoMedicao(
            sollo.Linhas.Count,
            sistema.Count,
            pelaMatricula,
            peloNome,
            soNaSollo,
            sistema.Count(l => !usadas.Contains(l.Colaborador.Id)),
            ambiguas,
            colunas,
            sollo.Cabecalho ?? []);
    }

    /// <summary>A saída do comando: estrutura do cabeçalho, contagens e diferenças por coluna. Nunca nome ou matrícula.</summary>
    public static IEnumerable<string> Linhas(MesCompetencia mes, RelatorioComparacaoMedicao r)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        yield return $"Comparação da medição de {mes} (sistema × planilha da Sollo; só leitura)";
        yield return "Cabeçalho da planilha da Sollo (para conferir o layout gerado):";
        foreach (var (coluna, titulo) in r.CabecalhoSollo)
        {
            yield return $"  {Letra(coluna)}: {titulo}";
        }

        yield return $"Linhas: Sollo {r.LinhasSollo}, sistema {r.LinhasSistema}";
        yield return $"Pareadas: {r.PareadasPorMatricula + r.PareadasPorNome} (matrícula {r.PareadasPorMatricula}, nome {r.PareadasPorNome}); "
                     + $"só na Sollo {r.SoNaSollo}; só no sistema {r.SoNoSistema}; ambíguas {r.Ambiguas}";
        yield return "Coluna | comparadas | diferentes | soma (sistema − Sollo) | maior diferença | total sistema | total Sollo";
        foreach (var c in r.Colunas)
        {
            yield return $"  {c.Letra} {c.Titulo}: {c.Comparadas} | {c.Diferentes} | {c.SomaDiferencas.ToString("N2", pt)} | "
                         + $"{c.MaiorDiferenca.ToString("N2", pt)} | {c.TotalSistema.ToString("N2", pt)} | {c.TotalSollo.ToString("N2", pt)}";
        }
    }

    /// <summary>1 → A, 27 → AA.</summary>
    public static string Letra(int coluna)
    {
        var letra = string.Empty;
        while (coluna > 0)
        {
            var resto = (coluna - 1) % 26;
            letra = (char)('A' + resto) + letra;
            coluna = (coluna - 1) / 26;
        }

        return letra;
    }
}
