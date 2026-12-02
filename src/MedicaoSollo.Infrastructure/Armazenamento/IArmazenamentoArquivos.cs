namespace MedicaoSollo.Infrastructure.Armazenamento;

/// <summary>
/// Onde os arquivos ficam guardados (D23: portabilidade). No desenvolvimento, uma pasta local fora do
/// repositório (<see cref="PastaLocalArmazenamento"/>); no deploy (etapa 6), um bucket privado.
/// O conteúdo é gravado byte a byte como chegou: o PDF de ponto nunca é alterado (D1).
/// </summary>
public interface IArmazenamentoArquivos
{
    /// <summary>Grava o conteúdo em <paramref name="caminho"/> (relativo). Falha se o caminho já existir.</summary>
    Task GravarAsync(string caminho, Stream conteudo, CancellationToken ct);

    /// <summary>Abre o arquivo para leitura, ou devolve null se ele não existir.</summary>
    Task<Stream?> AbrirLeituraAsync(string caminho, CancellationToken ct);
}
