using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>docs/04 4-D (M3-a): leitura do Excel do ponto (Q37) por nome de coluna, com planilhas sintéticas.</summary>
public class LeitorPontoExcelTests
{
    private static readonly DateOnly Dia = new(2078, 3, 6);

    private static ResultadoLeituraPonto Ler(byte[] xlsx)
    {
        using var fluxo = new MemoryStream(xlsx);
        return LeitorPontoExcel.Ler(fluxo);
    }

    [Fact]
    public void Le_por_nome_com_ordem_trocada_e_coluna_extra()
    {
        var titulos = Enumerable.Reverse(PlanilhaPonto.Titulos).Append("Coluna Extra").ToList();
        var linha = Enumerable.Reverse(PlanilhaPonto.Trabalhado("Ana Ponto Teste", "M3A-01", Dia)).Append("x").ToArray();

        var leitura = Ler(PlanilhaPonto.Gerar(titulos, [linha]));

        leitura.ColunasFaltando.ShouldBeEmpty();
        var l = leitura.Linhas.ShouldHaveSingleItem();
        l.Linha.ShouldBe(2);
        l.Nome.ShouldBe("Ana Ponto Teste");
        l.Matricula.ShouldBe("M3A-01");
        l.Data.ShouldBe(Dia);
        (l.Entrada1, l.Saida1, l.Entrada2, l.Saida2).ShouldBe((480, 720, 780, 1020));
        l.CargaMinutos.ShouldBe(480);
        l.CargaTexto.ShouldBeNull();
        l.Jornada.ShouldBe("REC - 08H00 ÀS 17H00");
        l.Origem.ShouldBe("Relógio");
        l.HoraIlegivel.ShouldBeFalse();
    }

