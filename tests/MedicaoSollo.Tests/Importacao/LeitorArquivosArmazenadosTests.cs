using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Importacao.Processador;

namespace MedicaoSollo.Tests.Importacao;

/// <summary>
/// docs/02 3.5 (08/12): PDF único de até 300 MB. O processamento não pode copiar o PDF inteiro para a memória
/// (a Railway dá 0,5 a 1 GB por serviço nos planos Free e Trial). PDF fictício escrito no disco temporário.
/// </summary>
public sealed class LeitorArquivosArmazenadosTests : IDisposable
{
    private const long Megabyte = 1024 * 1024;
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), $"leitor-pdf-{Guid.NewGuid():N}");

    public LeitorArquivosArmazenadosTests() => Directory.CreateDirectory(_pasta);

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    /// <summary>Armazenamento que entrega o arquivo do disco através de um <see cref="FluxoContador"/>.</summary>
    private sealed class ArmazenamentoContador(string caminho, bool posicionavel) : IArmazenamentoArquivos
    {
        public FluxoContador? Ultimo { get; private set; }

        public Task GravarAsync(string destino, Stream conteudo, CancellationToken ct) => throw new NotSupportedException();

        public Task<Stream?> AbrirLeituraAsync(string origem, CancellationToken ct)
        {
            Ultimo = new FluxoContador(File.OpenRead(caminho), posicionavel);
            return Task.FromResult<Stream?>(Ultimo);
        }
    }

    private static ArquivoImportado Ponto(long tamanho) => new()
    {
        Tipo = TipoArquivo.PontoPdf,
        NomeOriginal = "ponto.pdf",
        CaminhoStorage = "contrato/competencia/ponto.pdf",
        Sha256 = new string('0', 64),
        TamanhoBytes = tamanho,
    };

    [Fact]
    public async Task Pdf_acima_de_100_MB_e_lido_sem_ler_o_arquivo_inteiro()
    {
        var caminho = Path.Combine(_pasta, "grande.pdf");
        PdfFicticioGrande.Escrever(caminho, paginas: 3, bytesEnchimento: 150 * Megabyte);
        var tamanho = new FileInfo(caminho).Length;
        tamanho.ShouldBeGreaterThan(100 * Megabyte);
        var armazenamento = new ArmazenamentoContador(caminho, posicionavel: true);

        var resultado = await new LeitorArquivosArmazenados(armazenamento).LerPontoAsync(Ponto(tamanho), CancellationToken.None);

        resultado.TotalPaginas.ShouldBe(3);
        // A cópia antiga para a memória lia os 150 MB; o PdfPig, lendo do arquivo, pula o enchimento.
        armazenamento.Ultimo.ShouldNotBeNull().BytesLidos.ShouldBeLessThan(5 * Megabyte);
    }

    [Fact]
    public async Task Fluxo_nao_posicionavel_vira_arquivo_temporario_apagado_no_fim()
    {
        var caminho = Path.Combine(_pasta, "pequeno.pdf");
        PdfFicticioGrande.Escrever(caminho, paginas: 2, bytesEnchimento: Megabyte);
        var temporariosAntes = Directory.GetFiles(Path.GetTempPath(), "ponto-*.pdf").Length;

        var resultado = await new LeitorArquivosArmazenados(new ArmazenamentoContador(caminho, posicionavel: false))
            .LerPontoAsync(Ponto(new FileInfo(caminho).Length), CancellationToken.None);

        resultado.TotalPaginas.ShouldBe(2);
        Directory.GetFiles(Path.GetTempPath(), "ponto-*.pdf").Length.ShouldBeLessThanOrEqualTo(temporariosAntes);
    }
}
