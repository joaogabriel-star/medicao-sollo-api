using System.Globalization;
using ClosedXML.Excel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>
/// Gera, no próprio teste, um Excel do ponto sintético no layout da Q37 (25 colunas, uma linha por dia). Só nomes e
/// matrículas de teste.
/// </summary>
internal static class PlanilhaPonto
{
    public static readonly string[] Titulos =
    [
        "Posto de Serviço", "Colaborador", "Matrícula", "Cargo", "Dia", "Competência", "Posto do Ponto", "Jornada", "Origem",
        "Entrada1", "Saída1", "Entrada2", "Saída2", "Carga", "Normais", "Saldo", "Extra 1", "% Extra 1", "Extra 2",
        "% Extra 2", "Extra 3", "% Extra 3", "Adicional", "Total Extra", "Observações",
    ];

    /// <summary>
    /// Uma linha na ordem de <see cref="Titulos"/>. <paramref name="carga"/> nulo vira "08:00" (o C# não aceita padrão
    /// não nulo em parâmetro <c>object</c>).
    /// </summary>
    public static object?[] Dia(
        string? nome, object? matricula, object? data,
        object? e1 = null, object? s1 = null, object? e2 = null, object? s2 = null,
        object? carga = null, object? normais = null, object? saldo = null, object? totalExtra = null, object? obs = null) =>
    [
        "POSTO FICTICIO", nome, matricula, "Recepcionista", "SEG", data, "POSTO FICTICIO", "REC - 08H00 ÀS 17H00", "Relógio",
        e1, s1, e2, s2, carga ?? "08:00", normais, saldo, null, null, null, null, null, null, null, totalExtra, obs,
    ];

    /// <summary>Dia trabalhado completo (08:00–12:00, 13:00–17:00), com a data em texto dd/mm/aaaa.</summary>
    public static object?[] Trabalhado(string nome, object? matricula, DateOnly data) =>
        Dia(nome, matricula, data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture), "08:00", "12:00", "13:00", "17:00", "08:00", "08:00", "00:00", "00:00");

    public static byte[] Gerar(IEnumerable<object?[]> linhas) => Gerar(Titulos, linhas);

    /// <summary>Primeira aba "Planilha1" com o cabeçalho na linha 1; uma segunda aba qualquer, que não deve ser lida.</summary>
    public static byte[] Gerar(IReadOnlyList<string> titulos, IEnumerable<object?[]> linhas)
    {
        using var livro = new XLWorkbook();
        var aba = livro.AddWorksheet("Planilha1");
        livro.AddWorksheet("Outra").Cell(1, 1).Value = "Colaborador";
        for (var c = 0; c < titulos.Count; c++)
        {
            aba.Cell(1, c + 1).Value = titulos[c];
        }

        var l = 2;
        foreach (var linha in linhas)
        {
            for (var c = 0; c < linha.Length; c++)
            {
                var celula = aba.Cell(l, c + 1);
                switch (linha[c])
                {
                    case null:
                        break;
                    case string s:
                        celula.Value = s;
                        break;
                    case DateTime d:
                        celula.Value = d;
                        break;
                    case DateOnly d:
                        celula.Value = d.ToDateTime(TimeOnly.MinValue);
                        break;
                    case TimeSpan t:
                        celula.Value = t;
                        break;
                    case int i:
                        celula.Value = i;
                        break;
                    case double n:
                        celula.Value = n;
                        break;
                    default:
                        throw new ArgumentException("Tipo de célula não previsto no teste.");
                }
            }

            l++;
        }

        using var saida = new MemoryStream();
        livro.SaveAs(saida);
        return saida.ToArray();
    }
}
