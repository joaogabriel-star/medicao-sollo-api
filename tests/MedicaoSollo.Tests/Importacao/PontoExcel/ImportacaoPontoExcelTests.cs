using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>docs/04 4-D (M3-a): vínculo, rejeições e dataCorte da importação do ponto (puro).</summary>
public class ImportacaoPontoExcelTests
{
    private static readonly Guid Contrato = Guid.NewGuid();
    private static readonly MesCompetencia Marco = MesCompetencia.De(2078, 3);

    private static Colaborador Pessoa(string nome, string? matricula, int n)
    {
        var c = new Colaborador(Contrato, CpfFicticio.Gerar($"8209900{n:00}"), nome, new DateOnly(2077, 1, 1));
        if (matricula is not null)
        {
            c.RegistrarMatricula(matricula);
        }

        return c;
    }

    private static DateOnly D(int dia) => new(2078, 3, dia);

    private static LinhaPontoExcel L(int linha, string? matricula, string? nome, DateOnly? data,
        int? entrada = 480, int? saida = 1020, string? cargaTexto = null, bool horaIlegivel = false) =>
        new(linha, matricula, nome, data, data is null, null, null, entrada, saida, null, null,
            cargaTexto is null ? 480 : null, cargaTexto, null, null, null, null, horaIlegivel);

    private static readonly Colaborador Ana = Pessoa("Ana Ponto Teste", "0123", 1);
    private static readonly Colaborador Bia = Pessoa("Bia Ponto Teste", "M-77", 2);
    private static readonly Colaborador Caio = Pessoa("Caio Ponto Teste", null, 3);
    private static readonly Colaborador Duda1 = Pessoa("Duda Ponto Teste", "D-1", 4);
    private static readonly Colaborador Duda2 = Pessoa("Duda Ponto Teste", "D-2", 5);
    private static readonly Colaborador[] Todos = [Ana, Bia, Caio, Duda1, Duda2];

