using MedicaoSollo.Infrastructure.Armazenamento;
using Microsoft.Extensions.Options;

namespace MedicaoSollo.Tests.Arquivos;

/// <summary>Armazenamento em pasta local (usa só uma pasta temporária, sem banco).</summary>
public sealed class PastaLocalArmazenamentoTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "medicao-sollo-testes-pasta", Guid.NewGuid().ToString("N"));

    private PastaLocalArmazenamento Criar() =>
        new(Options.Create(new OpcoesArmazenamento { Pasta = _pasta, ChaveUrl = "nao-usada" }));

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    [Fact]
    public async Task Grava_e_le_o_mesmo_conteudo_sem_deixar_temporario()
    {
        var conteudo = Guid.NewGuid().ToByteArray();
        var armazenamento = Criar();

        await armazenamento.GravarAsync("contrato/competencia/arquivo.pdf", new MemoryStream(conteudo), CancellationToken.None);

        await using var leitura = await armazenamento.AbrirLeituraAsync("contrato/competencia/arquivo.pdf", CancellationToken.None);
        leitura.ShouldNotBeNull();
        using var copia = new MemoryStream();
        await leitura.CopyToAsync(copia);
        copia.ToArray().ShouldBe(conteudo);

        Directory.GetFiles(_pasta, "*", SearchOption.AllDirectories).Length.ShouldBe(1); // nenhum .tmp sobrando
    }

    [Fact]
    public async Task Arquivo_inexistente_devolve_null()
    {
        (await Criar().AbrirLeituraAsync("nao/existe.pdf", CancellationToken.None)).ShouldBeNull();
    }

    [Fact]
    public async Task Nao_sobrescreve_arquivo_existente()
    {
        var armazenamento = Criar();
        await armazenamento.GravarAsync("a/b.pdf", new MemoryStream([1, 2, 3]), CancellationToken.None);

        await Should.ThrowAsync<IOException>(() => armazenamento.GravarAsync("a/b.pdf", new MemoryStream([9]), CancellationToken.None));
        Directory.GetFiles(_pasta, "*", SearchOption.AllDirectories).Length.ShouldBe(1);
    }

    [Theory]
    [InlineData("../fora.pdf")]
    [InlineData("a/../../fora.pdf")]
    [InlineData("")]
    public async Task Caminho_fora_da_pasta_e_recusado(string caminho)
    {
        await Should.ThrowAsync<ArgumentException>(() => Criar().GravarAsync(caminho, new MemoryStream([1]), CancellationToken.None));
    }

    [Fact]
    public void Caminho_absoluto_e_recusado()
    {
        var absoluto = Path.Combine(Path.GetTempPath(), "fora.pdf");

        // AbrirLeituraAsync não é async: a exceção sai na hora, não dentro da Task.
        Should.Throw<ArgumentException>(() => { _ = Criar().AbrirLeituraAsync(absoluto, CancellationToken.None); });
    }
}
