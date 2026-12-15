using MedicaoSollo.Api.ComandosLocais;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>
/// 4-D bis, passo 3: as contagens do <c>verificar-ponto</c> (puro), com um .xlsx sintético nas formas do arquivo real.
/// A saída nunca traz nome, matrícula ou observação.
/// </summary>
public class VerificacaoPontoTests
{
    private static readonly Guid Contrato = Guid.NewGuid();
    private static readonly MesCompetencia Novembro = MesCompetencia.De(2078, 11);
    private const string Zuleica = "Zuleica Verificacao Teste";
    private const string Xavier = "Xavier Verificacao Teste";
    private const string Quiteria = "Quiteria Desconhecida Teste";
    private const string TextoLivre = "Texto Livre Verificacao";

    private static Colaborador Pessoa(string nome, string matricula, int n)
    {
        var c = new Colaborador(Contrato, CpfFicticio.Gerar($"8209900{n:00}"), nome, new DateOnly(2077, 1, 1));
        c.RegistrarMatricula(matricula);
        return c;
    }

    private static string D(int dia, int mes = 11) => $"{dia:00}/{mes:00}/2078";

    private static object?[] Trabalhado(string nome, object matricula, string data) =>
        PlanilhaPonto.Dia(nome, matricula, data, e1: "08:00", s1: "12:00", e2: "13:00", s2: "17:00");

    /// <summary>17 linhas: 14 da Zuleica (10 aceitas e uma de cada rejeição), 2 de quem não vincula e 1 do Xavier.</summary>
    private static IReadOnlyList<LinhaPontoExcel> Linhas()
    {
        var xlsx = PlanilhaPonto.Gerar(
        [
            Trabalhado(Zuleica, 12345, D(1)),
            PlanilhaPonto.Dia(Zuleica, 12345, D(2), e1: "08:00", s1: "10:00", e2: "11:00", s2: "17:00",
                obs: "Lanç. Operacional - MCID - DECLARAÇÃO COMP."),                         // comparecimento com 4 batidas
            PlanilhaPonto.Dia(Zuleica, 12345, D(3), e1: "''", s1: "''", obs: "''"),           // falta pura
            PlanilhaPonto.Dia(Zuleica, 12345, D(4), obs: TextoLivre),                          // sem tradução
            PlanilhaPonto.Dia(Zuleica, 12345, D(5), e1: "08:00*", s1: "12:00", e2: "13:00", s2: "17:00"),
            PlanilhaPonto.Dia(Zuleica, 12345, D(6), carga: "''"),                              // sem jornada
            PlanilhaPonto.Dia(Zuleica, 12345, D(7), carga: "Folga Escala"),
            PlanilhaPonto.Dia(Zuleica, 12345, D(9), carga: "00:00"),                           // Folga por Carga 0:00
            Trabalhado(Zuleica, 12345, D(10)),                                                  // corte
            PlanilhaPonto.Dia(Zuleica, 12345, D(11)),                                           // futuro
            Trabalhado(Zuleica, 12345, D(1, 12)),                                               // DATA_FORA_DO_MES
            Trabalhado(Zuleica, 12345, D(1)),                                                   // DIA_REPETIDO
            PlanilhaPonto.Dia(Zuleica, 12345, D(8), e1: "8h00"),                                // HORA_INVALIDA
            Trabalhado(Zuleica, 12345, "31/02/2078"),                                           // DATA_INVALIDA
            Trabalhado(Quiteria, 1, D(1)),                                                      // "1" não vincula
            Trabalhado(Quiteria, 1, D(2)),
            Trabalhado(Xavier, 0, D(1)),                                                        // "0": pelo nome
        ]);
        return LeitorPontoExcel.Ler(new MemoryStream(xlsx)).Linhas;
    }

    private static RelatorioVerificacaoPonto Relatorio(IReadOnlyList<LinhaPontoExcel> linhas)
    {
        var resultado = ImportacaoPontoExcel.Aplicar(
            linhas, [Pessoa(Zuleica, "12345", 8), Pessoa(Xavier, "0", 9)], Novembro, VerificacaoPonto.IndiceSeed());
        return VerificacaoPonto.Montar(linhas, resultado, Novembro);
    }

