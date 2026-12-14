using System.Globalization;
using ClosedXML.Excel;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Pacote;

/// <summary>
/// O Excel do pacote do dia 28, no layout da Q36 (modelo "Planilha Ausências"): aba <c>Planilha Ausências</c>; A1 posto,
/// C1 prazo; A2 período de apuração; linha 3 vazia; cabeçalho na linha 4 (12 colunas); uma linha por registro a partir
/// da 5. Datas como data do Excel (dd/mm/aaaa). <c>Diferença salarial</c> fica vazia (é do DP). Gerado em memória: o mês
/// não passa de 5.000 linhas (docs/04 4-B).
/// </summary>
public static class RelatorioPacoteExcel
{
    public const string NomeAba = "Planilha Ausências";
    public const int LinhaCabecalho = 4;
    private const string FormatoData = "dd/mm/yyyy";

    public static readonly string[] Cabecalho =
    [
        "Matrícula Ausente", "Ausente", "Cargo", "Motivo", "Início Lançamento", "Fim Lançamento", "Substituto",
        "Matrícula Substituto", "Início Cobertura", "Fim Cobertura", "Dias", "Diferença salarial",
    ];

    private static readonly double[] Larguras = [16, 40, 30, 30, 16, 16, 40, 18, 16, 16, 8, 18];

    public static byte[] Gerar(MesCompetencia mes, IReadOnlyList<ItemPacote> itens)
    {
        using var livro = new XLWorkbook();
        var aba = livro.AddWorksheet(NomeAba);

        aba.Cell(1, 1).Value = "Posto: MINISTÉRIO DAS CIDADES";
        aba.Cell(1, 3).Value = "Enviar DP - até o dia 28";
        aba.Cell(2, 1).Value = $"Período de apuração: {Data(mes.PrimeiroDia)} A {Data(mes.UltimoDia)}";
        aba.Range(1, 1, 2, 3).Style.Font.Bold = true;

        for (var c = 0; c < Cabecalho.Length; c++)
        {
            var celula = aba.Cell(LinhaCabecalho, c + 1);
            celula.Value = Cabecalho[c];
            celula.Style.Font.Bold = true;
            celula.Style.Fill.BackgroundColor = XLColor.LightGray;
            celula.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
            aba.Column(c + 1).Width = Larguras[c];
        }

        var linha = LinhaCabecalho + 1;
        foreach (var item in itens)
        {
            // Textos sempre como texto (Value = string não vira fórmula nem número; a matrícula mantém os zeros).
            aba.Cell(linha, 1).Value = item.Matricula ?? string.Empty;
            aba.Cell(linha, 2).Value = item.NomeColaborador;
            aba.Cell(linha, 3).Value = item.Cargo ?? string.Empty;
            aba.Cell(linha, 4).Value = PacoteDia28.NomeTipo(item.TipoDocumento);
            DataNaCelula(aba.Cell(linha, 5), item.DataInicio);
            DataNaCelula(aba.Cell(linha, 6), item.DataFim);
            if (item.HouveCobertura)
            {
                aba.Cell(linha, 7).Value = item.NomeSubstituto ?? string.Empty;
                aba.Cell(linha, 8).Value = item.MatriculaSubstituto ?? string.Empty;
                DataNaCelula(aba.Cell(linha, 9), item.DataInicio);
                DataNaCelula(aba.Cell(linha, 10), item.DataFim);
            }

            // Múltiplo de 0,5: exato em double (o Excel guarda número como double de qualquer forma).
            aba.Cell(linha, 11).Value = (double)item.Dias;
            // Coluna 12 (Diferença salarial): vazia de propósito.
            linha++;
        }

        using var fluxo = new MemoryStream();
        livro.SaveAs(fluxo);
        return fluxo.ToArray();
    }

    private static void DataNaCelula(IXLCell celula, DateOnly data)
    {
        celula.Value = data.ToDateTime(TimeOnly.MinValue);
        celula.Style.DateFormat.Format = FormatoData;
    }

    private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
}
