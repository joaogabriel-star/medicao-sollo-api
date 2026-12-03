using System.Globalization;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Tests.Importacao.Ponto;

/// <summary>
/// Gera o PDF de ponto FICTÍCIO (já como palavras posicionadas) que alimenta os testes do interpretador.
/// Coordenadas copiadas da forma do PDF real (só x/y dos rótulos e colunas); nomes, CPFs e matrículas inventados
/// (D8: CPF terminando em XX, último sobrenome só com a inicial).
/// <para>
/// Páginas: 1 = cartão Estendido assinado; 2 = cartão Simples sem assinatura (bloco ICP com letras dobradas, como
/// nos 5 cartões reais sem carimbo); 3 = atestado com texto; 4 = página escaneada (sem texto).
/// </para>
/// O resultado fica em Fixtures/ponto-ficticio.json; o teste <c>Fixture_json_corresponde_ao_gerador</c> confere.
/// </summary>
internal static class GeradorFixturePonto
{
    public const string NomeAlfa = "ALFA FICTICIA DE TESTE M.";
    public const string NomeBeta = "BETA EXEMPLAR DOS TESTES R.";
    public const string NomeGamaTruncado = "GAMA FICTICIO DE T";
    public const string CpfAlfa = "111.222.333-XX";
    public const string CpfBeta = "444.555.666-XX";
    public const string MotivoInventado = "OCORRENCIA NAO MAPEADA";

    private static readonly DateOnly Inicio = new(2026, 8, 1);
    public const string PostoFerista = "RECEPCAO BLOCO A";

    private static readonly string[] Nenhuma = [];
    private static readonly string[] TresBatidas = ["08:00", "12:00", "13:00"];
    private static readonly string[] QuatroBatidas = ["08:00", "12:00", "13:00", "17:00"];
    private static readonly string[] BatidasAjustadas = ["08:00*", "12:00", "13:00", "17:00*"];

    public static IReadOnlyList<PaginaPdf> Gerar() => [CartaoEstendido(), CartaoSimples(), Atestado(), PaginaEscaneada()];

    private static double Y(int indiceDia) => Math.Round(715 - indiceDia * 16.73, 1);

    private static PaginaPdf CartaoEstendido()
    {
        var p = new MontadorPagina(1);
        Cabecalho(p, 1, NomeAlfa, "00123", "ASSISTENTE ADMINISTRATIVO II", "MCID - 08h00 AS 17h00", "01/02/2026",
            "MINISTERIO DAS CIDADES", CpfAlfa);

        p.Texto(17, 732, "DATA").Texto(57.4, 732, "DIA").Texto(85, 732, "POSTO").Texto(148.8, 732, "CARGA")
            .Texto(178.6, 732, "HORARIOS").Texto(274.2, 732, "(-)").Texto(301.9, 732, "(+)").Texto(329.5, 732, "H.E.")
            .Texto(357.2, 732, "B.H.").Texto(384.8, 732, "B.SALDO").Texto(416.7, 732, "OBSERVACOES");

        for (var i = 0; i < 31; i++)
        {
            var data = Inicio.AddDays(i);
            var y = Y(i);
            var (batidas, observacao) = DiaEstendido(data);
            p.Texto(17, y, Data(data)).Texto(57, y, DiaSemana(data)).Texto(85, y, "MCID");
            if (batidas.Length > 0)
            {
                p.Texto(149, y, "08:00").Batidas(179, 16, y, batidas);
            }

            if (batidas.Length is > 0 and < 4)
            {
                p.Texto(274, y, "-04:00").Texto(357, y, "-04:00");
            }

            p.Texto(385, y, batidas.Length == 4 || FimDeSemana(data) ? "00:00" : "-08:00");
            if (observacao is not null)
            {
                p.Texto(417, y, observacao);
            }
        }

        // Rodapé: totais; FALTAS numa linha e ": n ( I = n / J = n )" na de baixo (o y deslocado do PDF real).
        p.Texto(17, 196, "-*-").Texto(57, 196, "-*-").Texto(85, 196, "-*-").Texto(149, 196, "-*-").Texto(179, 196, "-*-")
            .Texto(274, 196, "-04:00").Texto(302, 196, "+00:00").Texto(330, 196, "00:00").Texto(357, 196, "-04:00")
            .Texto(385, 196, "-04:00").Texto(417, 196, "-*-");
        p.Texto(14, 179, "DIAS TRABALHADOS").Texto(77, 179, ": 17").Texto(227, 179, "HE. NOTURNO").Texto(278, 179, ": -")
            .Texto(425, 179, "SALDO MES").Texto(479, 179, ": -00:30:00");
        p.Texto(14, 167, "HRS. TRABALHADAS").Texto(77, 167, ": 132:00:00").Texto(227, 167, "HRS. INTRA").Texto(278, 167, ": -")
            .Texto(425, 167, "FALTAS");
        p.Texto(14, 156, "HRS. PROJECAO").Texto(77, 156, ": 168:00:00").Texto(227, 156, "HRS. ESCALA").Texto(278, 156, ": -")
            .Texto(479, 156, ": 2 ( I = 1 / J = 1 )");
        p.Texto(14, 145, "HE. DIURNO").Texto(77, 145, ": 00:00:00").Texto(227, 145, "ADD. NOTURNO").Texto(278, 145, ": -");
        Assinaturas(p, NomeAlfa, dobrado: false);

        p.Carimbo($"ARQUIVO ASSINADO DIGITALMENTE POR {NomeAlfa} CPF {CpfAlfa} EM 01/09/2026 08:00:00");
        return p.Montar();
    }

