using ClosedXML.Excel;

namespace MedicaoSollo.Tests.Importacao.Planilha;

/// <summary>
/// Monta, em memória, uma planilha no layout da Sollo com dados FICTÍCIOS (D8). Diferenças de propósito em relação a
/// agosto, para provar que o leitor acha tudo pelo título: uma aba antes ("Capa"), duas linhas de título acima do
/// cabeçalho (cabeçalho na linha 3), colunas em outra ordem e uma coluna nova no meio.
/// <code>
/// linha 4: ALFA  matrícula numérica 123; NÃO OPTANTE; VA e total do posto preenchidos
/// linha 5: BETA  matrícula "A-77"; admissão escrita como texto; 2 faltas e 1 cobertura; VT "12,34" (texto); observação
/// linha 6: GAMA  falta "um" (inválido); demissão em setembro (fora da competência); VT 15,5 (número)
/// linha 7: vazia
/// linha 8: alfa  mesmo nome da linha 4 em minúsculas; VT "SIM" (inválido)
/// linha 9: totais (sem nome)
/// </code>
/// </summary>
internal static class GeradorPlanilhaFicticia
{
    public const string NomeAlfa = "ALFA FICTICIA DE TESTE M.";
    public const string NomeBeta = "BETA EXEMPLAR DOS TESTES R.";
    public const string NomeGama = "GAMA FICTICIO DE TESTE S.";
    public const string ObservacaoBeta = "TEXTO FICTICIO DE OBSERVACAO";

    private static readonly string[] Titulos =
    [
        "N°", "NOME", "COLUNA NOVA DA SOLLO", "CARGO", "MATRÍCULA", "DATA DE ADMISSÃO", "DATA DE DEMISSÃO",
        "FALTA (DIA)", "FALTA (HORA)", "FALTA (MINUTO)", "COBERTURA", "OPTANTE DE VT (SIM OU NÃO)",
        "VALOR DO VA (DIA)", "VALOR TOTAL DO VA", "OBSERVAÇÃO", "MÊS DE REFERÊNCIA", "TOTAL DO POSTO",
    ];

    public static MemoryStream Gerar(bool comCabecalho = true, string? semColuna = null)
    {
        using var livro = new XLWorkbook();
        livro.AddWorksheet("Capa").Cell(1, 1).Value = "RESUMO FICTICIO";

        var aba = livro.AddWorksheet("Medição Teste");
        aba.Cell(1, 1).Value = "MEDIÇÃO FICTÍCIA";
        aba.Cell(2, 1).Value = "CONTRATO DE TESTE";

        var titulos = Titulos.Where(t => t != semColuna).ToList();
        if (comCabecalho)
        {
            for (var i = 0; i < titulos.Count; i++)
            {
                aba.Cell(3, i + 1).Value = titulos[i];
            }
        }

        void Linha(int linha, params (string Titulo, XLCellValue Valor)[] celulas)
        {
            foreach (var (titulo, valor) in celulas)
            {
                var coluna = titulos.IndexOf(titulo);
                if (coluna >= 0)
                {
                    aba.Cell(linha, coluna + 1).Value = valor;
                }
            }
        }

        var agosto = new DateTime(2026, 8, 1);

        Linha(4, ("N°", "1"), ("NOME", NomeAlfa), ("COLUNA NOVA DA SOLLO", "X"), ("CARGO", "ASSISTENTE ADMINISTRATIVO I"),
            ("MATRÍCULA", 123d), ("DATA DE ADMISSÃO", new DateTime(2025, 1, 10)), ("OPTANTE DE VT (SIM OU NÃO)", "NÃO OPTANTE "),
            ("VALOR DO VA (DIA)", 46.38), ("VALOR TOTAL DO VA", 1020.36), ("MÊS DE REFERÊNCIA", agosto), ("TOTAL DO POSTO", 5000.5));

        Linha(5, ("N°", "2"), ("NOME", NomeBeta), ("CARGO", "TEC SECRETARIADO"), ("MATRÍCULA", "A-77"),
            ("DATA DE ADMISSÃO", "05/08/2026"), ("FALTA (DIA)", 2d), ("COBERTURA", 1d), ("OPTANTE DE VT (SIM OU NÃO)", "12,34"),
            ("OBSERVAÇÃO", ObservacaoBeta), ("MÊS DE REFERÊNCIA", agosto));

        Linha(6, ("N°", "3"), ("NOME", NomeGama), ("CARGO", "RECEPCIONISTA"), ("MATRÍCULA", 456d),
            ("DATA DE ADMISSÃO", new DateTime(2024, 3, 1)), ("DATA DE DEMISSÃO", new DateTime(2026, 9, 5)),
            ("FALTA (DIA)", "um"), ("OPTANTE DE VT (SIM OU NÃO)", 15.5), ("MÊS DE REFERÊNCIA", agosto));

        Linha(8, ("N°", "4"), ("NOME", NomeAlfa.ToLowerInvariant()), ("CARGO", "RECEPCIONISTA"),
            ("DATA DE ADMISSÃO", new DateTime(2023, 5, 2)), ("OPTANTE DE VT (SIM OU NÃO)", "SIM"), ("MÊS DE REFERÊNCIA", agosto));

        Linha(9, ("TOTAL DO POSTO", 99999d));

        var fluxo = new MemoryStream();
        livro.SaveAs(fluxo);
        fluxo.Position = 0;
        return fluxo;
    }
}
