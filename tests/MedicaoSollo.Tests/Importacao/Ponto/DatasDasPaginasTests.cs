using MedicaoSollo.Infrastructure.Importacao.Ponto;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MedicaoSollo.Tests.Importacao.Ponto;

/// <summary>
/// PUT da página anexa sem <c>datas</c> (coordenação, 09/12): lê só as páginas do item e tira as datas escritas nelas,
/// com o mesmo critério do processamento. PDF fictício gerado no teste.
/// </summary>
public sealed class DatasDasPaginasTests
{
    private static MemoryStream Pdf(params string[] textos)
    {
        var construtor = new PdfDocumentBuilder();
        var fonte = construtor.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var texto in textos)
        {
            construtor.AddPage(PageSize.A4).AddText(texto, 12, new PdfPoint(50, 700), fonte);
        }

        return new MemoryStream(construtor.Build());
    }

    [Fact]
    public void Le_so_as_paginas_pedidas_e_ignora_as_fora_do_arquivo()
    {
        using var pdf = Pdf("Atestado 04/11/2026", "Afastamento de 18/11 a 19/11", "Outro 25/11");

        var paginas = ExtratorPdfPonto.Extrair(pdf, [2, 2, 9]);

        paginas.Select(p => p.Numero).ToArray().ShouldBe(new[] { 2 });
        InterpretadorPonto.DatasDasPaginas(paginas).OrderBy(d => d.Dia).ToArray()
            .ShouldBe(new[] { new DiaMes(18, 11), new DiaMes(19, 11) });
    }

    [Fact]
    public void Item_de_varias_paginas_junta_as_datas()
    {
        using var pdf = Pdf("Atestado 04/11/2026", "sem data", "Outro 25/11");

        InterpretadorPonto.DatasDasPaginas(ExtratorPdfPonto.Extrair(pdf, [1, 2])).ShouldBe(new HashSet<DiaMes> { new(4, 11) });
    }
}
