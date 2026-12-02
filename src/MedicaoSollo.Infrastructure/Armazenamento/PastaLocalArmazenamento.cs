using Microsoft.Extensions.Options;

namespace MedicaoSollo.Infrastructure.Armazenamento;

/// <summary>
/// Armazenamento numa pasta local (desenvolvimento). Grava primeiro num arquivo temporário e depois move,
/// para que um envio interrompido nunca deixe um arquivo pela metade no lugar definitivo.
/// </summary>
public sealed class PastaLocalArmazenamento : IArmazenamentoArquivos
{
    private const int TamanhoBuffer = 81920;
    private readonly string _raiz;

    public PastaLocalArmazenamento(IOptions<OpcoesArmazenamento> opcoes)
    {
        var raiz = Path.GetFullPath(opcoes.Value.Pasta);
        _raiz = Path.EndsInDirectorySeparator(raiz) ? raiz : raiz + Path.DirectorySeparatorChar;
    }

    public async Task GravarAsync(string caminho, Stream conteudo, CancellationToken ct)
    {
        var destino = Resolver(caminho);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        var temporario = $"{destino}.{Guid.NewGuid():N}.tmp";

        try
        {
            await using (var arquivo = new FileStream(temporario, FileMode.CreateNew, FileAccess.Write, FileShare.None, TamanhoBuffer, useAsync: true))
            {
                await conteudo.CopyToAsync(arquivo, ct);
                await arquivo.FlushAsync(ct);
            }

            File.Move(temporario, destino, overwrite: false);
        }
        catch
        {
            ApagarSemFalhar(temporario);
            throw;
        }
    }

    public Task<Stream?> AbrirLeituraAsync(string caminho, CancellationToken ct)
    {
        var origem = Resolver(caminho);
        if (!File.Exists(origem))
        {
            return Task.FromResult<Stream?>(null);
        }

        Stream leitura = new FileStream(origem, FileMode.Open, FileAccess.Read, FileShare.Read, TamanhoBuffer, useAsync: true);
        return Task.FromResult<Stream?>(leitura);
    }

    /// <summary>
    /// Converte o caminho relativo em absoluto e confere que ele continua dentro da pasta raiz.
    /// Os caminhos são gerados pela própria API, mas a conferência impede "..\" por engano ou ataque.
    /// </summary>
    private string Resolver(string caminho)
    {
        if (string.IsNullOrWhiteSpace(caminho) || Path.IsPathRooted(caminho))
        {
            throw new ArgumentException("O caminho do arquivo deve ser relativo à pasta de armazenamento.", nameof(caminho));
        }

        var completo = Path.GetFullPath(Path.Combine(_raiz, caminho));
        if (!completo.StartsWith(_raiz, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("O caminho do arquivo sai da pasta de armazenamento.", nameof(caminho));
        }

        return completo;
    }

    private static void ApagarSemFalhar(string caminho)
    {
        try
        {
            File.Delete(caminho);
        }
        catch (IOException)
        {
            // O temporário fica para trás; não é o arquivo definitivo.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
