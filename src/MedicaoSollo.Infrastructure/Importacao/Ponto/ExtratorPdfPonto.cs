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

            paginas.Add(new PaginaPdf(pagina.Number, pagina.Width, pagina.Height, horizontais, giradas));
        }

        return paginas;
    }
}
