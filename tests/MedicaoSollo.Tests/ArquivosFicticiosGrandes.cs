using System.Security.Cryptography;
using System.Text;

namespace MedicaoSollo.Tests;

/// <summary>
/// Conteúdo grande e fictício (centenas de MB) gerado sob demanda, sem ocupar memória: um cabeçalho seguido de bytes
/// determinísticos (o byte da posição p é p mod 251). Duas instâncias com o mesmo tamanho têm o mesmo conteúdo.
/// </summary>
public sealed class ConteudoFicticio(long tamanho, byte[] cabecalho) : Stream
{
    private long _posicao;

    public static ConteudoFicticio Pdf(long tamanho) => new(tamanho, "%PDF-1.7\n% arquivo grande ficticio\n"u8.ToArray());

    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => tamanho;

    public override long Position
    {
        get => _posicao;
        set => _posicao = value;
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var n = (int)Math.Min(count, tamanho - _posicao);
        for (var i = 0; i < n; i++)
        {
            var p = _posicao + i;
            buffer[offset + i] = p < cabecalho.Length ? cabecalho[p] : (byte)(p % 251);
        }

        _posicao += Math.Max(n, 0);
        return Math.Max(n, 0);
    }

    public override long Seek(long offset, SeekOrigin origin) => _posicao = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _posicao + offset,
        _ => tamanho + offset,
    };

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <summary>SHA-256 do conteúdo, lido em blocos.</summary>
    public static string Sha256(Stream conteudo)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024];
        int lidos;
        while ((lidos = conteudo.Read(buffer, 0, buffer.Length)) > 0)
        {
            hash.AppendData(buffer, 0, lidos);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}

/// <summary>Conta os bytes lidos de outro fluxo (para provar que um PDF grande não é lido inteiro).</summary>
public sealed class FluxoContador(Stream interno, bool posicionavel = true) : Stream
{
    public long BytesLidos { get; private set; }

    public override bool CanRead => true;
    public override bool CanSeek => posicionavel;
    public override bool CanWrite => false;
    public override long Length => posicionavel ? interno.Length : throw new NotSupportedException();

    public override long Position
    {
        get => posicionavel ? interno.Position : throw new NotSupportedException();
        set
        {
            if (!posicionavel)
            {
                throw new NotSupportedException();
            }

            interno.Position = value;
        }
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        var lidos = interno.Read(buffer, offset, count);
        BytesLidos += lidos;
        return lidos;
    }

    public override long Seek(long offset, SeekOrigin origin) =>
        posicionavel ? interno.Seek(offset, origin) : throw new NotSupportedException();

    public override void Flush()
    {
    }

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            interno.Dispose();
        }

        base.Dispose(disposing);
    }
}

/// <summary>
/// PDF válido escrito à mão, direto no disco: <paramref name="paginas"/> páginas com uma palavra cada ("Pagina1", ...) e,
/// depois delas, um objeto de enchimento NÃO usado por nenhuma página, com <paramref name="bytesEnchimento"/> bytes.
/// Com a tabela xref correta, um leitor que respeita o formato não precisa ler o enchimento.
/// </summary>
public static class PdfFicticioGrande
{
    public static void Escrever(string caminho, int paginas, long bytesEnchimento)
    {
        using var arquivo = new FileStream(caminho, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1024 * 1024);
        var offsets = new List<long>();

        void Texto(string s)
        {
            var bytes = Encoding.ASCII.GetBytes(s);
            arquivo.Write(bytes, 0, bytes.Length);
        }

        void Objeto(string corpo)
        {
            offsets.Add(arquivo.Position);
            Texto($"{offsets.Count} 0 obj\n{corpo}\nendobj\n");
        }

        Texto("%PDF-1.7\n");

        // 1: catálogo, 2: árvore de páginas, 3: fonte; depois, por página: a página e o conteúdo.
        var primeiraPagina = 4;
        var kids = string.Join(" ", Enumerable.Range(0, paginas).Select(i => $"{primeiraPagina + (2 * i)} 0 R"));
        Objeto("<< /Type /Catalog /Pages 2 0 R >>");
        Objeto($"<< /Type /Pages /Kids [{kids}] /Count {paginas} >>");
        Objeto("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        for (var i = 1; i <= paginas; i++)
        {
            var numeroConteudo = primeiraPagina + (2 * (i - 1)) + 1;
            Objeto($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 3 0 R >> >> /Contents {numeroConteudo} 0 R >>");
            var conteudo = $"BT /F1 12 Tf 50 700 Td (Pagina{i}) Tj ET";
            Objeto($"<< /Length {conteudo.Length} >>\nstream\n{conteudo}\nendstream");
        }

        // Enchimento: um stream enorme que nenhuma página referencia.
        offsets.Add(arquivo.Position);
        Texto($"{offsets.Count} 0 obj\n<< /Length {bytesEnchimento} >>\nstream\n");
        var bloco = new byte[1024 * 1024];
        for (var restante = bytesEnchimento; restante > 0; restante -= bloco.Length)
        {
            arquivo.Write(bloco, 0, (int)Math.Min(bloco.Length, restante));
        }

        Texto("\nendstream\nendobj\n");

        var xref = arquivo.Position;
        Texto($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            Texto($"{offset:D10} 00000 n \n");
        }

        Texto($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
    }
}
