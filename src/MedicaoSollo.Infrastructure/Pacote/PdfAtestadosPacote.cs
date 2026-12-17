using System.Globalization;
using System.Text;
using MedicaoSollo.Domain.Comum;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MedicaoSollo.Infrastructure.Pacote;

/// <summary>O PDF do pacote passaria do limite. Nada deve ser entregue (a rota responde 413).</summary>
public sealed class PacoteGrandeDemaisException(long limiteBytes)
    : Exception($"O PDF passaria de {limiteBytes / (1024 * 1024)} MB.")
{
    public long LimiteBytes { get; } = limiteBytes;
}

/// <summary>
/// docs/04 4-B: o PDF único dos atestados do mês, para o DP. Para cada item, uma página de rosto (colaborador,
/// matrícula, tipo, período, fração; "sem documento anexado" quando não há) seguida dos documentos (PDF copiado página a
/// página; JPG e PNG viram uma página A4). O e-mail da chefia nunca chega aqui (<see cref="ItemPacote.Documentos"/> não o
/// traz). Feito com o <see cref="PdfDocumentBuilder"/> do PdfPig (a mesma biblioteca do <c>JuntadorPdf</c>), gravando
/// direto em <paramref name="saida"/>: abre UM documento de entrada por vez e o fecha antes do próximo.
/// Documento ausente no armazenamento ou ilegível vira uma página de aviso (o resto do pacote sai).
/// </summary>
public static class PdfAtestadosPacote
{
    private const double Margem = 36;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Abre o conteúdo de um documento (null = não está no armazenamento).</summary>
    public delegate Task<Stream?> AbrirDocumento(DocumentoPacote documento, CancellationToken ct);

    /// <summary>Chamado depois de cada documento copiado (M4: repassa à resposta o que já foi gerado).</summary>
    public delegate Task AposDocumento(CancellationToken ct);

    /// <summary>Título da página de rosto: o do pacote do dia 28 (padrão) ou o da medição (M4).</summary>
    public const string TituloPacote = "Pacote do dia 28";

    /// <summary>Gera o PDF em <paramref name="saida"/> (só escrita; nunca é lida de volta). Devolve o número de páginas.</summary>
    /// <param name="titulo">Começo da linha de rosto ("Pacote do dia 28 - mês de apuração MM/AAAA").</param>
    /// <param name="aposDocumento">Chamado depois de cada documento (e do rosto), para o chamador repassar os bytes.</param>
    /// <param name="pontosCobertura">
    /// docs/04 4-H: o PDF dos pontos das coberturas. O rosto de cada item diz quem faltou e quem cobriu (sem o aviso de
    /// "sem documento": o documento é o ponto de quem cobriu).
    /// </param>
    /// <exception cref="PacoteGrandeDemaisException">A saída passou de <paramref name="limiteBytes"/>.</exception>
    public static async Task<int> GerarAsync(
        Stream saida, MesCompetencia mes, IReadOnlyList<ItemPacote> itens, AbrirDocumento abrir, long limiteBytes, CancellationToken ct,
        string titulo = TituloPacote, AposDocumento? aposDocumento = null, bool pontosCobertura = false)
    {
        var limitada = new FluxoSaidaLimitado(saida, limiteBytes);
        var paginas = 0;
        var builder = new PdfDocumentBuilder(limitada, disposeStream: false, type: PdfWriterType.Default);
        try
        {
            var fonte = builder.AddStandard14Font(Standard14Font.Helvetica);
            var negrito = builder.AddStandard14Font(Standard14Font.HelveticaBold);

            if (itens.Count == 0)
            {
                Aviso(builder, negrito, fonte, $"{titulo} - {mes.Mes:D2}/{mes.Ano:D4}",
                    pontosCobertura ? "Nenhum ponto de cobertura anexado no mês." : "Nenhum registro de ausência no mês.");
                paginas++;
            }

            foreach (var item in itens)
            {
                ct.ThrowIfCancellationRequested();
                if (pontosCobertura)
                {
                    PaginaDeRostoCobertura(builder, fonte, negrito, mes, item, titulo);
                }
                else
                {
                    PaginaDeRosto(builder, fonte, negrito, mes, item, titulo);
                }

                paginas++;

                foreach (var documento in item.Documentos)
                {
                    paginas += await CopiarDocumentoAsync(builder, fonte, negrito, documento, abrir, ct);
                    await Repassar(aposDocumento, ct);
                }

                // M4: dispensa e ponto de quem cobriu, cada um precedido de uma página com o que é.
                foreach (var complemento in item.ComplementosOuVazio)
                {
                    Aviso(builder, negrito, fonte, complemento.Rotulo ?? "Documento complementar", "O documento segue na próxima página.");
                    paginas++;
                    paginas += await CopiarDocumentoAsync(builder, fonte, negrito, complemento, abrir, ct);
                    await Repassar(aposDocumento, ct);
                }
            }
        }
        catch
        {
            // O Dispose do PdfPig tenta terminar o documento; com a saída descartando, nada mais é gravado e a exceção
            // original (por exemplo, o limite) não é trocada por outra.
            limitada.Descartar();
            try
            {
                builder.Dispose();
            }
            catch (Exception erro) when (erro is not OutOfMemoryException)
            {
                // Ignorada de propósito: a que vale é a original.
            }

            throw;
        }

        // Não use Build(): ele recusa saída sem posicionamento e, com posicionamento, leria o PDF inteiro de volta para
        // a memória. O Dispose termina o documento (xref e trailer) direto na saída.
        builder.Dispose();
        await saida.FlushAsync(ct);
        await Repassar(aposDocumento, ct);
        return paginas;
    }