    [Fact]
    public void Conta_linhas_colaboradores_vinculos_situacoes_e_rejeicoes()
    {
        var r = Relatorio(Linhas());

        (r.Mes, r.LinhasLidas, r.Colaboradores, r.Vinculados, r.NaoVinculados, r.LinhasNaoVinculadas)
            .ShouldBe(("2078-11", 17, 3, 2, 1, 2));
        (r.DiasAceitos, r.DataCorte, r.DiasComBatidaEditada, r.FolgasPorCargaZero)
            .ShouldBe((11, (DateOnly?)new DateOnly(2078, 11, 10), 1, 1));
        r.Situacoes.ShouldBe(
        [
            (SituacaoDiaPonto.Trabalhado, 4), (SituacaoDiaPonto.BatidaIncompleta, 0), (SituacaoDiaPonto.Folga, 2),
            (SituacaoDiaPonto.Ocorrencia, 1), (SituacaoDiaPonto.OcorrenciaNaoReconhecida, 1), (SituacaoDiaPonto.SemBatida, 1),
            (SituacaoDiaPonto.Futuro, 1), (SituacaoDiaPonto.SemJornada, 1),
        ]);
        r.Rejeicoes.ShouldBe(
        [
            (MotivosRejeicaoPonto.DataInvalida, 1), (MotivosRejeicaoPonto.DataForaDoMes, 1),
            (MotivosRejeicaoPonto.HoraInvalida, 1), (MotivosRejeicaoPonto.DiaRepetido, 1),
        ]);
        r.NaoReconhecidas.ShouldBe([new TextoCargaContado(TextoLivre, 1)]);
    }

    [Fact]
    public void Saida_so_com_contagens_e_os_textos_so_quando_pedidos()
    {
        var r = Relatorio(Linhas());

        var semTextos = string.Join('\n', VerificacaoPonto.Linhas(r, "seed da 4-D bis", 11, mostrarTextos: false));
        semTextos.ShouldContain("Linhas lidas: 17");
        semTextos.ShouldContain("Folga por Carga 0:00 (sem batida, já contada em Folga): 1");
        semTextos.ShouldContain("Não vinculados: 1 (2 linhas)");
        semTextos.ShouldContain("  SemJornada: 1");
        semTextos.ShouldContain("  DIA_REPETIDO: 1");
        semTextos.ShouldContain($"texto com {TextoLivre.Length} caracteres: 1");
        foreach (var proibido in new[] { "Zuleica", "Xavier", "Quiteria", "12345", TextoLivre, "MCID", "Folga Escala" })
        {
            semTextos.ShouldNotContain(proibido);
        }

        var comTextos = string.Join('\n', VerificacaoPonto.Linhas(r, "seed da 4-D bis", 11, mostrarTextos: true));
        comTextos.ShouldContain($"\"{TextoLivre}\": 1");
        comTextos.ShouldNotContain("Zuleica");
    }

    [Fact]
    public void Mes_mais_frequente_do_arquivo()
    {
        VerificacaoPonto.MesMaisFrequente(Linhas()).ShouldBe(Novembro);
        VerificacaoPonto.MesMaisFrequente([]).ShouldBeNull();

        // Empate: o mais antigo.
        var empate = LeitorPontoExcel.Ler(new MemoryStream(PlanilhaPonto.Gerar(
        [
            Trabalhado(Zuleica, 12345, D(1, 12)),
            Trabalhado(Zuleica, 12345, D(1, 11)),
        ]))).Linhas;
        VerificacaoPonto.MesMaisFrequente(empate).ShouldBe(Novembro);
    }

    [Fact]
    public void Indice_do_seed_tem_os_11_textos()
    {
        VerificacaoPonto.IndiceSeed().Count.ShouldBe(TraducaoOcorrenciaPonto.Seed.Count);
    }

    [Fact]
    public void Argumentos_do_comando()
    {
        ComandoVerificarPonto.LerArgumentos(["verificar-ponto", "a.xlsx"])
            .ShouldBe(new ComandoVerificarPonto.Argumentos("a.xlsx", null, false, false));
        ComandoVerificarPonto.LerArgumentos(["verificar-ponto", "a.xlsx", "2078-11", "--traducoes-padrao", "--mostrar-textos"])
            .ShouldBe(new ComandoVerificarPonto.Argumentos("a.xlsx", "2078-11", true, true));
        ComandoVerificarPonto.LerArgumentos(["verificar-ponto", "--mostrar-textos", "a.xlsx"])
            .ShouldBe(new ComandoVerificarPonto.Argumentos("a.xlsx", null, false, true));

        ComandoVerificarPonto.LerArgumentos(["verificar-ponto"]).ShouldBeNull();
        ComandoVerificarPonto.LerArgumentos(["verificar-ponto", "a.xlsx", "2078-11", "sobra"]).ShouldBeNull();
        ComandoVerificarPonto.LerArgumentos(["verificar-ponto", "a.xlsx", "--gravar"]).ShouldBeNull();
        ComandoVerificarPonto.LerArgumentos(["seed"]).ShouldBeNull();
    }
}
