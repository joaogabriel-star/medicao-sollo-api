using UglyToad.PdfPig;
using UglyToad.PdfPig.Writer;

namespace MedicaoSollo.Infrastructure.Importacao;

/// <summary>
/// Junta PDFs na ordem dada (Q31: ponto do efetivo + coberturas + atestados e declarações num PDF único), com o
/// <see cref="PdfMerger"/> do PdfPig. Só junta: não lê texto. Conta páginas (estrutura) para conferir o resultado.
/// Mensagens dizem a posição da entrada, nunca o nome do arquivo (nome de atestado pode ter nome de pessoa).
/// </summary>
public static class JuntadorPdf
{
    public const string PastaDadosLocais = "dados-locais";

    public sealed record Resultado(byte[] Pdf, IReadOnlyList<int> PaginasPorEntrada, int TotalPaginas);

    public static Resultado Juntar(IReadOnlyList<byte[]> entradas)
    {
        if (entradas.Count < 2)
        {
            throw new InvalidOperationException("Informe ao menos 2 PDFs de entrada.");
        }

        var paginas = new List<int>();
        for (var i = 0; i < entradas.Count; i++)
        {
            paginas.Add(ContarPaginas(entradas[i], $"A entrada {i + 1}"));
        }

        byte[] junto;
        try
        {
            junto = PdfMerger.Merge(entradas);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidOperationException($"O PdfPig não conseguiu juntar os arquivos ({ex.GetType().Name}). Nada foi gravado.");
        }

        var total = ContarPaginas(junto, "O PDF gerado");
        if (total != paginas.Sum())
        {
            throw new InvalidOperationException(
                $"O PDF gerado tem {total} páginas, mas as entradas somam {paginas.Sum()}. Nada foi gravado.");
        }

        return new Resultado(junto, paginas, total);
    }

    /// <summary>
    /// A saída é de dado real: termina em .pdf, não sobrescreve uma entrada, fora do OneDrive e, dentro de um repositório
    /// Git, só na pasta <c>dados-locais/</c> (que está no .gitignore). Caminhos já completos.
    /// </summary>
    public static void ExigirSaidaSegura(string saida, IEnumerable<string> entradas)
    {
        if (!string.Equals(Path.GetExtension(saida), ".pdf", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("A saída precisa terminar em .pdf.");
        }

        if (entradas.Any(e => string.Equals(e, saida, StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("A saída não pode ser um dos arquivos de entrada.");
        }

        var pastas = saida.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (pastas.Any(p => p.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException("A saída não pode ficar no OneDrive: dados reais não são sincronizados.");
        }

        for (var pasta = new DirectoryInfo(Path.GetDirectoryName(saida)!); pasta is not null; pasta = pasta.Parent)
        {
            var git = Path.Combine(pasta.FullName, ".git");
            if (!Directory.Exists(git) && !File.Exists(git))
            {
                continue;
            }

            var relativo = Path.GetRelativePath(pasta.FullName, saida);
            var primeira = relativo.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
            if (!string.Equals(primeira, PastaDadosLocais, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"A saída está dentro de um repositório Git. Grave em {PastaDadosLocais}/ (fora do Git), por exemplo {PastaDadosLocais}/2026-11/ponto.pdf.");
            }

            return;
        }
    }

    private static int ContarPaginas(byte[] pdf, string qual)
    {
        try
        {
            using var documento = PdfDocument.Open(pdf);
            return documento.NumberOfPages;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidOperationException($"{qual} não é um PDF legível ({ex.GetType().Name}). Nada foi gravado.");
        }
    }
}