    [Fact]
    public void Vincula_pela_matricula_em_numero_ou_texto_e_depois_pelo_nome()
    {
        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "123", "Outro Nome Qualquer", D(2)),   // número: perdeu o zero de "0123"
            L(3, "m-77", null, D(2)),                    // texto, sem caixa
            L(4, "9999", "caio  ponto teste", D(2)),     // matrícula desconhecida: vale o nome
            L(5, null, "Duda Ponto Teste", D(2)),         // nome com dois candidatos: ninguém
            L(6, "D-2", "Duda Ponto Teste", D(2)),        // a matrícula desempata
        ], Todos, Marco);

        r.Dias.Select(d => d.ColaboradorId).ShouldBe([Ana.Id, Bia.Id, Caio.Id, Duda2.Id]);
        r.NaoVinculados.ShouldBe([new NaoVinculadoPonto(null, "Duda Ponto Teste")]);
        r.Rejeitadas.ShouldBeEmpty();
    }

    [Fact]
    public void Matricula_com_menos_de_3_digitos_vincula_so_pelo_nome()
    {
        var zeca = Pessoa("Zeca Ponto Teste", "1", 6);
        var lia = Pessoa("Lia Ponto Teste", "1234567890", 7);

        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "1", "Zeca Ponto Teste", D(2)),      // "1" não vale: achado pelo nome
            L(3, "1", "Nome Desconhecido", D(2)),     // antes iria para o Zeca pela matrícula; agora ninguém
            L(4, "0", "Ana Ponto Teste", D(2)),       // "0" não vale: achado pelo nome
            L(5, "1234567890", "Outro Nome", D(2)),   // 10 dígitos: vale a matrícula
        ], [.. Todos, zeca, lia], Marco);

        r.Dias.Select(d => d.ColaboradorId).ShouldBe([zeca.Id, Ana.Id, lia.Id]);
        r.NaoVinculados.ShouldBe([new NaoVinculadoPonto("1", "Nome Desconhecido")]);
    }

    [Fact]
    public void Nao_vinculado_aparece_uma_vez_e_nao_e_gravado()
    {
        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "5555", "Fora Ponto Teste", D(2)),
            L(3, "5555", "Fora Ponto Teste", D(3)),
            L(4, "5555", "Fora Ponto Teste", D(4)),
        ], Todos, Marco);

        r.Dias.ShouldBeEmpty();
        r.Colaboradores.ShouldBeEmpty();
        r.NaoVinculados.ShouldBe([new NaoVinculadoPonto("5555", "Fora Ponto Teste")]);
    }

    [Fact]
    public void Rejeita_data_invalida_fora_do_mes_hora_invalida_e_dia_repetido()
    {
        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "0123", null, null),
            L(3, "0123", null, new DateOnly(2078, 2, 28)),
            L(4, "0123", null, new DateOnly(2078, 4, 1)),
            L(5, "0123", null, D(3), horaIlegivel: true),
            L(6, "0123", null, D(4), entrada: 470),
            L(7, "0123", null, D(4), entrada: 999), // repetido: vale a primeira
        ], Todos, Marco);

        r.Rejeitadas.ShouldBe(
        [
            new LinhaRejeitadaPonto(2, MotivosRejeicaoPonto.DataInvalida),
            new LinhaRejeitadaPonto(3, MotivosRejeicaoPonto.DataForaDoMes),
            new LinhaRejeitadaPonto(4, MotivosRejeicaoPonto.DataForaDoMes),
            new LinhaRejeitadaPonto(5, MotivosRejeicaoPonto.HoraInvalida),
            new LinhaRejeitadaPonto(7, MotivosRejeicaoPonto.DiaRepetido),
        ]);
        r.Dias.ShouldHaveSingleItem().Dados.Entrada1.ShouldBe(470);
    }

    [Fact]
    public void Data_corte_e_a_maior_data_com_batida()
    {
        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "0123", null, D(2)),
            L(3, "0123", null, D(10), entrada: 480, saida: null), // só a entrada (dia da exportação) conta
            L(4, "0123", null, D(11), entrada: null, saida: null),
            L(5, "M-77", null, D(12), entrada: null, saida: null, cargaTexto: "Folga Escala"),
        ], Todos, Marco);

        r.DataCorte.ShouldBe(D(10));

        ImportacaoPontoExcel.Aplicar([L(2, "0123", null, D(2), entrada: null, saida: null)], Todos, Marco)
            .DataCorte.ShouldBeNull();
    }

    [Fact]
    public void Colaboradores_presentes_sao_so_os_com_dia_aceito()
    {
        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "0123", null, D(2)),
            L(3, "M-77", null, new DateOnly(2078, 4, 2)), // Bia só com dia fora do mês: não é substituída
        ], Todos, Marco);

        r.Colaboradores.ShouldBe([Ana.Id]);
    }

    [Fact]
    public void Nao_reconhecidas_sao_os_textos_sem_traducao_contados_pelo_texto_normalizado()
    {
        LinhaPontoExcel[] linhas =
        [
            L(2, "0123", null, D(2), null, null, "Folga Escala"),
            L(3, "0123", null, D(3), null, null, "FOLGA  ESCALA"),
            L(4, "0123", null, D(4), null, null, "Ocorrencia Ficticia"),
            L(5, "0123", null, D(5), null, null, " ocorrência  fictícia "),
        ];

        // Sem tradução nenhuma, todo texto é não reconhecido.
        ImportacaoPontoExcel.Aplicar(linhas, Todos, Marco).NaoReconhecidas
            .ShouldBe([new TextoCargaContado("Folga Escala", 2), new TextoCargaContado("Ocorrencia Ficticia", 2)]);

        var traducoes = new Dictionary<string, TipoTraducaoPonto> { ["FOLGA ESCALA"] = TipoTraducaoPonto.Folga };
        var r = ImportacaoPontoExcel.Aplicar(linhas, Todos, Marco, traducoes);

        r.NaoReconhecidas.ShouldBe([new TextoCargaContado("Ocorrencia Ficticia", 2)]);
        r.Dias.Select(d => d.Situacao).ShouldBe(
        [
            SituacaoDiaPonto.Folga, SituacaoDiaPonto.Folga,
            SituacaoDiaPonto.OcorrenciaNaoReconhecida, SituacaoDiaPonto.OcorrenciaNaoReconhecida,
        ]);
    }

    [Fact]
    public void Nao_reconhecidas_incluem_as_observacoes_sem_traducao_qualquer_que_seja_a_situacao()
    {
        var traducoes = TraducaoOcorrenciaPonto.Seed.ToDictionary(s => ClassificacaoDiaPonto.ChaveTexto(s.Texto), s => s.Tipo);
        LinhaPontoExcel[] linhas =
        [
            L(2, "0123", null, D(2)) with { Observacao = "FALTA" },                                  // traduzida
            L(3, "0123", null, D(3)) with { Observacao = "Observacao Ficticia" },                    // sem tradução
            L(4, "0123", null, D(4), null, null) with { Observacao = " observação  fictícia " },     // a mesma, normalizada
            L(5, "0123", null, D(5), cargaTexto: "Carga Ficticia") with { Observacao = "FALTA" },    // Carga sem tradução
        ];

        var r = ImportacaoPontoExcel.Aplicar(linhas, Todos, Marco, traducoes);

        r.NaoReconhecidas.ShouldBe([new TextoCargaContado("Observacao Ficticia", 2), new TextoCargaContado("Carga Ficticia", 1)]);
        r.Dias.Select(d => d.Situacao).ShouldBe(
        [
            SituacaoDiaPonto.Ocorrencia, SituacaoDiaPonto.OcorrenciaNaoReconhecida,
            SituacaoDiaPonto.OcorrenciaNaoReconhecida, SituacaoDiaPonto.Ocorrencia,
        ]);
    }

    [Fact]
    public void Situacao_usa_a_data_corte_do_proprio_arquivo()
    {
        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "0123", null, D(2)),
            L(3, "0123", null, D(9), entrada: null, saida: null),   // antes do corte, sem batida
            L(4, "0123", null, D(10), entrada: 480, saida: null),   // dia da exportação: só a entrada
            L(5, "0123", null, D(11), entrada: null, saida: null),  // depois do corte
        ], Todos, Marco);

        r.DataCorte.ShouldBe(D(10));
        r.Dias.Select(d => d.Situacao).ShouldBe(
        [
            SituacaoDiaPonto.Trabalhado, SituacaoDiaPonto.SemBatida, SituacaoDiaPonto.BatidaIncompleta, SituacaoDiaPonto.Futuro,
        ]);
    }

    [Theory]
    [InlineData("0123", "123")]
    [InlineData("123", "123")]
    [InlineData("000", "0")]
    [InlineData(" m-77 ", "M-77")]
    public void Chave_da_matricula(string matricula, string chave)
    {
        ImportacaoPontoExcel.ChaveMatricula(matricula).ShouldBe(chave);
    }
}
