namespace MedicaoSollo.Infrastructure.Pacote;

/// <summary>
/// M4 (PDF final da medição): saída só de escrita que guarda os bytes num buffer em memória até o chamador repassá-los
/// (<see cref="RepassarAsync"/>) para o destino de verdade, de forma assíncrona. Serve para escrever na resposta HTTP
/// enquanto o PDF é gerado (a Railway fecha a requisição que fica 5 minutos sem bytes), sem escrita síncrona no corpo
/// da resposta (o Kestrel a proíbe). O buffer guarda no máximo o que um documento gera (anexos de até 10 MB).
/// Sem posicionamento: o PdfPig então escreve direto, sem ler de volta.
/// </summary>
public sealed class FluxoRepasse : Stream
{
    private readonly MemoryStream _buffer = new();

    /// <summary>Bytes já repassados ao destino.</summary>
    public long Repassados { get; private set; }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => Repassados + _buffer.Length;
        set => throw new NotSupportedException();
    }

    /// <summary>Copia o que está no buffer para <paramref name="destino"/>, esvazia o buffer e descarrega o destino.</summary>
    public async Task RepassarAsync(Stream destino, CancellationToken ct)
    {
        if (_buffer.Length == 0)
        {
            return;
        }

        await destino.WriteAsync(_buffer.GetBuffer().AsMemory(0, (int)_buffer.Length), ct);
        await destino.FlushAsync(ct);
        Repassados += _buffer.Length;
        _buffer.SetLength(0);
    }

    public override void Write(byte[] buffer, int offset, int count) => _buffer.Write(buffer, offset, count);

    public override void Write(ReadOnlySpan<byte> buffer) => _buffer.Write(buffer);

    public override void WriteByte(byte value) => _buffer.WriteByte(value);

    public override void Flush()
    {
        // Nada: o repasse é explícito (assíncrono).
    }

    public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _buffer.Dispose();
        }

        base.Dispose(disposing);
    }
}
