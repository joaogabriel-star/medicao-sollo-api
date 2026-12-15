using System.Globalization;
using ClosedXML.Excel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>
/// Gera, no próprio teste, um Excel do ponto sintético no layout do arquivo real (docs/04 4-D bis: 27 colunas, as 25 da
/// Q37 mais <c>Entrada3</c> e <c>Saída3</c>; uma linha por dia). Só nomes e matrículas de teste.
/// </summary>
internal static class PlanilhaPonto
{
    public static readonly string[] Titulos =
    [
        "Posto de Serviço", "Colaborador", "Matrícula", "Cargo", "Dia", "Competência", "Posto do Ponto", "Jornada", "Origem",
        "Entrada1", "Saída1", "Entrada2", "Saída2", "Entrada3", "Saída3", "Carga", "Normais", "Saldo", "Extra 1",
        "% Extra 1", "Extra 2", "% Extra 2", "Extra 3", "% Extra 3", "Adicional", "Total Extra", "Observações",
    ];

    /// <summary>O layout da Q37 (25 colunas, sem o terceiro par).</summary>
    public static readonly string[] SemTerceiroPar = ["Entrada3", "Saída3"];

    public const string JornadaPadrao = "REC - 08H00 ÀS 17H00";

    /// <summary>
    /// Uma linha na ordem de <see cref="Titulos"/>. <paramref name="carga"/> nulo vira "08:00" (o C# não aceita padrão
    /// não nulo em parâmetro <c>object</c>); para a <c>Carga</c> vazia do arquivo real, passe <c>""</c> ou <c>"''"</c>.
    /// As colunas sempre vazias no arquivo real (Extra, % Extra, Adicional) saem como <c>""</c>.
    /// </summary>
    public static object?[] Dia(
        string? nome, object? matricula, object? data,
        object? e1 = null, object? s1 = null, object? e2 = null, object? s2 = null,
        object? carga = null, object? normais = null, object? saldo = null, object? totalExtra = null, object? obs = null,
        object? e3 = null, object? s3 = null, string jornada = JornadaPadrao, string origem = "Relógio") =>
    [
        "POSTO FICTICIO", nome, matricula, "Recepcionista", "SEG", data, "POSTO FICTICIO", jornada, origem,
        e1, s1, e2, s2, e3, s3, carga ?? "08:00", normais, saldo, "", "", "", "", "", "", "", totalExtra, obs,
    ];

    /// <summary>Dia trabalhado completo (08:00–12:00, 13:00–17:00), com a data em texto dd/mm/aaaa.</summary>
    public static object?[] Trabalhado(string nome, object? matricula, DateOnly data) =>
        Dia(nome, matricula, data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
            e1: "08:00", s1: "12:00", e2: "13:00", s2: "17:00", carga: "08:00", normais: "08:00", saldo: "00:00", totalExtra: "00:00");

    public static byte[] Gerar(IEnumerable<object?[]> linhas) => Gerar(Titulos, linhas);

    /// <summary>Sem as colunas <paramref name="semColunas"/> (título e célula de cada linha), ex.: o layout da Q37.</summary>
    public static byte[] Gerar(IEnumerable<object?[]> linhas, IReadOnlyCollection<string> semColunas)
    {
        var manter = Enumerable.Range(0, Titulos.Length).Where(i => !semColunas.Contains(Titulos[i])).ToArray();
        return Gerar(
            manter.Select(i => Titulos[i]).ToList(),
            linhas.Select(l => l.Length == 0 ? l : manter.Select(i => i < l.Length ? l[i] : null).ToArray()));
    }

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
                    case long n:
                        celula.Value = (double)n; // matrícula de 10 dígitos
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
