using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia.Imr;
using MedicaoSollo.Infrastructure.Seed;

namespace MedicaoSollo.Tests.Conferencia.Imr;

/// <summary>IMR automático e C06 (D29). Colaboradores fictícios, só ids.</summary>
public sealed class CalculadoraImrTests
{
    private static readonly Dictionary<IndicadorImr, int> Pontos = DadosSeed.PontosImrPadrao();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();

    private static PendenciaImr P(RegraId regra, Guid? colaborador, StatusPendencia status = StatusPendencia.Aberta,
        Severidade severidade = Severidade.Pendencia) => new(Guid.NewGuid(), regra, severidade, status, colaborador);

    private static ItemImrCalculado Item(IReadOnlyList<ItemImrCalculado> itens, IndicadorImr indicador) =>
        itens.Single(i => i.Indicador == indicador);

    [Fact]
    public void Gabarito_de_outubro_2026_15_pontos_na_tolerancia()
    {
        // 2 dias sem cobertura × 5 + 1 controle de ponto × 5 = 15 pontos, faixa de tolerância, 100% da fatura.
        var itens = CalculadoraImr.ItensAutomaticos([P(RegraId.R01, Ana), P(RegraId.R01, Ana), P(RegraId.R13, Bruno)], Pontos);

        var imr = CalculadoraImr.Calcular(itens, DadosSeed.FaixasImrPadrao(), 1_000_000m);

        (imr.PontosTotal, imr.Faixa, imr.DescontoPercentual, imr.ValorDesconto).ShouldBe((15, 0, 0m, 0m));
        (Item(itens, IndicadorImr.Cobertura).Ocorrencias, Item(itens, IndicadorImr.Cobertura).Subtotal).ShouldBe((2, 10));
        (Item(itens, IndicadorImr.ControlePonto).Ocorrencias, Item(itens, IndicadorImr.ControlePonto).Subtotal).ShouldBe((1, 5));
    }

    [Fact]
    public void Um_item_por_indicador_automatico_mesmo_sem_ocorrencias()
    {
        var itens = CalculadoraImr.ItensAutomaticos([], Pontos);

        itens.Select(i => i.Indicador).ToArray().ShouldBe(new[]
        {
            IndicadorImr.Cobertura, IndicadorImr.GestaoJornada, IndicadorImr.ControlePonto, IndicadorImr.QualificacaoTecnica,
        });
        itens.ShouldAllBe(i => i.Ocorrencias == 0 && i.Origem == OrigemItemImr.Automatico && i.PendenciaIds.Count == 0);
        itens.Select(i => i.PontosPorOcorrencia).ToArray().ShouldBe(new[] { 5, 5, 5, 2 });
    }

    [Theory]
    [InlineData(RegraId.R01, IndicadorImr.Cobertura)]
    [InlineData(RegraId.R11, IndicadorImr.GestaoJornada)]
    [InlineData(RegraId.R13, IndicadorImr.ControlePonto)]
    [InlineData(RegraId.R14, IndicadorImr.ControlePonto)]
    [InlineData(RegraId.R07, IndicadorImr.QualificacaoTecnica)]
    public void Regras_que_geram_imr(RegraId regra, IndicadorImr indicador)
    {
        CalculadoraImr.Indicador(regra).ShouldBe(indicador);
    }

    [Theory]
    [InlineData(RegraId.R02)]
    [InlineData(RegraId.R04)]
    [InlineData(RegraId.R05)]
    [InlineData(RegraId.R08)]
    [InlineData(RegraId.R09)]
    [InlineData(RegraId.R12)] // Q15: advertência, sem IMR
    [InlineData(RegraId.R15)]
    [InlineData(RegraId.R19)]
    [InlineData(RegraId.R21)]
    public void Regras_sem_imr(RegraId regra)
    {
        CalculadoraImr.Indicador(regra).ShouldBeNull();
        CalculadoraImr.PontosDaRegra(regra, Pontos).ShouldBeNull();
        CalculadoraImr.ItensAutomaticos([P(regra, Ana)], Pontos).Sum(i => i.Subtotal).ShouldBe(0);
    }