    private static (string[] Batidas, string? Observacao) DiaEstendido(DateOnly data) => data.Day switch
    {
        _ when FimDeSemana(data) => (Nenhuma, "FOLGA ESCALA"),
        4 => (Nenhuma, $"ATESTADO MEDICO >> COB.: {NomeGamaTruncado}"),
        5 => (Nenhuma, "COMPENSACAO"),
        6 => (TresBatidas, null),
        7 => (Nenhuma, MotivoInventado),
        10 => (Nenhuma, "ATESTADO DE OBITO"),
        11 => (Nenhuma, "ABONO SEM COMPENSACAO"),
        _ => (QuatroBatidas, null),
    };

    private static PaginaPdf CartaoSimples()
    {
        var p = new MontadorPagina(2);
        Cabecalho(p, 2, NomeBeta, "4567", "TEC SECRETARIADO", "44h - SEG A SEX", "15/03/2026", "MINISTERIO DAS CIDADES",
            CpfBeta);

        p.Texto(17, 732, "DATA").Texto(63.8, 732, "DIA").Texto(95.7, 732, "POSTO").Texto(159.4, 732, "HORARIOS")
            .Texto(255.1, 732, "OBSERVACOES");

        for (var i = 0; i < 31; i++)
        {
            var data = Inicio.AddDays(i);
            var y = Y(i);
            var (batidas, observacao, posto) = DiaSimples(data);
            p.Texto(17, y, Data(data)).Texto(64, y, DiaSemana(data)).Texto(96, y, posto);
            if (batidas.Length > 0)
            {
                p.Batidas(159, 17, y, batidas);
            }

            if (observacao is not null)
            {
                p.Texto(255, y, observacao);
            }
        }

        p.Texto(17, 196, "-*-").Texto(64, 196, "-*-").Texto(96, 196, "-*-").Texto(159, 196, "-*-").Texto(255, 196, "-*-");
        p.Texto(14, 179, "DIAS TRABALHADOS").Texto(77, 179, ": 18").Texto(227, 179, "HE. NOTURNO").Texto(278, 179, ": -")
            .Texto(425, 179, "SALDO ANTERIOR").Texto(479, 179, ": -01:00:00");
        p.Texto(14, 167, "HRS. TRABALHADAS").Texto(77, 167, ": 144:00:00").Texto(227, 167, "HRS. INTRA").Texto(278, 167, ": -")
            .Texto(425, 167, "SALDO MES").Texto(479, 167, ": -02:00:00");
        p.Texto(14, 156, "HRS. PROJECAO").Texto(77, 156, ": 176:00:00").Texto(227, 156, "HRS. ESCALA").Texto(278, 156, ": -")
            .Texto(425, 156, "ACUMULADO").Texto(479, 156, ": -03:00:00");
        p.Texto(14, 145, "HE. DIURNO").Texto(77, 145, ": -").Texto(227, 145, "ADD. NOTURNO").Texto(278, 145, ": -")
            .Texto(425, 145, "FALTAS").Texto(479, 145, ": 3 ( I = 2 / J = 1 )");
        Assinaturas(p, NomeBeta, dobrado: true);

        // Sem carimbo girado: cartão sem assinatura.
        return p.Montar();
    }

    private static (string[] Batidas, string? Observacao, string Posto) DiaSimples(DateOnly data) => data.Day switch
    {
        _ when FimDeSemana(data) => (Nenhuma, "FOLGA ESCALA", PostoFerista),
        3 => (BatidasAjustadas, null, PostoFerista),
        4 => (QuatroBatidas, $"SUB.: {NomeAlfa}", "MCID"),
        5 => (Nenhuma, "FERIAS", PostoFerista),
        6 => (Nenhuma, null, PostoFerista),
        7 => (Nenhuma, "SUSPENSAO", PostoFerista),
        _ => (QuatroBatidas, null, PostoFerista),
    };

    private static PaginaPdf Atestado() =>
        new MontadorPagina(3)
            .Texto(72, 700, "ATESTADO MEDICO")
            .Texto(72, 680, $"Paciente: {NomeAlfa}")
            .Texto(72, 660, $"CPF {CpfAlfa}")
            .Texto(72, 640, "Afastamento de 1 dia a partir de 04/08/2026")
            .Montar();

    private static PaginaPdf PaginaEscaneada() => new MontadorPagina(4).Montar();

