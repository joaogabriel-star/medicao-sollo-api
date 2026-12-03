using MedicaoSollo.Inspecao;

// Inspeção ESTRUTURAL dos arquivos reais em dados-locais/ (etapa 2, passo 3).
// Regra: nada de dados pessoais na saída. Só títulos de coluna, números de linha e de página,
// contagens, tipos e coordenadas. Em caso de erro, só o tipo da exceção (a mensagem poderia citar conteúdo).
//
// Uso, na raiz do repositório:
//   dotnet run --project tools/MedicaoSollo.Inspecao
//   dotnet run --project tools/MedicaoSollo.Inspecao -- <planilha.xlsx> <ponto.pdf>

var planilha = args.Length > 0 ? args[0] : Path.Combine("dados-locais", "2026-08", "planilha.xlsx");
var pdf = args.Length > 1 ? args[1] : Path.Combine("dados-locais", "2026-08", "ponto.pdf");

Executar("PLANILHA", planilha, InspecaoPlanilha.Executar);
Console.WriteLine();
Executar("PDF", pdf, InspecaoPdf.Executar);

static void Executar(string titulo, string caminho, Action<string> inspecao)
{
    Console.WriteLine($"==================== {titulo} ====================");
    if (!File.Exists(caminho))
    {
        Console.WriteLine($"Arquivo não encontrado: {caminho}");
        return;
    }

    Console.WriteLine($"Tamanho: {new FileInfo(caminho).Length:N0} bytes");
    try
    {
        inspecao(caminho);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"FALHA na inspeção: {ex.GetType().Name} (mensagem omitida de propósito)");
    }
}