    [Fact]
    public void Controle_de_ponto_e_qualificacao_contam_por_funcionario()
    {
        var r13 = P(RegraId.R13, Ana);
        var r14 = P(RegraId.R14, Ana);
        var itens = CalculadoraImr.ItensAutomaticos(
            [r13, r14, P(RegraId.R14, Bruno), P(RegraId.R07, Ana), P(RegraId.R11, Ana), P(RegraId.R11, Bruno)], Pontos);

        var controle = Item(itens, IndicadorImr.ControlePonto);
        controle.Ocorrencias.ShouldBe(2);                  // Ana (R13 e R14) uma vez + Bruno
        controle.PendenciaIds.Count.ShouldBe(3);           // mas todas as pendências ficam ligadas ao item
        controle.PendenciaIds.ShouldContain(r13.Id);
        controle.PendenciaIds.ShouldContain(r14.Id);
        Item(itens, IndicadorImr.QualificacaoTecnica).Subtotal.ShouldBe(2);
        Item(itens, IndicadorImr.GestaoJornada).OcorrenciasPossiveis.ShouldBe(2); // Q30: abertas, só possíveis
    }

    [Fact]
    public void Q30_gestao_de_jornada_so_pontua_com_a_pendencia_mantida()
    {
        var mantida = P(RegraId.R11, Ana, StatusPendencia.Mantida);
        var aberta = P(RegraId.R11, Bruno);
        var respondida = P(RegraId.R11, Guid.NewGuid(), StatusPendencia.Respondida);
        var sanada = P(RegraId.R11, Guid.NewGuid(), StatusPendencia.Sanada);
        var itens = CalculadoraImr.ItensAutomaticos([mantida, aberta, respondida, sanada, P(RegraId.R01, Ana)], Pontos);

        var jornada = Item(itens, IndicadorImr.GestaoJornada);
        (jornada.Ocorrencias, jornada.Subtotal, jornada.OcorrenciasPossiveis, jornada.SubtotalPossivel).ShouldBe((1, 5, 2, 10));
        jornada.PendenciaIds.OrderBy(i => i).ToArray().ShouldBe(new[] { mantida.Id, aberta.Id, respondida.Id }.OrderBy(i => i).ToArray());

        var imr = CalculadoraImr.Calcular(itens, DadosSeed.FaixasImrPadrao(), 0m);
        (imr.PontosTotal, imr.PontosPossiveis).ShouldBe((10, 10)); // R01 5 + R11 mantida 5; possíveis à parte, fora da faixa
    }

    [Fact]
    public void Possiveis_nao_mudam_a_faixa()
    {
        // 30 colaboradores com R11 aberta = 150 pontos possíveis; a faixa continua a de 0 ponto.
        var abertas = Enumerable.Range(0, 30).Select(_ => P(RegraId.R11, Guid.NewGuid())).ToList();

        var imr = CalculadoraImr.Calcular(CalculadoraImr.ItensAutomaticos(abertas, Pontos), DadosSeed.FaixasImrPadrao(), 1_000m);

        (imr.PontosTotal, imr.PontosPossiveis, imr.Faixa, imr.DescontoPercentual, imr.ValorDesconto).ShouldBe((0, 150, 0, 0m, 0m));
    }

    [Theory]
    [InlineData(IndicadorImr.Cobertura)]
    [InlineData(IndicadorImr.ControlePonto)]
    [InlineData(IndicadorImr.QualificacaoTecnica)]
    public void Demais_indicadores_nao_tem_possiveis(IndicadorImr indicador)
    {
        CalculadoraImr.SoComMantida(indicador).ShouldBeFalse();
    }

