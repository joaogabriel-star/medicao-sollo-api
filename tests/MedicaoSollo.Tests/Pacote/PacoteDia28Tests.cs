using System.Globalization;
using ClosedXML.Excel;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Pacote;
using UglyToad.PdfPig;

namespace MedicaoSollo.Tests.Pacote;

/// <summary>docs/04 4-B: pacote do dia 28 (regra, Excel da Q36 e PDF). Dados fictícios, setembro de 2076.</summary>
public class PacoteDia28Tests
{
    private static readonly Guid Contrato = Guid.NewGuid();
    private static readonly MesCompetencia Setembro = MesCompetencia.De(2076, 9);
    private static readonly Cargo Recepcionista = new(Contrato, "Recepcionista", null, null);

    private static RegistroAusencia Registro(Guid colaboradorId, DateOnly inicio, DateOnly? fim = null, decimal fracao = 1m,
        StatusRegistroAusencia status = StatusRegistroAusencia.Registrado, Guid? substitutoId = null,
        TipoDocumentoAusencia tipo = TipoDocumentoAusencia.AtestadoMedico)
    {
        var dados = new DadosRegistroAusencia(inicio, fim ?? inicio, fracao, tipo, substitutoId is not null, substitutoId, null);
        var r = new RegistroAusencia(Contrato, colaboradorId, dados, Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        // Confirmado e Devolvido só chegam na M3: aqui o status é posto à força.
        typeof(RegistroAusencia).GetProperty(nameof(RegistroAusencia.Status))!.SetValue(r, status);
        return r;
    }

    private static Colaborador Pessoa(string nome, string matricula)
    {
        var c = new Colaborador(Contrato, CpfFicticio.Gerar($"819900{matricula}"), nome, new DateOnly(2075, 1, 1));
        c.RegistrarMatricula(matricula);
        c.DefinirCargo(Recepcionista.Id);
        return c;
    }

    private static DateOnly D(int mes, int dia) => new(2076, mes, dia);

    [Fact]
    public void Entram_os_que_cruzam_o_mes_registrado_ou_confirmado()
    {
        var id = Guid.NewGuid();
        PacoteDia28.Entra(Registro(id, D(9, 10), D(9, 12)), Setembro).ShouldBeTrue();
        PacoteDia28.Entra(Registro(id, D(8, 28), D(9, 2)), Setembro).ShouldBeTrue(); // vira o mês no início
        PacoteDia28.Entra(Registro(id, D(9, 29), D(10, 3)), Setembro).ShouldBeTrue(); // vira o mês no fim
        PacoteDia28.Entra(Registro(id, D(8, 1), D(10, 31)), Setembro).ShouldBeTrue(); // cobre o mês inteiro
        PacoteDia28.Entra(Registro(id, D(9, 15), status: StatusRegistroAusencia.Confirmado), Setembro).ShouldBeTrue();

        PacoteDia28.Entra(Registro(id, D(9, 15), status: StatusRegistroAusencia.Devolvido), Setembro).ShouldBeFalse();
        PacoteDia28.Entra(Registro(id, D(8, 31)), Setembro).ShouldBeFalse();
        PacoteDia28.Entra(Registro(id, D(10, 1)), Setembro).ShouldBeFalse();

        var excluido = Registro(id, D(9, 15));
        excluido.Excluir(Guid.NewGuid(), DateTimeOffset.UnixEpoch);
        PacoteDia28.Entra(excluido, Setembro).ShouldBeFalse();
    }

    // Setembro de 2076: 01 é terça; 05 e 06, 12 e 13, 19 e 20, 26 e 27 são fim de semana; 22 dias úteis.
    [Theory]
    [InlineData(9, 14, 9, 16, "1", "3")] // segunda a quarta
    [InlineData(9, 10, 9, 12, "1", "2")] // quinta a sábado
    [InlineData(9, 4, 9, 7, "1", "2")] // sexta a segunda: cruza o fim de semana
    [InlineData(8, 28, 9, 2, "1", "2")] // cruza a virada no início: só 01 e 02/09
    [InlineData(9, 29, 10, 5, "1", "2")] // cruza a virada no fim: só 29 e 30/09
    [InlineData(8, 1, 10, 31, "1", "22")] // o mês inteiro
    [InlineData(9, 21, 9, 21, "0.5", "0.5")] // meio período numa segunda
    [InlineData(9, 20, 9, 20, "0.5", "0")] // meio período num domingo
    public void Dias_uteis_dentro_do_mes_vezes_a_fracao(int mi, int di, int mf, int df, string fracao, string esperado)
    {
        var dias = PacoteDia28.Dias(D(mi, di), D(mf, df), decimal.Parse(fracao, CultureInfo.InvariantCulture), Setembro);
        dias.ToString(CultureInfo.InvariantCulture).ShouldBe(esperado); // sem zeros à direita ("3", não "3.0")
        PacoteDia28.Contagem.ShouldBe(ContagemDiasPacote.Uteis);
    }

    [Fact]
    public void Contagem_por_dias_corridos_continua_disponivel()
    {
        PacoteDia28.Dias(D(9, 4), D(9, 7), 1m, Setembro, ContagemDiasPacote.Corridos).ShouldBe(4m);
        PacoteDia28.Dias(D(9, 4), D(9, 7), 1m, Setembro, ContagemDiasPacote.Uteis).ShouldBe(2m);
    }

    [Fact]
    public void Montar_ordena_por_nome_e_inicio_e_so_leva_substituto_com_cobertura()
    {
        var bia = Pessoa("Bia Pacote Ficticia", "200");
        var ana = Pessoa("Ána Pacote Ficticia", "100"); // acento não muda a ordem
        var caio = Pessoa("Caio Pacote Ficticio", "300");
        var registros = new[]
        {
            Registro(bia.Id, D(9, 5)),
            Registro(ana.Id, D(9, 20)),
            Registro(ana.Id, D(9, 3), substitutoId: caio.Id),
            Registro(caio.Id, D(9, 8), status: StatusRegistroAusencia.Devolvido),
        };
        var doc = new DocumentoPacote(Guid.NewGuid(), "x/y.pdf", ".pdf", 10);
        var documentos = new[] { (Registro: registros[1].Id, Doc: doc) }.ToLookup(x => x.Registro, x => x.Doc);

        var itens = PacoteDia28.Montar(
            Setembro, registros,
            new[] { ana, bia, caio }.ToDictionary(c => c.Id),
            new Dictionary<Guid, Cargo> { [Recepcionista.Id] = Recepcionista },
            documentos);

        itens.Select(i => i.RegistroId).ShouldBe([registros[2].Id, registros[1].Id, registros[0].Id]);
        itens[0].HouveCobertura.ShouldBeTrue();
        itens[0].NomeSubstituto.ShouldBe("Caio Pacote Ficticio");
        itens[0].MatriculaSubstituto.ShouldBe("300");
        itens[0].TemDocumento.ShouldBeFalse();
        itens[1].SubstitutoId.ShouldBeNull();
        itens[1].Documentos.ShouldBe([doc]);
        itens[2].Matricula.ShouldBe("200");
        itens[2].Cargo.ShouldBe("Recepcionista");
    }

    [Fact]
    public void Montar_com_quem_cobriu_sem_estar_na_lista()
    {
        // docs/04 4-C: o nome digitado no lugar do colaborador; sem id e sem matrícula.
        var ana = Pessoa("Ana Pacote Ficticia", "100");
        var dados = new DadosRegistroAusencia(D(9, 15), D(9, 15), 1m, TipoDocumentoAusencia.AtestadoMedico, true, null, null,
            "Externa Pacote Ficticia", "Recepcionista");
        var registro = new RegistroAusencia(Contrato, ana.Id, dados, Guid.NewGuid(), DateTimeOffset.UnixEpoch);

        var item = PacoteDia28.Montar(
            Setembro, [registro],
            new Dictionary<Guid, Colaborador> { [ana.Id] = ana },
            new Dictionary<Guid, Cargo> { [Recepcionista.Id] = Recepcionista },
            Array.Empty<(Guid, DocumentoPacote)>().ToLookup(x => x.Item1, x => x.Item2)).ShouldHaveSingleItem();

        item.HouveCobertura.ShouldBeTrue();
        item.SubstitutoId.ShouldBeNull();
        item.NomeSubstituto.ShouldBe("Externa Pacote Ficticia");
        item.MatriculaSubstituto.ShouldBeNull();
        item.PontoCoberturaPendente.ShouldBeTrue(); // cobertura sem o ponto de quem cobriu

        var comPonto = PacoteDia28.Montar(
            Setembro, [registro],
            new Dictionary<Guid, Colaborador> { [ana.Id] = ana },
            new Dictionary<Guid, Cargo>(),
            Array.Empty<(Guid, DocumentoPacote)>().ToLookup(x => x.Item1, x => x.Item2),
            new HashSet<Guid> { registro.Id }).ShouldHaveSingleItem();
        comPonto.PontoCoberturaPendente.ShouldBeFalse();
        comPonto.TemDocumento.ShouldBeFalse(); // o ponto não é documento da ausência
    }

    [Fact]
    public void Sem_cobertura_o_ponto_nunca_fica_pendente()
    {
        var ana = Pessoa("Ana Pacote Ficticia", "100");
        var item = PacoteDia28.Montar(
            Setembro, [Registro(ana.Id, D(9, 15))],
            new Dictionary<Guid, Colaborador> { [ana.Id] = ana },
            new Dictionary<Guid, Cargo>(),
            Array.Empty<(Guid, DocumentoPacote)>().ToLookup(x => x.Item1, x => x.Item2)).ShouldHaveSingleItem();
        item.PontoCoberturaPendente.ShouldBeFalse();
    }

    private static ItemPacote Item(string nome, DateOnly inicio, DateOnly fim, decimal fracao = 1m, bool cobertura = false,
        IReadOnlyList<DocumentoPacote>? documentos = null, TipoDocumentoAusencia tipo = TipoDocumentoAusencia.AtestadoMedico) =>
        new(Guid.NewGuid(), Guid.NewGuid(), nome, "0123", "Recepcionista", tipo, inicio, fim, fracao,
            PacoteDia28.Dias(inicio, fim, fracao, Setembro), cobertura, cobertura ? Guid.NewGuid() : null,
            cobertura ? "Davi Substituto Ficticio" : null, cobertura ? "0456" : null, documentos ?? []);

    [Fact]
    public void Excel_no_layout_da_q36()
    {
        var itens = new[]
        {
            Item("Ana Pacote Ficticia", D(8, 30), D(9, 2), tipo: TipoDocumentoAusencia.Declaracao),
            Item("Bia Pacote Ficticia", D(9, 21), D(9, 21), 0.5m, cobertura: true),
        };

        using var livro = new XLWorkbook(new MemoryStream(RelatorioPacoteExcel.Gerar(Setembro, itens)));
        var aba = livro.Worksheet("Planilha Ausências");
        aba.Cell("A1").GetString().ShouldBe("Posto: MINISTÉRIO DAS CIDADES");
        aba.Cell("C1").GetString().ShouldBe("Enviar DP - até o dia 28");
        aba.Cell("A2").GetString().ShouldBe("Período de apuração: 01/09/2076 A 30/09/2076");
        aba.Row(3).IsEmpty().ShouldBeTrue();
        Enumerable.Range(1, 12).Select(c => aba.Cell(4, c).GetString()).ShouldBe(RelatorioPacoteExcel.Cabecalho);
        RelatorioPacoteExcel.Cabecalho.Length.ShouldBe(12);

        // Linha 5: sem cobertura; datas do registro inteiro (como data do Excel); Dias só os do mês.
        aba.Cell("A5").GetString().ShouldBe("0123");
        aba.Cell("A5").DataType.ShouldBe(XLDataType.Text);
        aba.Cell("B5").GetString().ShouldBe("Ana Pacote Ficticia");
        aba.Cell("D5").GetString().ShouldBe("Declaração de comparecimento");
        aba.Cell("E5").DataType.ShouldBe(XLDataType.DateTime);
        aba.Cell("E5").GetDateTime().ShouldBe(new DateTime(2076, 8, 30));
        aba.Cell("E5").Style.DateFormat.Format.ShouldBe("dd/mm/yyyy");
        aba.Cell("F5").GetDateTime().ShouldBe(new DateTime(2076, 9, 2));
        foreach (var coluna in new[] { "G5", "H5", "I5", "J5", "L5" })
        {
            aba.Cell(coluna).IsEmpty().ShouldBeTrue(coluna);
        }

        aba.Cell("K5").GetDouble().ShouldBe(2d);

        // Linha 6: com cobertura; meio período.
        aba.Cell("G6").GetString().ShouldBe("Davi Substituto Ficticio");
        aba.Cell("H6").GetString().ShouldBe("0456");
        aba.Cell("I6").GetDateTime().ShouldBe(new DateTime(2076, 9, 21));
        aba.Cell("J6").GetDateTime().ShouldBe(new DateTime(2076, 9, 21));
        aba.Cell("K6").GetDouble().ShouldBe(0.5d);
        aba.Cell("L6").IsEmpty().ShouldBeTrue();
        aba.Row(7).IsEmpty().ShouldBeTrue();
    }

    private static PdfAtestadosPacote.AbrirDocumento Abrir(Dictionary<Guid, byte[]> conteudos, bool posicionavel = true) =>
        (documento, _) => Task.FromResult<Stream?>(
            conteudos.TryGetValue(documento.ArquivoId, out var bytes)
                ? posicionavel ? new MemoryStream(bytes) : new FluxoNaoPosicionavel(bytes)
                : null);

    private static DocumentoPacote Doc(string extensao) => new(Guid.NewGuid(), "c/r/x" + extensao, extensao, 100);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Pdf_com_rosto_por_registro_documentos_e_aviso_sem_documento(bool fontePosicionavel)
    {
        var pdf = Doc(".pdf");
        var png = Doc(".png");
        var jpg = Doc(".jpg");
        var conteudos = new Dictionary<Guid, byte[]>
        {
            [pdf.ArquivoId] = ArquivosFicticios.Pdf("DOC FICTICIO A1", "DOC FICTICIO A2"),
            [png.ArquivoId] = ArquivosFicticios.Png(40, 20),
            [jpg.ArquivoId] = ArquivosFicticios.JpegCabecalho(30, 60),
        };
        var itens = new[]
        {
            Item("Ana Pacote Ficticia", D(9, 10), D(9, 12), documentos: [pdf, png, jpg]),
            Item("Bia Pacote Ficticia", D(9, 20), D(9, 20), 0.5m),
        };

        using var saida = new MemoryStream();
        var paginas = await PdfAtestadosPacote.GerarAsync(saida, Setembro, itens, Abrir(conteudos, fontePosicionavel), long.MaxValue, CancellationToken.None);

        paginas.ShouldBe(6);
        var textos = ArquivosFicticios.TextosDasPaginas(saida.ToArray());
        textos.Count.ShouldBe(6);
        textos[0].ShouldContain("AnaPacoteFicticia");
        textos[0].ShouldContain("10/09/2076a12/09/2076");
        textos[0].ShouldContain("Diainteiro");
        textos[0].ShouldNotContain("semdocumento");
        textos[1].ShouldContain("DOCFICTICIOA1");
        textos[2].ShouldContain("DOCFICTICIOA2");
        textos[5].ShouldContain("BiaPacoteFicticia");
        // A fonte padrão pode não ter o acento: aí a linha sai sem acento.
        (textos[5].Contains("Meioperíodo") || textos[5].Contains("Meioperiodo")).ShouldBeTrue(textos[5]);
        textos[5].ShouldContain("semdocumentoanexado");
    }

    /// <summary>
    /// M4 (docs/04 4-F): o PDF final da medição traz a dispensa e o ponto de quem cobriu depois dos documentos, cada um
    /// com uma página que diz o que é, e repassa os bytes aos poucos (a cada documento), para a conexão não ficar parada.
    /// </summary>
    [Fact]
    public async Task Pdf_final_da_medicao_com_complementos_repassado_aos_poucos()
    {
        var atestado = Doc(".pdf");
        var dispensa = Doc(".pdf") with { Rotulo = CargaPacote.RotuloDispensa };
        var ponto = Doc(".png") with { Rotulo = CargaPacote.RotuloPontoCobertura };
        var conteudos = new Dictionary<Guid, byte[]>
        {
            [atestado.ArquivoId] = ArquivosFicticios.Pdf("ATESTADO FICTICIO M4"),
            [dispensa.ArquivoId] = ArquivosFicticios.Pdf("EMAIL FICTICIO M4"),
            [ponto.ArquivoId] = ArquivosFicticios.Png(40, 20),
        };
        var itens = new[]
        {
            Item("Ana Medicao Ficticia", D(9, 10), D(9, 10), documentos: [atestado]) with { Complementos = [dispensa] },
            Item("Bia Medicao Ficticia", D(9, 11), D(9, 11), cobertura: true) with { Complementos = [ponto] },
        };

        using var destino = new MemoryStream();
        await using var repasse = new FluxoRepasse();
        var tamanhos = new List<long>();
        var paginas = await PdfAtestadosPacote.GerarAsync(
            repasse, Setembro, itens, Abrir(conteudos), long.MaxValue, CancellationToken.None, "Medição",
            async ct =>
            {
                await repasse.RepassarAsync(destino, ct);
                tamanhos.Add(destino.Length);
                repasse.EmEspera.ShouldBe(0); // 17/12: o temporário é esvaziado a cada repasse
            });

        // Ana: rosto, atestado, separador, e-mail; Bia: rosto, separador, ponto.
        paginas.ShouldBe(7);
        tamanhos.Count.ShouldBe(4); // um por documento copiado e um no fim
        tamanhos[0].ShouldBeGreaterThan(0); // já saiu algo antes do fim
        tamanhos[^1].ShouldBe(destino.Length);
        repasse.Repassados.ShouldBe(destino.Length);

        var textos = ArquivosFicticios.TextosDasPaginas(destino.ToArray());
        textos.Count.ShouldBe(7);
        (textos[0].Contains("Medição-mês") || textos[0].Contains("Medicao-mes")).ShouldBeTrue(textos[0]);
        textos[0].ShouldContain("E-maildedispensadacobertura");
        textos[1].ShouldContain("ATESTADOFICTICIOM4");
        textos[2].ShouldContain("E-maildedispensadacobertura");
        textos[3].ShouldContain("EMAILFICTICIOM4");
        textos[4].ShouldContain("Pontodequemcobriu");
        textos[5].ShouldContain("Pontodequemcobriu");
    }

    [Fact]
    public async Task Pdf_com_documento_ausente_ou_ilegivel_vira_pagina_de_aviso()
    {
        var sumido = Doc(".pdf");
        var quebrado = Doc(".pdf");
        var conteudos = new Dictionary<Guid, byte[]> { [quebrado.ArquivoId] = "%PDF-1.4 nada"u8.ToArray() };

        using var saida = new MemoryStream();
        var paginas = await PdfAtestadosPacote.GerarAsync(
            saida, Setembro, [Item("Caio Pacote Ficticio", D(9, 1), D(9, 1), documentos: [sumido, quebrado])],
            Abrir(conteudos), long.MaxValue, CancellationToken.None);

        paginas.ShouldBe(3);
        ArquivosFicticios.TextosDasPaginas(saida.ToArray()).Count.ShouldBe(3);
    }

    [Fact]
    public async Task Pdf_que_passa_do_limite_para_com_excecao()
    {
        var pdf = Doc(".pdf");
        var conteudos = new Dictionary<Guid, byte[]> { [pdf.ArquivoId] = ArquivosFicticios.Pdf("DOC FICTICIO") };

        using var saida = new MemoryStream();
        await Should.ThrowAsync<PacoteGrandeDemaisException>(() => PdfAtestadosPacote.GerarAsync(
            saida, Setembro, [Item("Dora Pacote Ficticia", D(9, 1), D(9, 1), documentos: [pdf])],
            Abrir(conteudos), 500, CancellationToken.None));
        saida.Length.ShouldBeLessThanOrEqualTo(500);
    }

    [Fact]
    public async Task Pdf_de_mes_vazio_tem_uma_pagina()
    {
        using var saida = new MemoryStream();
        (await PdfAtestadosPacote.GerarAsync(saida, Setembro, [], Abrir(new()), long.MaxValue, CancellationToken.None)).ShouldBe(1);
        using var documento = PdfDocument.Open(saida.ToArray());
        documento.NumberOfPages.ShouldBe(1);
    }

    [Fact]
    public void Dimensoes_das_imagens()
    {
        PdfAtestadosPacote.DimensoesPng(ArquivosFicticios.Png(40, 20)).ShouldBe((40, 20));
        PdfAtestadosPacote.DimensoesJpeg(ArquivosFicticios.JpegCabecalho(300, 600)).ShouldBe((300, 600));
        PdfAtestadosPacote.DimensoesPng([1, 2, 3]).ShouldBeNull();
        PdfAtestadosPacote.DimensoesJpeg([0xFF, 0xD8, 0xFF, 0xD9]).ShouldBeNull();
    }

    /// <summary>Fluxo que não permite posicionar (como um download de bucket): força o caminho do temporário.</summary>
    private sealed class FluxoNaoPosicionavel(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