    private static Task Repassar(AposDocumento? aposDocumento, CancellationToken ct) =>
        aposDocumento is null ? Task.CompletedTask : aposDocumento(ct);

    private static void PaginaDeRosto(
        PdfDocumentBuilder builder, PdfDocumentBuilder.AddedFont fonte, PdfDocumentBuilder.AddedFont negrito, MesCompetencia mes, ItemPacote item,
        string titulo)
    {
        var pagina = builder.AddPage(PageSize.A4);
        var y = pagina.PageSize.Height - Margem - 20;

        Escrever(pagina, negrito, 16, Margem, y, "Registro de ausência");
        y -= 18;
        Escrever(pagina, fonte, 10, Margem, y, $"{titulo} - mês de apuração {mes.Mes:D2}/{mes.Ano:D4}");
        y -= 36;

        var periodo = item.DataInicio == item.DataFim
            ? Data(item.DataInicio)
            : $"{Data(item.DataInicio)} a {Data(item.DataFim)}";
        (string Rotulo, string Valor)[] campos =
        [
            ("Colaborador", item.NomeColaborador),
            ("Matrícula", item.Matricula ?? "não informada"),
            ("Tipo", PacoteDia28.NomeTipo(item.TipoDocumento)),
            ("Período", periodo),
            ("Fração", item.Fracao == 0.5m ? "Meio período (0,5)" : "Dia inteiro"),
            ("Documentos", item.TemDocumento ? item.Documentos.Count.ToString(PtBr) : "nenhum"),
        ];
        if (item.Complementos is not null)
        {
            // M4: o que acompanha os documentos (a dispensa só sem cobertura; o ponto de quem cobriu só com cobertura).
            var rotulos = item.Complementos.Select(c => c.Rotulo ?? "Documento complementar").ToList();
            campos = [.. campos, ("Cobertura", item.HouveCobertura ? "houve" : "não houve"),
                ("Anexos", rotulos.Count == 0 ? "nenhum" : string.Join("; ", rotulos))];
        }

        foreach (var (rotulo, valor) in campos)
        {
            Escrever(pagina, negrito, 12, Margem, y, rotulo + ":");
            Escrever(pagina, fonte, 12, Margem + 110, y, valor);
            y -= 22;
        }

        if (!item.TemDocumento)
        {
            y -= 20;
            Escrever(pagina, negrito, 14, Margem, y, "ATENÇÃO: sem documento anexado.");
        }
    }

