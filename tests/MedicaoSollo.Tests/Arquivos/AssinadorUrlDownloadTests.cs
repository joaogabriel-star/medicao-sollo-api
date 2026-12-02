using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Infrastructure.Armazenamento;
using Microsoft.Extensions.Options;

namespace MedicaoSollo.Tests.Arquivos;

/// <summary>Token das URLs temporárias de download (sem banco).</summary>
public sealed class AssinadorUrlDownloadTests
{
    private const string Chave = "chave-de-teste-com-mais-de-32-bytes-0123456789";
    private static readonly DateTimeOffset Agora = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private static AssinadorUrlDownload Criar(string chave = Chave) =>
        new(Options.Create(new OpcoesArmazenamento { Pasta = "nao-usada", ChaveUrl = chave }));

    [Fact]
    public void Token_valido_devolve_o_arquivo_e_o_usuario()
    {
        var arquivoId = Guid.CreateVersion7();
        var usuarioId = Guid.CreateVersion7();
        var token = Criar().Gerar(arquivoId, usuarioId, Agora.AddMinutes(5));

        Criar().TentarValidar(token, Agora, out var arquivoLido, out var usuarioLido).ShouldBeTrue();
        arquivoLido.ShouldBe(arquivoId);
        usuarioLido.ShouldBe(usuarioId);
    }

    [Fact]
    public void Token_vale_ate_o_segundo_anterior_a_expiracao()
    {
        var expiraEm = Agora.AddMinutes(5);
        var token = Criar().Gerar(Guid.CreateVersion7(), Guid.CreateVersion7(), expiraEm);

        Criar().TentarValidar(token, expiraEm.AddSeconds(-1), out _, out _).ShouldBeTrue();
        Criar().TentarValidar(token, expiraEm, out _, out _).ShouldBeFalse();
        Criar().TentarValidar(token, expiraEm.AddHours(1), out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void Trocar_o_conteudo_e_manter_a_assinatura_e_recusado()
    {
        var assinador = Criar();
        var tokenA = assinador.Gerar(Guid.CreateVersion7(), Guid.CreateVersion7(), Agora.AddMinutes(5));
        var tokenB = assinador.Gerar(Guid.CreateVersion7(), Guid.CreateVersion7(), Agora.AddMinutes(5));

        // Conteúdo do B com a assinatura do A: tentativa de abrir outro arquivo com um link válido.
        var adulterado = $"{tokenB.Split('.')[0]}.{tokenA.Split('.')[1]}";

        assinador.TentarValidar(adulterado, Agora, out var arquivoId, out _).ShouldBeFalse();
        arquivoId.ShouldBe(Guid.Empty);
    }

    [Fact]
    public void Token_de_outra_chave_e_recusado()
    {
        var token = Criar("outra-chave-com-mais-de-32-bytes-abcdefghijklmn").Gerar(Guid.CreateVersion7(), Guid.CreateVersion7(), Agora.AddMinutes(5));

        Criar().TentarValidar(token, Agora, out _, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("a.b.c")]
    [InlineData("!!!.???")]
    [InlineData("AAAA.AAAA")]
    public void Lixo_e_recusado(string? token)
    {
        Criar().TentarValidar(token, Agora, out _, out _).ShouldBeFalse();
    }
}
