using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Importacao.Processador;

/// <summary>
/// Passos 1 e 2 do processamento (docs/02 seção 3.6): ler o PDF único e a planilha guardados. Separado do
/// <see cref="ProcessadorCompetencia"/> para os testes trocarem a leitura por dados fictícios em memória.
/// </summary>
public interface ILeitorArquivosProcessamento
{
    /// <exception cref="FileNotFoundException">O arquivo não está no armazenamento.</exception>
    Task<ResultadoLeituraPonto> LerPontoAsync(ArquivoImportado pdf, CancellationToken ct);

    /// <exception cref="FileNotFoundException">O arquivo não está no armazenamento.</exception>
    Task<ResultadoLeituraPlanilha> LerPlanilhaAsync(ArquivoImportado planilha, MesCompetencia mes, CancellationToken ct);
}

/// <summary>
/// Lê do <see cref="IArmazenamentoArquivos"/>. PdfPig e ClosedXML precisam de um fluxo posicionável.
/// O PDF (até 300 MB) NÃO é copiado para a memória: o PdfPig lê direto do arquivo, página por página, e só o que cada
/// página usa entra na memória. Fluxo não posicionável (bucket, no futuro) vira arquivo temporário, apagado ao fechar.
/// A planilha (até 20 MB) continua indo para a memória.
/// </summary>
public sealed class LeitorArquivosArmazenados(IArmazenamentoArquivos armazenamento) : ILeitorArquivosProcessamento
{
    private const int TamanhoBuffer = 81920;

    public async Task<ResultadoLeituraPonto> LerPontoAsync(ArquivoImportado pdf, CancellationToken ct)
    {
        var origem = await armazenamento.AbrirLeituraAsync(pdf.CaminhoStorage, ct)
            ?? throw new FileNotFoundException("Arquivo não encontrado no armazenamento.");
        await using (origem)
        {
            if (origem.CanSeek)
            {
                return InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(origem));
            }

            await using var temporario = new FileStream(
                Path.Combine(Path.GetTempPath(), $"ponto-{Guid.NewGuid():N}.pdf"),
                FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, TamanhoBuffer, FileOptions.DeleteOnClose);
            await origem.CopyToAsync(temporario, ct);
            temporario.Position = 0;
            return InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(temporario));
        }
    }

    public async Task<ResultadoLeituraPlanilha> LerPlanilhaAsync(ArquivoImportado planilha, MesCompetencia mes, CancellationToken ct)
    {
        await using var conteudo = await AbrirAsync(planilha, ct);
        return LeitorPlanilha.Ler(conteudo, mes);
    }

    private async Task<MemoryStream> AbrirAsync(ArquivoImportado arquivo, CancellationToken ct)
    {
        await using var origem = await armazenamento.AbrirLeituraAsync(arquivo.CaminhoStorage, ct)
            ?? throw new FileNotFoundException("Arquivo não encontrado no armazenamento.");
        var memoria = new MemoryStream(capacity: (int)Math.Min(arquivo.TamanhoBytes, int.MaxValue));
        await origem.CopyToAsync(memoria, ct);
        memoria.Position = 0;
        return memoria;
    }
}