    /// <summary>docs/04 4-H: o rosto do ponto de uma cobertura (quem faltou, o período e quem cobriu).</summary>
    private static void PaginaDeRostoCobertura(
        PdfDocumentBuilder builder, PdfDocumentBuilder.AddedFont fonte, PdfDocumentBuilder.AddedFont negrito, MesCompetencia mes, ItemPacote item,
        string titulo)
    {
        var pagina = builder.AddPage(PageSize.A4);
        var y = pagina.PageSize.Height - Margem - 20;

        Escrever(pagina, negrito, 16, Margem, y, "Ponto da cobertura");
        y -= 18;
        Escrever(pagina, fonte, 10, Margem, y, $"{titulo} - mês de apuração {mes.Mes:D2}/{mes.Ano:D4}");
        y -= 36;

        var periodo = item.DataInicio == item.DataFim
            ? Data(item.DataInicio)
            : $"{Data(item.DataInicio)} a {Data(item.DataFim)}";
        (string Rotulo, string Valor)[] campos =
        [
            ("Ausente", item.NomeColaborador),
            ("Matrícula", item.Matricula ?? "não informada"),
            ("Período", periodo),
            ("Fração", item.Fracao == 0.5m ? "Meio período (0,5)" : "Dia inteiro"),
            ("Quem cobriu", item.NomeSubstituto ?? "não informado"),
            ("Matrícula", item.MatriculaSubstituto ?? "não informada"),
        ];
        foreach (var (rotulo, valor) in campos)
        {
            Escrever(pagina, negrito, 12, Margem, y, rotulo + ":");
            Escrever(pagina, fonte, 12, Margem + 110, y, valor);
            y -= 22;
        }
    }

    private static async Task<int> CopiarDocumentoAsync(
        PdfDocumentBuilder builder,
        PdfDocumentBuilder.AddedFont fonte,
        PdfDocumentBuilder.AddedFont negrito,
        DocumentoPacote documento,
        AbrirDocumento abrir,
        CancellationToken ct)
    {
        var aberto = await abrir(documento, ct);
        if (aberto is null)
        {
            Aviso(builder, negrito, fonte, "Documento indisponível", "Um documento deste registro não foi encontrado no armazenamento.");
            return 1;
        }

        await using (aberto)
        {
            var extensao = documento.Extensao.ToLowerInvariant();
            if (extensao == ".pdf")
            {
                return await CopiarPdfAsync(builder, fonte, negrito, aberto, ct);
            }

            if (extensao is ".jpg" or ".jpeg" or ".png")
            {
                // O PdfPig recebe a imagem como byte[]: ela vem inteira para a memória, uma de cada vez (até 100 MB desde
                // 17/12). Uma cópia só: o buffer nasce do tamanho do arquivo e é usado direto quando bate.
                var tamanho = aberto.CanSeek ? aberto.Length : documento.TamanhoBytes;
                using var memoria = new MemoryStream(tamanho is > 0 and <= int.MaxValue ? (int)tamanho : 0);
                await aberto.CopyToAsync(memoria, ct);
                var bytes = memoria.Length == memoria.Capacity ? memoria.GetBuffer() : memoria.ToArray();
                var png = extensao == ".png";
                var dimensoes = png ? DimensoesPng(bytes) : DimensoesJpeg(bytes);
                if (dimensoes is null)
                {
                    Aviso(builder, negrito, fonte, "Documento ilegível", "Uma imagem deste registro não pôde ser lida.");
                    return 1;
                }

                var pagina = builder.AddPage(PageSize.A4);
                var area = Encaixar(dimensoes.Value.Largura, dimensoes.Value.Altura, pagina.PageSize.Width, pagina.PageSize.Height);
                if (png)
                {
                    pagina.AddPng(bytes, area);
                }
                else
                {
                    pagina.AddJpeg(bytes, area);
                }

                return 1;
            }

            Aviso(builder, negrito, fonte, "Documento não incluído", "Um documento deste registro tem um formato que não entra no PDF.");
            return 1;
        }
    }