    private static void Cabecalho(MontadorPagina p, int pagina, string nome, string matricula, string cargo, string jornada,
        string admissao, string lotacao, string cpf)
    {
        p.Texto(261, 825, "CARTAO PONTO").Texto(473, 825, $"PAGINA {pagina} DE 2");
        p.Texto(235, 814, "PERIODO: 01/08/2026 A 31/08/2026").Texto(473, 814, "EMITIDO EM 01/09/2026 08:00:00");
        p.Texto(14, 797, "EMPRESA").Texto(51, 797, ":").Texto(55, 797, "SOLLO SERVICOS LTDA")
            .Texto(425, 797, "CNPJ").Texto(471, 797, ":").Texto(474, 797, "00.000.000/0000-00");
        p.Texto(14, 785, "NOME").Texto(51, 785, ":").Texto(55, 785, nome)
            .Texto(425, 785, "MATRICULA").Texto(471, 785, ":").Texto(474, 785, matricula);
        p.Texto(14, 774, "CARGO").Texto(51, 774, ":").Texto(55, 774, cargo).Texto(425, 774, "CTPS").Texto(471, 774, ":");
        p.Texto(14, 763, "JORNADA").Texto(51, 763, ":").Texto(55, 763, jornada)
            .Texto(425, 763, "ADMISSAO").Texto(471, 763, ":").Texto(474, 763, admissao);
        p.Texto(14, 751, "LOTACAO").Texto(51, 751, ":").Texto(55, 751, lotacao).Texto(425, 751, "CPF:").Texto(443, 751, cpf);
    }

    /// <summary>Linha de assinatura (nome + empresa) e bloco ICP. "dobrado" repete cada letra 2 vezes, como nos cartões sem carimbo.</summary>
    private static void Assinaturas(MontadorPagina p, string nome, bool dobrado)
    {
        string D(string texto) => dobrado ? string.Concat(texto.Select(c => $"{c}{c}")) : texto;
        p.Texto(14, 60, nome).Texto(272, 60, "SOLLO SERVICOS LTDA");
        p.Texto(99, 30, D("ICP-BRASIL")).Texto(374, 30, "TIRVU TECNOLOGIA DA INFORMACAO LTDA");
        p.Texto(99, 23, D("CNPJ:")).Texto(118, 23, D("00.000.000/0000-00"));
        p.Texto(99, 16, D("ICP-BRASIL")).Texto(386, 16, "CONTATO@TIRVU.COM.BR | HTTPS://TIRVU.COM.BR");
        p.Texto(99, 9, D("HASH:")).Texto(117, 9, D("0000aaaa1111bbbb2222cccc3333dddd4444eeee"));
    }

    private static bool FimDeSemana(DateOnly data) => data.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    private static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string DiaSemana(DateOnly data) => data.DayOfWeek switch
    {
        DayOfWeek.Monday => "SEG",
        DayOfWeek.Tuesday => "TER",
        DayOfWeek.Wednesday => "QUA",
        DayOfWeek.Thursday => "QUI",
        DayOfWeek.Friday => "SEX",
        DayOfWeek.Saturday => "SAB",
        _ => "DOM",
    };

    /// <summary>Monta uma página palavra a palavra. Largura aproximada: 3,2 pontos por caractere.</summary>
    private sealed class MontadorPagina(int numero)
    {
        private const double LarguraCaractere = 3.2;
        private const double Espaco = 2.4;
        private readonly List<PalavraPdf> palavras = [];
        private readonly List<PalavraPdf> giradas = [];

        /// <summary>Uma frase a partir de x: cada palavra vira uma PalavraPdf, na sequência.</summary>
        public MontadorPagina Texto(double x, double y, string frase)
        {
            foreach (var palavra in frase.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var largura = Math.Round(palavra.Length * LarguraCaractere, 1);
                palavras.Add(new PalavraPdf(palavra, x, y, largura, 7));
                x = Math.Round(x + largura + Espaco, 1);
            }

            return this;
        }

        /// <summary>Batidas como no Tirvu: "hh:mm" a cada 20 pontos e "/" entre elas, "distanciaBarra" depois da hora.</summary>
        public MontadorPagina Batidas(double x, double distanciaBarra, double y, string[] horas)
        {
            for (var k = 0; k < horas.Length; k++)
            {
                var xHora = x + 20 * k;
                palavras.Add(new PalavraPdf(horas[k], xHora, y, Math.Round(horas[k].Length * LarguraCaractere, 1), 7));
                if (k < horas.Length - 1)
                {
                    palavras.Add(new PalavraPdf("/", xHora + distanciaBarra, y, 1.6, 7));
                }
            }

            return this;
        }

        /// <summary>Carimbo girado na margem direita, um caractere por palavra (como o PdfPig devolve o texto Rotate270).</summary>
        public MontadorPagina Carimbo(string frase)
        {
            var y = 700.0;
            foreach (var c in frase.Where(c => c != ' '))
            {
                giradas.Add(new PalavraPdf(c.ToString(), 585, Math.Round(y, 1), 4.6, 3.2));
                y -= 4.6;
            }

            return this;
        }

        public PaginaPdf Montar() => new(numero, 595.3, 841.9, palavras, giradas);
    }
}
