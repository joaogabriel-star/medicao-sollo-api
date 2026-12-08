using MedicaoSollo.Infrastructure.Importacao;

namespace MedicaoSollo.Api.ComandosLocais;

/// <summary>
/// "-- juntar-pdf &lt;saida&gt; &lt;entradas...&gt;" (Q31): junta os PDFs na ordem em que foram passados. Roda antes de a
/// API montar qualquer coisa (sem banco, sem segredos). A tela mostra só posições e contagens de páginas, nunca nomes.
/// </summary>
public static class ComandoJuntarPdf
{
    public const string Nome = "juntar-pdf";

    private const string Uso =
        "Uso: -- juntar-pdf <saida.pdf> <entrada1.pdf> <entrada2.pdf> [...]  (as entradas ficam na ordem em que forem passadas)";

    /// <summary>O que vem depois de "juntar-pdf": a saída e as entradas, na ordem. Null se faltar algo.</summary>
    public static (string Saida, IReadOnlyList<string> Entradas)? LerArgumentos(IReadOnlyList<string> args)
    {
        var posicao = args.ToList().FindIndex(a => string.Equals(a, Nome, StringComparison.OrdinalIgnoreCase));
        if (posicao < 0)
        {
            return null;
        }

        var resto = args.Skip(posicao + 1).ToList();
        return resto.Count < 3 ? null : (resto[0], resto.Skip(1).ToList());
    }

    public static int Executar(IReadOnlyList<string> args)
    {
        var lidos = LerArgumentos(args);
        if (lidos is null)
        {
            Console.Error.WriteLine(Uso);
            return 1;
        }

        var (saidaInformada, entradasInformadas) = lidos.Value;

        try
        {
            var saida = Path.GetFullPath(saidaInformada);
            var entradas = entradasInformadas.Select(Path.GetFullPath).ToList();
            JuntadorPdf.ExigirSaidaSegura(saida, entradas);

            for (var i = 0; i < entradas.Count; i++)
            {
                if (!File.Exists(entradas[i]))
                {
                    throw new InvalidOperationException($"A entrada {i + 1} não existe. Nada foi gravado.");
                }
            }

            var resultado = JuntadorPdf.Juntar(entradas.Select(File.ReadAllBytes).ToList());

            Directory.CreateDirectory(Path.GetDirectoryName(saida)!);
            var temporario = saida + ".tmp";
            File.WriteAllBytes(temporario, resultado.Pdf);
            File.Move(temporario, saida, overwrite: true);

            var inicio = 1;
            for (var i = 0; i < resultado.PaginasPorEntrada.Count; i++)
            {
                var paginas = resultado.PaginasPorEntrada[i];
                Console.WriteLine($"Entrada {i + 1}: {paginas} página(s) -> páginas {inicio} a {inicio + paginas - 1} do PDF gerado.");
                inicio += paginas;
            }

            Console.WriteLine($"PDF gerado com {resultado.TotalPaginas} páginas.");
            return 0;
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
        catch (IOException ex)
        {
            Console.Error.WriteLine($"Erro de arquivo ({ex.GetType().Name}). Nada foi gravado.");
            return 1;
        }
        catch (UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Sem permissão para ler uma entrada ou gravar a saída. Nada foi gravado.");
            return 1;
        }
    }
}