    [Theory]
    [InlineData(StatusPendencia.Aberta, 1)]
    [InlineData(StatusPendencia.Respondida, 1)]
    [InlineData(StatusPendencia.Mantida, 1)]
    [InlineData(StatusPendencia.Sanada, 0)]
    [InlineData(StatusPendencia.AceitaPelaFiscalizacao, 0)]
    [InlineData(StatusPendencia.ResolvidaPorReprocessamento, 0)]
    public void So_pendencia_de_pe_conta(StatusPendencia status, int ocorrencias)
    {
        Item(CalculadoraImr.ItensAutomaticos([P(RegraId.R01, Ana, status)], Pontos), IndicadorImr.Cobertura)
            .Ocorrencias.ShouldBe(ocorrencias);
    }

    [Fact]
    public void Aviso_nao_conta()
    {
        Item(CalculadoraImr.ItensAutomaticos([P(RegraId.R14, Ana, severidade: Severidade.Aviso)], Pontos), IndicadorImr.ControlePonto)
            .Ocorrencias.ShouldBe(0);
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(25, 0, 0)]
    [InlineData(26, 1, 1)]
    [InlineData(35, 1, 1)]
    [InlineData(36, 2, 2)]
    [InlineData(45, 3, 4)]
    [InlineData(55, 4, 6)]
    [InlineData(66, 5, 8)] // D11
    [InlineData(74, 5, 8)]
    [InlineData(75, 6, 10)]
    [InlineData(91, 7, 12)]
    [InlineData(100, 7, 12)]
    [InlineData(101, 8, 15)]
    [InlineData(1130, 8, 15)]
    public void Faixa_e_desconto_da_c06(int pontos, int faixa, int percentual)
    {
        var itens = new[] { new ItemImrCalculado(IndicadorImr.Cracha, 1, pontos, OrigemItemImr.Manual, Array.Empty<Guid>()) };

        var imr = CalculadoraImr.Calcular(itens, DadosSeed.FaixasImrPadrao(), 0m);

        (imr.PontosTotal, imr.Faixa, imr.DescontoPercentual).ShouldBe((pontos, faixa, (decimal)percentual));
    }

    [Fact]
    public void Valor_do_desconto_arredonda_a_2_casas()
    {
        var itens = new[] { new ItemImrCalculado(IndicadorImr.Cobertura, 5, 14, OrigemItemImr.Automatico, Array.Empty<Guid>()) }; // 70 pts

        var imr = CalculadoraImr.Calcular(itens, DadosSeed.FaixasImrPadrao(), 123_456.78m);

        (imr.DescontoPercentual, imr.BaseDesconto, imr.ValorDesconto).ShouldBe((8m, 123_456.78m, 9_876.54m)); // 9.876,5424
    }

    [Fact]
    public void Itens_manuais_somam_com_os_automaticos()
    {
        var itens = CalculadoraImr.ItensAutomaticos([P(RegraId.R01, Ana)], Pontos)
            .Append(new ItemImrCalculado(IndicadorImr.Cracha, 2, 3, OrigemItemImr.Manual, Array.Empty<Guid>(), "Observação fictícia"))
            .ToList();

        CalculadoraImr.Calcular(itens, DadosSeed.FaixasImrPadrao(), 0m).PontosTotal.ShouldBe(11);
    }

    [Theory]
    [InlineData(true, 11_000)]  // depois da glosa: P + VA
    [InlineData(false, 12_400)] // valor cheio: E + VA
    public void Base_do_desconto_q18_bis(bool sobreFaturaPosGlosa, int esperado)
    {
        var linhas = new[]
        {
            new LinhaMedicao { ValorPosto = 6_000m, TotalPosto = 5_000m, VaTotal = 700m },
            new LinhaMedicao { ValorPosto = 5_000m, TotalPosto = 4_600m, VaTotal = 700m },
        };

        CalculadoraImr.Base(linhas, sobreFaturaPosGlosa).ShouldBe((decimal)esperado);
    }
}
