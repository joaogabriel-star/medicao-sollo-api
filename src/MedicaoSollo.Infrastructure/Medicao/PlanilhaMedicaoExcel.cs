using System.Globalization;
using ClosedXML.Excel;
using MedicaoSollo.Domain.Contratos;

namespace MedicaoSollo.Infrastructure.Medicao;

/// <summary>
/// docs/04 4-F: a planilha de medição gerada, no layout D18 (aba única, colunas A–AD, uma linha por posto, cabeçalho na
/// linha 1, linha de TOTAL no fim). Os títulos casam com o leitor da planilha da Sollo (<c>ColunasPlanilha</c>), então
/// o próprio importador lê o arquivo gerado.
/// <para>Fórmulas vivas (para a fiscalização auditar): P, T, Y, Z–AD e os totais. Cada fórmula arredonda como o
/// <see cref="Conferencia.CalculadoraMedicao"/> (ROUND a 2 casas no fim da conta; provisões sobre o Y sem arredondar).
/// O arquivo sai com os valores já calculados gravados (quem abre sem recalcular vê o mesmo).</para>
/// <para>⚠ A ordem e os rótulos de A a D e de G a J saíram do leitor e dos exemplos de agosto, não do arquivo de
/// novembro: o comando <c>comparar-medicao</c> imprime o cabeçalho da Sollo para conferir (ajuste só em
/// <see cref="Titulos"/>).</para>
/// </summary>
public static class PlanilhaMedicaoExcel
{
    public const string NomeAba = "Medição";
    public const int LinhaCabecalho = 1;
    private const string FormatoData = "dd/mm/yyyy";
    private const string FormatoMoeda = "#,##0.00";
    private const string FormatoDias = "0.##";

    /// <summary>Títulos de A a AD. Os percentuais das provisões vêm dos parâmetros do contrato.</summary>
    public static IReadOnlyList<string> Titulos(PercentuaisProvisao p) =>
    [
        "N°",                                                  // A
        "MÊS DE REFERÊNCIA",                                   // B
        "POSTOS EFETIVOS",                                     // C
        "CARGO",                                               // D
        "VALOR DO POSTO",                                      // E
        "VALOR DA REMUNERAÇÃO",                                // F
        "MATRÍCULA",                                           // G
        "NOME",                                                // H
        "DATA DE ADMISSÃO",                                    // I
        "DATA DE DEMISSÃO",                                    // J
        "QUANTIDADE DE DIAS",                                  // K
        "FALTA (DIA)",                                         // L
        "FALTA (HORA)",                                        // M
        "FALTA (MINUTO)",                                      // N
        "COBERTURA",                                           // O
        "TOTAL DO POSTO",                                      // P
        "OPTANTE DE VT (SIM OU NÃO)",                          // Q
        "VALOR DO VA (DIA)",                                   // R
        "QNT DIAS VA",                                         // S
        "VALOR TOTAL DO VA",                                   // T
        "DESCONTO DE VA (DIAS)",                               // U
        "VALOR DO VT GO",                                      // V
        "DESCONTO DE VT (DIAS)",                               // W
        "OBSERVAÇÃO",                                          // X
        "SALÁRIO BRUTO",                                       // Y
        $"13° SALÁRIO ({Pct(p.DecimoTerceiro)})",              // Z
        $"FÉRIAS E ADICIONAL ({Pct(p.Ferias)})",               // AA
        $"ADICIONAL DO FGTS ({Pct(p.FgtsRescisao)})",          // AB
        $"GRUPO A ({Pct(p.GrupoA)})",                          // AC
        $"TOTAL A SER PROVISIONADO ({Pct(p.Total)})",          // AD
    ];

    public const string NaoOptante = "NÃO OPTANTE";

