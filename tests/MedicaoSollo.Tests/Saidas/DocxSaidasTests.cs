using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Saidas;

namespace MedicaoSollo.Tests.Saidas;

/// <summary>docs/04 4-G, Etapa 5: o .docx abre e tem as seções certas (sem e com modelo). Nomes fictícios.</summary>
public sealed class DocxSaidasTests
{
    private static readonly MesCompetencia Mes = MesCompetencia.De(2083, 11);
    private static readonly ColaboradorSaida Bruna = new(Guid.NewGuid(), "Bruna Ficticia B.", "B-01", "Recepcionista");

    private static ConteudoOficio Oficio() => new(Mes, "22/2025",
    [
        new SecaoOficioSaida(2, MontagemOficio.TituloSecao(2),
            [new ItemOficio([Guid.NewGuid()], RegraId.RegistroDevolvido, Bruna, [new DateOnly(2083, 11, 6)], "Registro devolvido", "Texto da seção 2.")]),
        new SecaoOficioSaida(3, MontagemOficio.TituloSecao(3),
            [new ItemOficio([Guid.NewGuid()], RegraId.Manual, null, [], "Item geral", "Texto da seção 3.")]),
    ]);

    [Fact]
    public void Oficio_sem_modelo_abre_com_cabecalho_em_branco_prazo_e_as_secoes_com_item()
    {
        var docx = DocxSaidas.Oficio(Oficio(), 7);
        var paragrafos = DocxSaidas.Paragrafos(docx);

        paragrafos.ShouldContain("OFÍCIO Nº ______/______");
        paragrafos.ShouldContain("Processo SEI nº ______________________");
        paragrafos.ShouldContain(p => p.StartsWith("Brasília, ____ de", StringComparison.Ordinal));
        paragrafos.ShouldContain("Assunto: Saneamento da medição de novembro de 2083");
        paragrafos.ShouldContain(p => p.Contains("no prazo de 7 dias úteis", StringComparison.Ordinal));
        paragrafos.ShouldContain("2. Complementação de documentação comprobatória");
        paragrafos.ShouldContain("3. Ausência de cobertura nos postos");
        paragrafos.ShouldNotContain(p => p.StartsWith("1. ", StringComparison.Ordinal));
        paragrafos.ShouldNotContain(p => p.StartsWith("4. ", StringComparison.Ordinal));
        paragrafos.ShouldContain("2.1. Bruna Ficticia B. (matrícula B-01) – Registro devolvido");
        paragrafos.ShouldContain("Datas: 06/11/2083");
        paragrafos.ShouldContain("3.1. Item geral");
        paragrafos.ShouldContain("Texto da seção 3.");
    }

    [Fact]
    public void Oficio_sem_pendencias_diz_que_nao_ha()
    {
        var paragrafos = DocxSaidas.Paragrafos(DocxSaidas.Oficio(new ConteudoOficio(Mes, "22/2025", []), 1));

        paragrafos.ShouldContain("Não há pendências em aberto neste mês.");
        paragrafos.ShouldContain(p => p.Contains("no prazo de 1 dia útil", StringComparison.Ordinal));
    }

    [Fact]
    public void Oficio_com_modelo_entra_no_lugar_do_marcador_e_mantem_o_resto_do_modelo()
    {
        var modelo = Modelo("Cabeçalho do modelo", DocxSaidas.MarcadorConteudo, "Rodapé do modelo");

        var paragrafos = DocxSaidas.Paragrafos(DocxSaidas.Oficio(Oficio(), 5, modelo));

        paragrafos[0].ShouldBe("Cabeçalho do modelo");
        paragrafos[^1].ShouldBe("Rodapé do modelo");
        paragrafos.ShouldNotContain(DocxSaidas.MarcadorConteudo);
        paragrafos.ShouldNotContain("OFÍCIO Nº ______/______"); // o cabeçalho é o do modelo
        paragrafos.ToList().IndexOf("2. Complementação de documentação comprobatória").ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Oficio_com_modelo_sem_marcador_vai_para_o_fim()
    {
        var paragrafos = DocxSaidas.Paragrafos(DocxSaidas.Oficio(Oficio(), 5, Modelo("Só o modelo")));

        paragrafos[0].ShouldBe("Só o modelo");
        paragrafos[^1].ShouldBe("Texto da seção 3.");
    }

    [Fact]
    public void Relatorio_abre_com_um_grupo_por_colaborador_e_a_tabela_de_situacao()
    {
        var conteudo = new ConteudoRelatorio(Mes, "22/2025",
        [
            new GrupoRelatorio(Bruna, [new LinhaRelatorio([new DateOnly(2083, 11, 6)], "Falta sem justificativa", 3, StatusPendencia.Mantida)]),
            new GrupoRelatorio(null, [new LinhaRelatorio([], "Item geral", 2, StatusPendencia.Aberta)]),
        ]);

        var docx = DocxSaidas.Relatorio(conteudo);
        var paragrafos = DocxSaidas.Paragrafos(docx);

        paragrafos.ShouldContain("Relação de pendências – 11/2083");
        paragrafos.ShouldContain("Bruna Ficticia B. – matrícula B-01 – Recepcionista");
        paragrafos.ShouldContain("Pendências gerais");
        paragrafos.ShouldContain("Mantida");

        using var fluxo = new MemoryStream(docx);
        using var documento = WordprocessingDocument.Open(fluxo, false);
        var tabelas = documento.MainDocumentPart!.Document!.Body!.Elements<Table>().ToList();
        tabelas.Count.ShouldBe(2);
        tabelas[0].Elements<TableRow>().First().InnerText.ShouldBe("DatasPendênciaSeçãoSituação");
    }

    private static byte[] Modelo(params string[] textos)
    {
        using var fluxo = new MemoryStream();
        using (var documento = WordprocessingDocument.Create(fluxo, DocumentFormat.OpenXml.WordprocessingDocumentType.Document))
        {
            var principal = documento.AddMainDocumentPart();
            var corpo = new Body();
            foreach (var texto in textos)
            {
                corpo.Append(new Paragraph(new Run(new Text(texto))));
            }

            corpo.Append(new SectionProperties());
            principal.Document = new Document(corpo);
            principal.Document.Save();
        }

        return fluxo.ToArray();
    }
}
