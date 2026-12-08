using MedicaoSollo.Api.ComandosLocais;
using MedicaoSollo.Infrastructure.Importacao;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MedicaoSollo.Tests.Importacao;

/// <summary>Q31: "-- juntar-pdf" junta na ordem dada. PDFs fictícios gerados no teste (cada página leva só um rótulo, ex.: "A2").</summary>
public sealed class JuntadorPdfTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), $"juntar-pdf-{Guid.NewGuid():N}");

    public JuntadorPdfTests() => Directory.CreateDirectory(_pasta);

    public void Dispose() => Directory.Delete(_pasta, recursive: true);

    private static byte[] Pdf(string letra, int paginas)
    {
        var construtor = new PdfDocumentBuilder();
        var fonte = construtor.AddStandard14Font(Standard14Font.Helvetica);
        for (var i = 1; i <= paginas; i++)
        {
            construtor.AddPage(PageSize.A4).AddText($"{letra}{i}", 12, new PdfPoint(50, 700), fonte);
        }

        return construtor.Build();
    }

    private static List<string> Rotulos(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return documento.GetPages().Select(p => p.Text.Trim()).ToList();
    }

    [Fact]
    public void Junta_na_ordem_em_que_as_entradas_foram_passadas()
    {
        var resultado = JuntadorPdf.Juntar([Pdf("C", 3), Pdf("A", 2), Pdf("B", 1)]);

        Rotulos(resultado.Pdf).ShouldBe(new[] { "C1", "C2", "C3", "A1", "A2", "B1" });
        resultado.PaginasPorEntrada.ShouldBe(new[] { 3, 2, 1 });
        resultado.TotalPaginas.ShouldBe(6);
    }

    [Fact]
    public void Menos_de_duas_entradas_e_recusado()
    {
        Should.Throw<InvalidOperationException>(() => JuntadorPdf.Juntar([Pdf("A", 1)]))
            .Message.ShouldContain("ao menos 2");
    }

    [Fact]
    public void Entrada_que_nao_e_pdf_diz_a_posicao_sem_mostrar_o_conteudo()
    {
        var erro = Should.Throw<InvalidOperationException>(
            () => JuntadorPdf.Juntar([Pdf("A", 1), "Fulana Ficticia 123.456.789-XX"u8.ToArray()]));

        erro.Message.ShouldContain("entrada 2");
        erro.Message.ShouldNotContain("Fulana");
    }

    [Fact]
    public void Saida_no_repositorio_so_em_dados_locais()
    {
        var entrada = Path.Combine(_pasta, "a.pdf");

        Should.Throw<InvalidOperationException>(
                () => JuntadorPdf.ExigirSaidaSegura(Path.Combine(Repositorio.Raiz, "ponto.pdf"), [entrada]))
            .Message.ShouldContain("dados-locais/");
        Should.Throw<InvalidOperationException>(
            () => JuntadorPdf.ExigirSaidaSegura(Path.Combine(Repositorio.Raiz, "src", "dados-locais", "ponto.pdf"), [entrada]));

        Should.NotThrow(() => JuntadorPdf.ExigirSaidaSegura(
            Path.Combine(Repositorio.Raiz, "dados-locais", "2026-11", "ponto.pdf"), [entrada]));
        Should.NotThrow(() => JuntadorPdf.ExigirSaidaSegura(Path.Combine(_pasta, "saida.pdf"), [entrada]));
    }

    [Fact]
    public void Saida_sem_pdf_igual_a_uma_entrada_ou_no_onedrive_e_recusada()
    {
        var entrada = Path.Combine(_pasta, "a.pdf");

        Should.Throw<InvalidOperationException>(() => JuntadorPdf.ExigirSaidaSegura(Path.Combine(_pasta, "saida.txt"), [entrada]))
            .Message.ShouldContain(".pdf");
        Should.Throw<InvalidOperationException>(() => JuntadorPdf.ExigirSaidaSegura(entrada.ToUpperInvariant(), [entrada]))
            .Message.ShouldContain("entrada");
        Should.Throw<InvalidOperationException>(
                () => JuntadorPdf.ExigirSaidaSegura(Path.Combine(_pasta, "OneDrive - Empresa", "saida.pdf"), [entrada]))
            .Message.ShouldContain("OneDrive");
    }

    [Fact]
    public void Argumentos_trazem_a_saida_e_as_entradas_na_ordem()
    {
        var argumentos = ComandoJuntarPdf.LerArgumentos(["juntar-pdf", "saida.pdf", "c.pdf", "a.pdf", "b.pdf"]);
        argumentos.HasValue.ShouldBeTrue();
        var lidos = argumentos!.Value;

        lidos.Saida.ShouldBe("saida.pdf");
        lidos.Entradas.ShouldBe(new[] { "c.pdf", "a.pdf", "b.pdf" });
        ComandoJuntarPdf.LerArgumentos(["juntar-pdf", "saida.pdf", "a.pdf"]).ShouldBeNull();
        ComandoJuntarPdf.LerArgumentos(["seed"]).ShouldBeNull();
    }

    [Fact]
    public void Comando_grava_o_pdf_juntado_e_recusa_entrada_inexistente_sem_gravar()
    {
        var a = Path.Combine(_pasta, "a.pdf");
        var b = Path.Combine(_pasta, "b.pdf");
        File.WriteAllBytes(a, Pdf("A", 2));
        File.WriteAllBytes(b, Pdf("B", 1));
        var saida = Path.Combine(_pasta, "saida", "junto.pdf");

        ComandoJuntarPdf.Executar(["juntar-pdf", saida, b, a]).ShouldBe(0);
        Rotulos(File.ReadAllBytes(saida)).ShouldBe(new[] { "B1", "A1", "A2" });
        File.Exists(saida + ".tmp").ShouldBeFalse();

        var outra = Path.Combine(_pasta, "outra.pdf");
        ComandoJuntarPdf.Executar(["juntar-pdf", outra, a, Path.Combine(_pasta, "nao-existe.pdf")]).ShouldBe(1);
        File.Exists(outra).ShouldBeFalse();
    }
}
