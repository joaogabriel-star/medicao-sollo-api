namespace MedicaoSollo.Tests;

/// <summary>Raiz do repositório (a pasta do MedicaoSollo.sln), achada subindo a partir da pasta dos binários.</summary>
public static class Repositorio
{
    public static string Raiz { get; } = Encontrar();

    private static string Encontrar()
    {
        var pasta = new DirectoryInfo(AppContext.BaseDirectory);
        while (pasta is not null)
        {
            if (File.Exists(Path.Combine(pasta.FullName, "MedicaoSollo.sln")))
            {
                return pasta.FullName;
            }

            pasta = pasta.Parent;
        }

        return Directory.GetCurrentDirectory();
    }
}

/// <summary>
/// Arquivos reais em dados-locais/ (fora do Git, CLAUDE.md regra 2). Testes com eles só conferem CONTAGENS:
/// nada de nome, CPF ou texto em asserção, mensagem ou saída.
/// </summary>
public static class DadosLocais
{
    public const string PontoAgosto = "2026-08/ponto.pdf";
    public const string PlanilhaAgosto = "2026-08/planilha.xlsx";
    public const string PontoNovembro = "2026-11/ponto.pdf";
    public const string PlanilhaNovembro = "2026-11/planilha.xlsx";

    public static string Caminho(string relativo) =>
        Path.Combine(Repositorio.Raiz, "dados-locais", relativo.Replace('/', Path.DirectorySeparatorChar));

    public static bool Existe(string relativo) => File.Exists(Caminho(relativo));
}

/// <summary>[Fact] que aparece como "ignorado" (com motivo) quando algum dos arquivos reais não existe nesta máquina.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactSkipSemDadosLocaisAttribute : FactAttribute
{
    public FactSkipSemDadosLocaisAttribute(params string[] arquivos)
    {
        if (arquivos.FirstOrDefault(a => !DadosLocais.Existe(a)) is { } faltando)
        {
            Skip = $"Teste com arquivo real pulado: dados-locais/{faltando} não existe nesta máquina (os originais ficam fora do Git).";
        }
    }
}
