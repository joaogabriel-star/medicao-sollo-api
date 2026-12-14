using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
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
    public void Textos_da_carga_sao_contados_pelo_texto_normalizado()
    {
        var r = ImportacaoPontoExcel.Aplicar(
        [
            L(2, "0123", null, D(2), null, null, "Folga Escala"),
            L(3, "0123", null, D(3), null, null, "FOLGA  ESCALA"),
            L(4, "0123", null, D(4), null, null, "Ocorrencia Ficticia"),
        ], Todos, Marco);

        r.TextosCarga.ShouldBe([new TextoCargaContado("Folga Escala", 2), new TextoCargaContado("Ocorrencia Ficticia", 1)]);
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