    [Fact]
    public void Pula_linhas_em_branco_e_cabecalho_repetido()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado("Ana Ponto Teste", "M3A-01", Dia),
            [],
            PlanilhaPonto.Titulos.Cast<object?>().ToArray(), // o arquivo com todos repete o cabeçalho a cada pessoa
            PlanilhaPonto.Trabalhado("Bia Ponto Teste", "M3A-02", Dia),
        ]));

        leitura.Linhas.Select(l => (l.Linha, l.Nome)).ShouldBe([(2, "Ana Ponto Teste"), (5, "Bia Ponto Teste")]);
    }

    [Fact]
    public void Data_em_texto_ou_do_excel_e_matricula_em_numero_ou_texto()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Ana Ponto Teste", 123, "06/03/2078"),
            PlanilhaPonto.Dia("Ana Ponto Teste", "0123", new DateTime(2078, 3, 7)),
        ]));

        leitura.Linhas.Select(l => l.Data).ShouldBe([new DateOnly(2078, 3, 6), new DateOnly(2078, 3, 7)]);
        leitura.Linhas.Select(l => l.Matricula).ShouldBe(["123", "0123"]);
        leitura.Linhas.ShouldAllBe(l => !l.DataIlegivel);
    }

    [Fact]
    public void Horas_em_texto_com_sinal_em_fracao_do_dia_ou_celula_de_hora()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Ana Ponto Teste", "M3A-01", "06/03/2078",
                e1: "08:00", s1: 0.5, e2: new TimeSpan(13, 0, 0), s2: "17:05",
                carga: 8.0 / 24, normais: "8:00", saldo: "-01:30", totalExtra: -1.0 / 24),
        ]));

        var l = leitura.Linhas.ShouldHaveSingleItem();
        (l.Entrada1, l.Saida1, l.Entrada2, l.Saida2).ShouldBe((480, 720, 780, 1025));
        l.CargaMinutos.ShouldBe(480);
        l.NormaisMinutos.ShouldBe(480);
        l.SaldoMinutos.ShouldBe(-90);
        l.TotalExtraMinutos.ShouldBe(-60);
        l.HoraIlegivel.ShouldBeFalse();
    }

    [Fact]
    public void Carga_e_observacao_em_texto_ficam_brutas()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Ana Ponto Teste", "M3A-01", "06/03/2078", carga: "  Folga  Escala ", obs: " Texto ficticio  livre "),
        ]));

        var l = leitura.Linhas.ShouldHaveSingleItem();
        l.CargaMinutos.ShouldBeNull();
        l.CargaTexto.ShouldBe("Folga  Escala"); // bruto: só sem espaços nas pontas
        l.Observacao.ShouldBe("Texto ficticio  livre");
        l.HoraIlegivel.ShouldBeFalse(); // a Carga pode ser texto
    }

    [Fact]
    public void Hora_e_data_ilegiveis_ficam_marcadas()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Ana Ponto Teste", "M3A-01", "06/03/2078", e1: "oito horas"),
            PlanilhaPonto.Dia("Ana Ponto Teste", "M3A-01", "31/02/2078"),
            PlanilhaPonto.Dia("Ana Ponto Teste", "M3A-01", null),
        ]));

        leitura.Linhas[0].HoraIlegivel.ShouldBeTrue();
        leitura.Linhas[0].Entrada1.ShouldBeNull();
        leitura.Linhas[1].DataIlegivel.ShouldBeTrue();
        leitura.Linhas[2].DataIlegivel.ShouldBeTrue(); // vazia numa linha com dados
    }

    [Fact]
    public void Faltando_colunas_obrigatorias()
    {
        var titulos = PlanilhaPonto.Titulos.Where(t => t is not ("Matrícula" or "Carga")).ToList();

        var leitura = Ler(PlanilhaPonto.Gerar(titulos, [["x"]]));

        leitura.ColunasFaltando.ShouldBe(["Matrícula", "Carga"]);
        leitura.Linhas.ShouldBeEmpty();
    }

    [Fact]
    public void Arquivo_real_27_colunas_terceiro_par_e_vazio_em_texto()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Ana Ponto Teste", 12345, "06/03/2078", e1: "08:00", s1: "''", e2: "", s2: "''",
                e3: "18:00", s3: "''", carga: "''", normais: "''", saldo: "", totalExtra: "''", obs: "''"),
        ]));

        var l = leitura.Linhas.ShouldHaveSingleItem();
        (l.Entrada1, l.Saida1, l.Entrada2, l.Saida2, l.Entrada3, l.Saida3).ShouldBe(((int?)480, (int?)null, (int?)null, (int?)null, (int?)1080, (int?)null));
        l.CargaMinutos.ShouldBeNull();
        l.CargaTexto.ShouldBeNull(); // Carga vazia (2 pessoas no arquivo real)
        (l.NormaisMinutos, l.SaldoMinutos, l.TotalExtraMinutos).ShouldBe(((int?)null, (int?)null, (int?)null));
        l.Observacao.ShouldBeNull();
        l.HoraIlegivel.ShouldBeFalse();
        l.BatidaEditada.ShouldBeFalse();
    }

    [Fact]
    public void Layout_da_q37_sem_o_terceiro_par_continua_lido()
    {
        var leitura = Ler(PlanilhaPonto.Gerar([PlanilhaPonto.Trabalhado("Ana Ponto Teste", 12345, Dia)], PlanilhaPonto.SemTerceiroPar));

        leitura.ColunasFaltando.ShouldBeEmpty();
        var l = leitura.Linhas.ShouldHaveSingleItem();
        (l.Entrada1, l.Saida2, l.Entrada3, l.Saida3).ShouldBe(((int?)480, (int?)1020, (int?)null, (int?)null));
    }

    [Fact]
    public void Linha_so_com_vazios_em_texto_e_pulada()
    {
        var vazia = PlanilhaPonto.Titulos.Select(_ => (object?)"''").ToArray();

        var leitura = Ler(PlanilhaPonto.Gerar([vazia, PlanilhaPonto.Trabalhado("Ana Ponto Teste", 12345, Dia)]));

        leitura.Linhas.ShouldHaveSingleItem().Linha.ShouldBe(3);
    }

    [Fact]
    public void Asterisco_marca_batida_editada_e_nunca_torna_a_hora_ilegivel()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Ana Ponto Teste", 12345, "06/03/2078", e1: "08:00*", s1: "12:00", e2: "13:00", s2: "17:00*",
                origem: "Editado"),
            PlanilhaPonto.Dia("Ana Ponto Teste", 12345, "07/03/2078", e1: "08:00", s1: "*", origem: "Editado"),
            PlanilhaPonto.Dia("Ana Ponto Teste", 12345, "08/03/2078", e1: "08:00", s1: "17:00"),
            PlanilhaPonto.Dia("Ana Ponto Teste", 12345, "09/03/2078", e1: "oito*"),
        ]));

        var (editada, soAsterisco, normal, ilegivel) = (leitura.Linhas[0], leitura.Linhas[1], leitura.Linhas[2], leitura.Linhas[3]);
        (editada.Entrada1, editada.Saida2, editada.BatidaEditada, editada.HoraIlegivel).ShouldBe(((int?)480, (int?)1020, true, false));
        editada.Origem.ShouldBe("Editado");
        (soAsterisco.Entrada1, soAsterisco.Saida1, soAsterisco.BatidaEditada, soAsterisco.HoraIlegivel).ShouldBe(((int?)480, (int?)null, true, false));
        (normal.BatidaEditada, normal.HoraIlegivel).ShouldBe((false, false));
        ilegivel.HoraIlegivel.ShouldBeTrue(); // o * não salva o que não é hora
    }

    [Fact]
    public void Jornada_por_dia_e_matriculas_curtas_e_longas()
    {
        var leitura = Ler(PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Dia("Ana Ponto Teste", 0, "02/03/2078", jornada: "MCID - COMPENSAÇÃO"),
            PlanilhaPonto.Dia("Ana Ponto Teste", 1, "03/03/2078"),
            PlanilhaPonto.Dia("Ana Ponto Teste", 1234567890L, "04/03/2078"),
        ]));

        leitura.Linhas.Select(l => l.Jornada).ShouldBe(["MCID - COMPENSAÇÃO", PlanilhaPonto.JornadaPadrao, PlanilhaPonto.JornadaPadrao]);
        leitura.Linhas.Select(l => l.Matricula).ShouldBe(["0", "1", "1234567890"]);
    }

    [Theory]
    [InlineData("08:00*", "08:00", true)]
    [InlineData(" 07:59 * ", "07:59", true)]
    [InlineData("*", "", true)]
    [InlineData("08:00", "08:00", false)]
    [InlineData("-01:30", "-01:30", false)]
    public void Separa_a_marca_de_batida_editada(string celula, string texto, bool editada)
    {
        LeitorPontoExcel.SepararMarcaEditada(celula).ShouldBe((texto, editada));
    }

    [Theory]
    [InlineData("08:00", 480)]
    [InlineData("8:05", 485)]
    [InlineData("-01:30", -90)]
    [InlineData("- 00:15", -15)]
    [InlineData("25:00", 1500)]
    [InlineData("08:00:00", 480)]
    public void Hora_em_texto(string texto, int minutos)
    {
        LeitorPontoExcel.TentarHora(texto, out var lidos).ShouldBeTrue();
        lidos.ShouldBe(minutos);
    }

    [Theory]
    [InlineData("Folga Escala")]
    [InlineData("08h00")]
    [InlineData("08:60")]
    [InlineData("8")]
    [InlineData("")]
    public void Nao_e_hora(string texto)
    {
        LeitorPontoExcel.TentarHora(texto, out _).ShouldBeFalse();
    }
}