    public static byte[] Gerar(MedicaoMes medicao)
    {
        var p = medicao.Parametros;
        var titulos = Titulos(p.Percentuais);
        using var livro = new XLWorkbook();
        var aba = livro.AddWorksheet(NomeAba);

        for (var c = 0; c < titulos.Count; c++)
        {
            var celula = aba.Cell(LinhaCabecalho, c + 1);
            celula.Value = titulos[c];
            celula.Style.Font.Bold = true;
            celula.Style.Fill.BackgroundColor = XLColor.LightGray;
            celula.Style.Alignment.WrapText = true;
        }

        var d = Num(medicao.Mes.DiasNoMes);
        var h = Num(p.DivisorHoraDia);
        var linha = LinhaCabecalho + 1;
        var numero = 1;
        foreach (var l in medicao.Linhas)
        {
            var c = l.Colaborador;
            var r = linha;
            aba.Cell(r, "A").Value = numero++;
            Data(aba.Cell(r, "B"), medicao.Mes.PrimeiroDia);
            aba.Cell(r, "C").Value = c.Cargo ?? string.Empty;
            aba.Cell(r, "D").Value = c.Cargo ?? string.Empty;
            Moeda(aba.Cell(r, "E"), c.ValorPosto);
            Moeda(aba.Cell(r, "F"), c.Remuneracao);
            aba.Cell(r, "G").Value = c.Matricula ?? string.Empty; // texto: mantém zeros à esquerda
            aba.Cell(r, "H").Value = c.Nome;
            if (c.Admissao is { } admissao)
            {
                Data(aba.Cell(r, "I"), admissao);
            }

            if (c.Demissao is { } demissao)
            {
                Data(aba.Cell(r, "J"), demissao);
            }

            Dias(aba.Cell(r, "K"), l.DiasFaturados);
            Dias(aba.Cell(r, "L"), l.FaltaDias);
            Dias(aba.Cell(r, "M"), l.FaltaHoras);
            Dias(aba.Cell(r, "N"), l.FaltaMinutos);
            Dias(aba.Cell(r, "O"), l.CoberturaDias);
            if (l.VtGo is { } vt)
            {
                aba.Cell(r, "Q").Value = (double)vt;
                aba.Cell(r, "Q").Style.NumberFormat.Format = FormatoMoeda;
                Moeda(aba.Cell(r, "V"), vt);
            }
            else
            {
                aba.Cell(r, "Q").Value = NaoOptante;
            }

            if (l.VaDia is { } va)
            {
                Moeda(aba.Cell(r, "R"), va);
                Dias(aba.Cell(r, "S"), l.VaDias ?? 0);
                Formula(aba.Cell(r, "T"), $"ROUND(R{r}*S{r},2)");
            }

            // U, W (descontos de VA e VT) e X (observação): vazios (Q42).
            if (l.Valores is not null)
            {
                var diaria = $"(E{r}/{d})";
                Formula(aba.Cell(r, "P"),
                    $"ROUND(K{r}*{diaria}-L{r}*{diaria}-M{r}*({diaria}/{h})-N{r}*({diaria}/{h}/60)+O{r}*{diaria}+V{r},2)");
                var y = $"IF(K{r}=0,0,F{r}/K{r}*(K{r}-L{r}))";
                Formula(aba.Cell(r, "Y"), $"ROUND({y},2)");
                Formula(aba.Cell(r, "Z"), $"ROUND({y}*{Num(p.Percentuais.DecimoTerceiro)}/100,2)");
                Formula(aba.Cell(r, "AA"), $"ROUND({y}*{Num(p.Percentuais.Ferias)}/100,2)");
                Formula(aba.Cell(r, "AB"), $"ROUND({y}*{Num(p.Percentuais.FgtsRescisao)}/100,2)");
                Formula(aba.Cell(r, "AC"), $"ROUND({y}*{Num(p.Percentuais.GrupoA)}/100,2)");
                // AD: soma das provisões sem arredondar item a item, arredonda só o total (decisão de 16/12, como a Sollo).
                Formula(aba.Cell(r, "AD"),
                    $"ROUND({y}*{Num(p.Percentuais.DecimoTerceiro)}/100+{y}*{Num(p.Percentuais.Ferias)}/100"
                    + $"+{y}*{Num(p.Percentuais.FgtsRescisao)}/100+{y}*{Num(p.Percentuais.GrupoA)}/100,2)");
            }

            linha++;
        }

        // Linha de totais (o leitor pula a linha cujo nome começa com TOTAL).
        var ultima = linha - 1;
        aba.Cell(linha, "H").Value = "TOTAL";
        aba.Cell(linha, "H").Style.Font.Bold = true;
        if (ultima > LinhaCabecalho)
        {
            foreach (var coluna in new[] { "E", "L", "O", "P", "T", "V", "Y", "Z", "AA", "AB", "AC", "AD" })
            {
                var celula = aba.Cell(linha, coluna);
                Formula(celula, $"SUM({coluna}{LinhaCabecalho + 1}:{coluna}{ultima})");
                celula.Style.Font.Bold = true;
                if (coluna is "L" or "O")
                {
                    celula.Style.NumberFormat.Format = FormatoDias;
                }
            }
        }

        aba.SheetView.FreezeRows(LinhaCabecalho);
        for (var c = 1; c <= titulos.Count; c++)
        {
            aba.Column(c).Width = 14;
        }

        aba.Column("H").Width = 40;
        aba.Row(LinhaCabecalho).Height = 45;

        using var fluxo = new MemoryStream();
        livro.SaveAs(fluxo, new SaveOptions { EvaluateFormulasBeforeSaving = true });
        return fluxo.ToArray();
    }

    /// <summary>Número com ponto decimal (a fórmula do Excel em A1 usa a cultura invariante).</summary>
    private static string Num(decimal valor) => valor.ToString("0.############", CultureInfo.InvariantCulture);

    private static string Pct(decimal valor) => valor.ToString("0.00", CultureInfo.GetCultureInfo("pt-BR")) + "%";

    private static void Formula(IXLCell celula, string formula)
    {
        celula.FormulaA1 = formula;
        celula.Style.NumberFormat.Format = FormatoMoeda;
    }

    private static void Moeda(IXLCell celula, decimal? valor)
    {
        if (valor is { } v)
        {
            celula.Value = (double)v;
            celula.Style.NumberFormat.Format = FormatoMoeda;
        }
    }

    private static void Dias(IXLCell celula, decimal valor)
    {
        celula.Value = (double)valor; // múltiplo de 0,5: exato em double
        celula.Style.NumberFormat.Format = FormatoDias;
    }

    private static void Data(IXLCell celula, DateOnly data)
    {
        celula.Value = data.ToDateTime(TimeOnly.MinValue);
        celula.Style.DateFormat.Format = FormatoData;
    }
}
