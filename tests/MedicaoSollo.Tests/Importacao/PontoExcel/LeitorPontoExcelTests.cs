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