    private static async Task<int> CopiarPdfAsync(
        PdfDocumentBuilder builder, PdfDocumentBuilder.AddedFont fonte, PdfDocumentBuilder.AddedFont negrito, Stream aberto, CancellationToken ct)
    {
        Stream posicionavel = aberto;
        FileStream? temporario = null;
        try
        {
            if (!aberto.CanSeek)
            {
                // O PdfPig precisa de posicionamento: vai para um temporário que se apaga ao fechar (nunca para a memória).
                temporario = new FileStream(
                    Path.Combine(Path.GetTempPath(), $"pacote-doc-{Guid.NewGuid():N}.pdf"),
                    FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
                await aberto.CopyToAsync(temporario, ct);
                temporario.Position = 0;
                posicionavel = temporario;
            }

            PdfDocument documento;
            try
            {
                documento = PdfDocument.Open(posicionavel);
            }
            catch (Exception erro) when (erro is not (OutOfMemoryException or OperationCanceledException))
            {
                Aviso(builder, negrito, fonte, "Documento ilegível", "Um PDF deste registro não pôde ser lido.");
                return 1;
            }

            using (documento)
            {
                if (documento.NumberOfPages == 0)
                {
                    Aviso(builder, negrito, fonte, "Documento ilegível", "Um PDF deste registro não tem páginas legíveis.");
                    return 1;
                }

                for (var p = 1; p <= documento.NumberOfPages; p++)
                {
                    builder.AddPage(documento, p);
                }

                return documento.NumberOfPages;
            }
        }
        finally
        {
            if (temporario is not null)
            {
                await temporario.DisposeAsync();
            }
        }
    }

    private static void Aviso(
        PdfDocumentBuilder builder, PdfDocumentBuilder.AddedFont negrito, PdfDocumentBuilder.AddedFont fonte, string titulo, string texto)
    {
        var pagina = builder.AddPage(PageSize.A4);
        var y = pagina.PageSize.Height - Margem - 20;
        Escrever(pagina, negrito, 14, Margem, y, titulo);
        Escrever(pagina, fonte, 11, Margem, y - 24, texto);
    }

    /// <summary>
    /// Escreve uma linha. As fontes padrão do PDF não têm todos os caracteres: se a linha não couber na codificação,
    /// sai sem acento; e o que ainda faltar vira "?". Linhas longas são cortadas na largura da página.
    /// </summary>
    private static void Escrever(PdfPageBuilder pagina, PdfDocumentBuilder.AddedFont fonte, double tamanho, double x, double y, string texto)
    {
        var limpo = TextoNormalizado.LimparEspacos(new string(texto.Where(c => !char.IsControl(c)).ToArray()));
        foreach (var candidato in new[] { limpo, SemAcento(limpo), SoAscii(SemAcento(limpo)) })
        {
            var linha = Cortar(pagina, fonte, tamanho, x, y, candidato);
            if (linha is not null)
            {
                pagina.AddText(linha, tamanho, new PdfPoint(x, y), fonte);
                return;
            }
        }
    }

    /// <summary>O texto (cortado na largura útil) se a fonte o aceita; null se algum caractere não é suportado.</summary>
    private static string? Cortar(PdfPageBuilder pagina, PdfDocumentBuilder.AddedFont fonte, double tamanho, double x, double y, string texto)
    {
        try
        {
            var largura = pagina.PageSize.Width - Margem - x;
            bool Cabe(string t)
            {
                var letras = pagina.MeasureText(t, tamanho, new PdfPoint(x, y), fonte);
                return letras.Count == 0 || letras[^1].EndBaseLine.X - x <= largura;
            }

            if (Cabe(texto))
            {
                return texto;
            }

            for (var n = texto.Length - 1; n > 0; n--)
            {
                var cortado = texto[..n].TrimEnd() + "...";
                if (Cabe(cortado))
                {
                    return cortado;
                }
            }

            return "...";
        }
        catch (Exception erro) when (erro is NotSupportedException or InvalidOperationException or ArgumentException or KeyNotFoundException)
        {
            return null;
        }
    }

    private static string SemAcento(string texto)
    {
        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(c);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string SoAscii(string texto) => new(texto.Select(c => c is >= ' ' and <= '~' ? c : '?').ToArray());

    /// <summary>Retângulo que encaixa a imagem na página, com margem, mantendo a proporção, centralizado.</summary>
    internal static PdfRectangle Encaixar(int largura, int altura, double larguraPagina, double alturaPagina)
    {
        var maxL = larguraPagina - (2 * Margem);
        var maxA = alturaPagina - (2 * Margem);
        var escala = Math.Min(maxL / largura, maxA / altura);
        var l = largura * escala;
        var a = altura * escala;
        var x = (larguraPagina - l) / 2;
        var y = (alturaPagina - a) / 2;
        return new PdfRectangle(x, y, x + l, y + a);
    }

    /// <summary>Largura e altura do cabeçalho IHDR.</summary>
    internal static (int Largura, int Altura)? DimensoesPng(byte[] b)
    {
        byte[] assinatura = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (b.Length < 24 || !b.AsSpan(0, 8).SequenceEqual(assinatura) || Encoding.ASCII.GetString(b, 12, 4) != "IHDR")
        {
            return null;
        }

        var largura = (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
        var altura = (b[20] << 24) | (b[21] << 16) | (b[22] << 8) | b[23];
        return largura > 0 && altura > 0 ? (largura, altura) : null;
    }

    /// <summary>Largura e altura do primeiro marcador SOF (C0 a CF, menos C4, C8 e CC).</summary>
    internal static (int Largura, int Altura)? DimensoesJpeg(byte[] b)
    {
        if (b.Length < 4 || b[0] != 0xFF || b[1] != 0xD8)
        {
            return null;
        }

        var i = 2;
        while (i + 8 < b.Length)
        {
            if (b[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marcador = b[i + 1];
            if (marcador is 0xFF)
            {
                i++;
                continue;
            }

            if (marcador is 0x01 or 0xD8 or (>= 0xD0 and <= 0xD7))
            {
                i += 2;
                continue;
            }

            var tamanho = (b[i + 2] << 8) | b[i + 3];
            if (marcador is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                var altura = (b[i + 5] << 8) | b[i + 6];
                var largura = (b[i + 7] << 8) | b[i + 8];
                return largura > 0 && altura > 0 ? (largura, altura) : null;
            }

            if (tamanho < 2)
            {
                return null;
            }

            i += 2 + tamanho;
        }

        return null;
    }

    private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Saída só de escrita, sem posicionamento (o PdfPig então não lê o resultado de volta para a memória), que conta os
    /// bytes e para no limite. <see cref="Position"/> = bytes escritos (o PdfPig usa para os deslocamentos do xref).
    /// </summary>
    internal sealed class FluxoSaidaLimitado(Stream destino, long limite) : Stream
    {
        private bool _descartando;

        public long Escritos { get; private set; }

        /// <summary>Depois de um erro: as escritas seguintes são ignoradas (o documento já não vai ser entregue).</summary>
        public void Descartar() => _descartando = true;

        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => Escritos;
            set => throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (_descartando)
            {
                return;
            }

            Contar(buffer.Length);
            destino.Write(buffer);
        }

        public override void WriteByte(byte value)
        {
            if (_descartando)
            {
                return;
            }

            Contar(1);
            destino.WriteByte(value);
        }

        public override void Flush()
        {
            if (!_descartando)
            {
                destino.Flush();
            }
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();

        private void Contar(int quantidade)
        {
            Escritos += quantidade;
            if (Escritos > limite)
            {
                throw new PacoteGrandeDemaisException(limite);
            }
        }
    }
}
