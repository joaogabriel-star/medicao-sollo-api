namespace MedicaoSollo.Infrastructure.Pacote;

/// <summary>
/// M4 (PDF final da medição): saída só de escrita que guarda os bytes até o chamador repassá-los
/// (<see cref="RepassarAsync"/>) para o destino de verdade, de forma assíncrona. Serve para escrever na resposta HTTP
/// enquanto o PDF é gerado (a Railway fecha a requisição que fica 5 minutos sem bytes), sem escrita síncrona no corpo
/// da resposta (o Kestrel a proíbe). Sem posicionamento: o PdfPig então escreve direto, sem ler de volta.
/// <para>
/// O que espera o repasse (no máximo o que um documento gera) fica num arquivo temporário que se apaga ao fechar, não na
/// memória: com anexos de até 100 MB (17/12), um documento sozinho chegaria a 100 MB ou mais.
/// </para>
/// </summary>
public sealed class FluxoRepasse : Stream
{
    private const int TamanhoBuffer = 81920;
    private readonly FileStream _espera = new(
        Path.Combine(Path.GetTempPath(), $"repasse-{Guid.NewGuid():N}.tmp"),
        FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, TamanhoBuffer, FileOptions.DeleteOnClose | FileOptions.Asynchronous);

    /// <summary>Bytes já repassados ao destino.</summary>
    public long Repassados { get; private set; }

    /// <summary>Bytes que esperam o próximo repasse (os testes usam para conferir que o arquivo é esvaziado).</summary>
    public long EmEspera => _espera.Length;

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => Repassados + _espera.Length;
        set => throw new NotSupportedException();
    }

    /// <summary>Copia o que espera para <paramref name="destino"/>, esvazia o temporário e descarrega o destino.</summary>
    public async Task RepassarAsync(Stream destino, CancellationToken ct)
    {
        var tamanho = _espera.Length;
        if (tamanho == 0)
        {
            return;
        }

        await _espera.FlushAsync(ct);
        _espera.Position = 0;
        await _espera.CopyToAsync(destino, TamanhoBuffer, ct);
        await destino.FlushAsync(ct);
        Repassados += tamanho;
        _espera.SetLength(0);
        _espera.Position = 0;
    }

    public override void Write(byte[] buffer, int offset, int count) => _espera.Write(buffer, offset, count);

    public override void Write(ReadOnlySpan<byte> buffer) => _espera.Write(buffer);

    public override void WriteByte(byte value) => _espera.WriteByte(value);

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
            _espera.Dispose();
        }

        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await _espera.DisposeAsync();
        await base.DisposeAsync();
    }
}
