using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

/// <summary>
/// Camada 1 do leitor do ponto: PDF → páginas de palavras posicionadas. É a única classe que conhece o PdfPig.
/// Não interpreta nada; só desfaz o "negrito" do Tirvu e separa o texto girado.
/// </summary>
public static class ExtratorPdfPonto
{
    public static IReadOnlyList<PaginaPdf> Extrair(Stream pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        var paginas = new List<PaginaPdf>(documento.NumberOfPages);
        foreach (var pagina in documento.GetPages())
        {
            paginas.Add(Converter(pagina));
        }

        return paginas;
    }

    /// <summary>
    /// Só as páginas pedidas (1 a N; as fora do arquivo são ignoradas). Serve ao PUT da página anexa (v0.8), que lê as
    /// datas escritas nas páginas de um item sem percorrer o PDF inteiro.
    /// </summary>
    public static IReadOnlyList<PaginaPdf> Extrair(Stream pdf, IEnumerable<int> numeros)
    {
        using var documento = PdfDocument.Open(pdf);
        return numeros
            .Distinct()
            .Where(n => n >= 1 && n <= documento.NumberOfPages)
            .Order()
            .Select(n => Converter(documento.GetPage(n)))
            .ToList();
    }

    private static PaginaPdf Converter(Page pagina)
    {
        var horizontais = new List<PalavraPdf>();
        var giradas = new List<PalavraPdf>();
        foreach (var palavra in pagina.GetWords())
        {
            var caixa = palavra.BoundingBox;
            var convertida = new PalavraPdf(
                TextoPdf.Destriplicar(palavra.Text),
                Math.Round(caixa.Left, 1),
                Math.Round(caixa.Bottom, 1),
                Math.Round(caixa.Width, 1),
                Math.Round(caixa.Height, 1));

            (palavra.TextOrientation == TextOrientation.Horizontal ? horizontais : giradas).Add(convertida);
        }

        return new PaginaPdf(pagina.Number, pagina.Width, pagina.Height, horizontais, giradas);
    }
}
