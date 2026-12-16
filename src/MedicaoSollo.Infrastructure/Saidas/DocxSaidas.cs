using System.Globalization;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace MedicaoSollo.Infrastructure.Saidas;

/// <summary>
/// docs/04 4-G, Etapa 5: a minuta do ofício e o relatório de pendências em .docx (DocumentFormat.OpenXml, o mesmo pacote
/// que o ClosedXML usa). Tudo em memória.
/// <para>
/// Ofício: cabeçalho com os campos em branco (nº do ofício, nº SEI, data), o prazo de resposta e as seções 1 a 4 que têm
/// item (colaborador com nome e matrícula, datas e o texto padrão). Com o modelo (<c>oficio-modelo.docx</c>), o conteúdo
/// entra no lugar do parágrafo <c>{{CONTEUDO}}</c> ou, sem ele, no fim do corpo; sem modelo, numa estrutura simples.
/// </para>
/// </summary>
public static class DocxSaidas
{
    /// <summary>Parágrafo do modelo que recebe o conteúdo do ofício.</summary>
    public const string MarcadorConteudo = "{{CONTEUDO}}";

    public const string TipoConteudo = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    public static byte[] Oficio(ConteudoOficio conteudo, int prazoRespostaDias, byte[]? modelo = null)
    {
        var paragrafos = new List<OpenXmlElement>();
        if (modelo is null)
        {
            paragrafos.Add(Paragrafo("OFÍCIO Nº ______/______", negrito: true, tamanho: 26));
            paragrafos.Add(Paragrafo("Brasília, ____ de ______________ de ______.", alinhamento: JustificationValues.Right));
            paragrafos.Add(Paragrafo($"À Contratada – Contrato nº {conteudo.NumeroContrato}"));
            paragrafos.Add(Paragrafo("Processo SEI nº ______________________"));
            paragrafos.Add(Paragrafo($"Assunto: Saneamento da medição de {MontagemOficio.MesPorExtenso(conteudo.Mes)}", negrito: true));
        }

        paragrafos.Add(Paragrafo(
            $"Após a conferência da medição de {conteudo.Mes.Mes:D2}/{conteudo.Mes.Ano:D4}, solicitamos o saneamento dos itens " +
            $"abaixo no prazo de {prazoRespostaDias} {(prazoRespostaDias == 1 ? "dia útil" : "dias úteis")}, a contar do recebimento " +
            "deste ofício.",
            alinhamento: JustificationValues.Both));

        if (conteudo.Secoes.Count == 0)
        {
            paragrafos.Add(Paragrafo("Não há pendências em aberto neste mês."));
        }

        foreach (var secao in conteudo.Secoes)
        {
            paragrafos.Add(Paragrafo($"{secao.Numero}. {secao.Titulo}", negrito: true, tamanho: 24, espacoAntes: 240));
            var n = 0;
            foreach (var item in secao.Itens)
            {
                n++;
                var cabecalho = item.Colaborador is { } c
                    ? $"{secao.Numero}.{n}. {c.Nome}{(c.Matricula is { } m ? $" (matrícula {m})" : string.Empty)} – {item.Titulo}"
                    : $"{secao.Numero}.{n}. {item.Titulo}";
                paragrafos.Add(Paragrafo(cabecalho, negrito: true, espacoDepois: 40));
                if (item.Datas.Count > 0)
                {
                    paragrafos.Add(Paragrafo($"Datas: {MontagemOficio.Datas(item.Datas)}", espacoDepois: 40));
                }

                paragrafos.Add(Paragrafo(item.Texto, alinhamento: JustificationValues.Both));
            }
        }

        if (modelo is null)
        {
            paragrafos.Add(Paragrafo("Atenciosamente,", espacoAntes: 240));
            paragrafos.Add(Paragrafo("______________________________", espacoAntes: 480, alinhamento: JustificationValues.Center));
            paragrafos.Add(Paragrafo("Fiscalização do contrato", alinhamento: JustificationValues.Center));
            return Novo(paragrafos);
        }

        return NoModelo(modelo, paragrafos);
    }

    public static byte[] Relatorio(ConteudoRelatorio conteudo)
    {
        var elementos = new List<OpenXmlElement>
        {
            Paragrafo($"Relação de pendências – {conteudo.Mes.Mes:D2}/{conteudo.Mes.Ano:D4}", negrito: true, tamanho: 28),
            Paragrafo($"Contrato nº {conteudo.NumeroContrato}"),
        };

        if (conteudo.Grupos.Count == 0)
        {
            elementos.Add(Paragrafo("Não há pendências neste mês."));
        }

        foreach (var grupo in conteudo.Grupos)
        {
            var titulo = grupo.Colaborador is { } c
                ? string.Join(" – ", new[] { c.Nome, c.Matricula is { } m ? $"matrícula {m}" : null, c.Cargo }.Where(t => !string.IsNullOrWhiteSpace(t)))
                : "Pendências gerais";
            elementos.Add(Paragrafo(titulo, negrito: true, espacoAntes: 240));
            elementos.Add(Tabela(
                ["Datas", "Pendência", "Seção", "Situação"],
                grupo.Linhas.Select(l => new[]
                {
                    MontagemOficio.Datas(l.Datas), l.Titulo, l.Secao.ToString(CultureInfo.InvariantCulture), MontagemOficio.Situacao(l.Status),
                }).ToList()));
        }

        return Novo(elementos);
    }

