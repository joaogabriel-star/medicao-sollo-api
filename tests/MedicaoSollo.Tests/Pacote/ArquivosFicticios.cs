using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MedicaoSollo.Tests.Pacote;

/// <summary>Arquivos sintéticos para os testes do pacote do dia 28 (nada real; gerados aqui).</summary>
internal static class ArquivosFicticios
{
    /// <summary>PDF válido com uma página por texto.</summary>
    public static byte[] Pdf(params string[] textos)
    {
        var builder = new PdfDocumentBuilder();
        var fonte = builder.AddStandard14Font(Standard14Font.Helvetica);
        foreach (var texto in textos)
        {
            builder.AddPage(PageSize.A4).AddText(texto, 12, new PdfPoint(50, 700), fonte);
        }

        return builder.Build();
    }

    /// <summary>PNG válido (RGB cinza), com CRC e zlib corretos.</summary>
    public static byte[] Png(int largura, int altura)
    {
        using var saida = new MemoryStream();
        saida.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        var ihdr = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0), largura);
        BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), altura);
        ihdr[8] = 8; // bits por canal
        ihdr[9] = 2; // RGB
        Chunk(saida, "IHDR", ihdr);

        using var comprimido = new MemoryStream();
        using (var zlib = new ZLibStream(comprimido, CompressionLevel.Optimal, leaveOpen: true))
        {
            var linha = new byte[1 + (largura * 3)];
            Array.Fill(linha, (byte)200);
            linha[0] = 0; // filtro "nenhum"
            for (var y = 0; y < altura; y++)
            {
                zlib.Write(linha);
            }
        }

        Chunk(saida, "IDAT", comprimido.ToArray());
        Chunk(saida, "IEND", []);
        return saida.ToArray();
    }

    /// <summary>
    /// Só o cabeçalho de um JPEG (SOI, SOF0 com as dimensões, EOI): basta para o PdfPig embutir a imagem e para contar
    /// páginas. Um visualizador não a desenharia, o que não importa aqui.
    /// </summary>
    public static byte[] JpegCabecalho(int largura, int altura) =>
    [
        0xFF, 0xD8,
        0xFF, 0xC0, 0x00, 0x11, 0x08, (byte)(altura >> 8), (byte)altura, (byte)(largura >> 8), (byte)largura,
        0x03, 0x01, 0x22, 0x00, 0x02, 0x11, 0x01, 0x03, 0x11, 0x01,
        0xFF, 0xD9,
    ];

    /// <summary>Texto da página sem espaços (a extração do PdfPig pode juntar ou separar palavras).</summary>
    public static string TextoSemEspaco(Page pagina) => pagina.Text.Replace(" ", string.Empty);

    public static IReadOnlyList<string> TextosDasPaginas(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return documento.GetPages().Select(TextoSemEspaco).ToList();
    }

    private static void Chunk(Stream saida, string tipo, byte[] dados)
    {
        var tamanho = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(tamanho, dados.Length);
        saida.Write(tamanho);
        var bytesTipo = Encoding.ASCII.GetBytes(tipo);
        saida.Write(bytesTipo);
        saida.Write(dados);
        var crc = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(crc, Crc32([.. bytesTipo, .. dados]));
        saida.Write(crc);
    }

    private static uint Crc32(byte[] bytes)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            c ^= b;
            for (var k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }
        }

        return c ^ 0xFFFFFFFFu;
    }
}