    /// <summary>Todo o texto do documento, um parágrafo por linha (para os testes conferirem as seções).</summary>
    public static IReadOnlyList<string> Paragrafos(byte[] docx)
    {
        using var fluxo = new MemoryStream(docx, writable: false);
        using var documento = WordprocessingDocument.Open(fluxo, false);
        var corpo = documento.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("O .docx não tem corpo.");
        return corpo.Descendants<Paragraph>().Select(p => p.InnerText).ToList();
    }

    private static byte[] Novo(IEnumerable<OpenXmlElement> elementos)
    {
        using var fluxo = new MemoryStream();
        using (var documento = WordprocessingDocument.Create(fluxo, WordprocessingDocumentType.Document))
        {
            var principal = documento.AddMainDocumentPart();
            var corpo = new Body();
            foreach (var elemento in elementos)
            {
                corpo.Append(elemento);
            }

            // A4, margens de 3 cm (esquerda e topo) e 2 cm (direita e base), como os ofícios.
            corpo.Append(new SectionProperties(
                new PageSize { Width = 11906U, Height = 16838U },
                new PageMargin { Top = 1701, Right = 1134U, Bottom = 1134, Left = 1701U, Header = 709U, Footer = 709U, Gutter = 0U }));
            principal.Document = new Document(corpo);
            principal.Document.Save();
        }

        return fluxo.ToArray();
    }

    private static byte[] NoModelo(byte[] modelo, IReadOnlyList<OpenXmlElement> elementos)
    {
        using var fluxo = new MemoryStream();
        fluxo.Write(modelo);
        fluxo.Position = 0;
        using (var documento = WordprocessingDocument.Open(fluxo, true))
        {
            var corpo = documento.MainDocumentPart?.Document?.Body ?? throw new InvalidDataException("O modelo do ofício não tem corpo.");
            var marcador = corpo.Descendants<Paragraph>().FirstOrDefault(p => p.InnerText.Contains(MarcadorConteudo, StringComparison.Ordinal));
            OpenXmlElement? ancora = marcador;
            if (ancora is null)
            {
                var secao = corpo.Elements<SectionProperties>().LastOrDefault();
                foreach (var elemento in elementos)
                {
                    if (secao is null)
                    {
                        corpo.Append(elemento);
                    }
                    else
                    {
                        corpo.InsertBefore(elemento, secao);
                    }
                }
            }
            else
            {
                foreach (var elemento in elementos)
                {
                    ancora = ancora.InsertAfterSelf(elemento);
                }

                marcador!.Remove();
            }

            documento.MainDocumentPart!.Document!.Save();
        }

        return fluxo.ToArray();
    }

    private static Paragraph Paragrafo(
        string texto, bool negrito = false, int? tamanho = null, JustificationValues? alinhamento = null, int espacoAntes = 0,
        int espacoDepois = 120)
    {
        var propriedades = new ParagraphProperties(new SpacingBetweenLines
        {
            Before = espacoAntes.ToString(CultureInfo.InvariantCulture),
            After = espacoDepois.ToString(CultureInfo.InvariantCulture),
        });
        if (alinhamento is { } a)
        {
            propriedades.Append(new Justification { Val = a });
        }

        var paragrafo = new Paragraph(propriedades);
        var linhas = texto.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < linhas.Length; i++)
        {
            var run = new Run();
            var formato = new RunProperties();
            if (negrito)
            {
                formato.Append(new Bold());
            }

            if (tamanho is { } t)
            {
                formato.Append(new FontSize { Val = t.ToString(CultureInfo.InvariantCulture) });
            }

            if (formato.HasChildren)
            {
                run.Append(formato);
            }

            if (i > 0)
            {
                run.Append(new Break());
            }

            run.Append(new Text(linhas[i]) { Space = SpaceProcessingModeValues.Preserve });
            paragrafo.Append(run);
        }

        return paragrafo;
    }

    private static Table Tabela(IReadOnlyList<string> cabecalho, IReadOnlyList<string[]> linhas)
    {
        static TableCell Celula(string texto, bool negrito) => new(Paragrafo(texto, negrito: negrito, espacoDepois: 0));

        var borda = new Func<BorderType, BorderType>(b =>
        {
            b.Val = BorderValues.Single;
            b.Size = 4U;
            return b;
        });
        var tabela = new Table(new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableBorders(
                borda(new TopBorder()), borda(new LeftBorder()), borda(new BottomBorder()), borda(new RightBorder()),
                borda(new InsideHorizontalBorder()), borda(new InsideVerticalBorder()))));
        tabela.Append(new TableRow(cabecalho.Select(c => Celula(c, negrito: true))));
        foreach (var linha in linhas)
        {
            tabela.Append(new TableRow(linha.Select(c => Celula(c, negrito: false))));
        }

        return tabela;
    }
}
