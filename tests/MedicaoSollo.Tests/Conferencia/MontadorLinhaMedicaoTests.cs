using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// Linha da medição montada de uma linha da planilha + o cartão. Novembro/2026 fictício: 30 dias, 21 úteis.
/// Tabela do cargo: posto 6000 (diária 200), remuneração 3000, VA 46,38. Cartão padrão: atestado COBERTO no 3,
/// atestado sem cobertura no 4 e falta no 5 → ponto: K 30, L 3, O 1, 28 dias pagos, 20 dias de VA.
/// </summary>
public sealed class MontadorLinhaMedicaoTests
{
    private static readonly Guid Competencia = Guid.NewGuid();
    private static readonly Cargo Cargo = new(Guid.NewGuid(), "Cargo Fictício", null, null);
    private static readonly ValorCargo Tabela = Cargo.DefinirNovaVigencia(6000m, 3000m, 46.38m, new DateOnly(2026, 1, 1));
    private static readonly Colaborador Colaborador = new(Guid.NewGuid(), "105.000.001-XX", "COLABORADOR FICTICIO", new DateOnly(2020, 1, 1));
    private static readonly DateTimeOffset Agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static ParametrosContrato Parametros() => new()
    {
        DivisorHoraDia = 8.8m,
        Percentuais = CalculadoraMedicaoTests.D16,
        ToleranciaValoresReais = 0.05m,
    };

    private static LancamentoPlanilha Lancamento(
        decimal? k = 30, decimal? l = null, decimal? o = null, decimal? e = 6000m, decimal? f = 3000m, decimal? vaDia = 46.38m,
        decimal? vaDias = 20, DateOnly? demissao = null) => new()
    {
        LinhaPlanilha = 12,
        Admissao = new DateOnly(2020, 1, 1),
        Demissao = demissao,
        FaltaDias = l,
        Cobertura = o,
        OptanteVt = false,
        Calculados = new ValoresPlanilhaSollo { DiasFaturados = k, ValorPosto = e, Remuneracao = f, ValorVaDia = vaDia, DiasVa = vaDias },
    };

    private static Func<DateOnly, DiaLido?> CartaoPadrao => d => d.Day switch
    {
        3 or 4 => Dia(d, "ATESTADO MEDICO", 0),
        5 => Dia(d, "FALTA", 0),
        _ => null,
    };

    private static LinhaConferida Montar(
        LancamentoPlanilha lancamento, Func<DateOnly, DiaLido?>? trocar = null, bool semCartao = false, ParametrosContrato? p = null,
        IReadOnlySet<DateOnly>? dispensas = null, TabelaCargoMes? tabela = null)
    {
        var cartao = Cartao(20, trocar ?? CartaoPadrao);
        var calendario = CalendarioCompetencia.Montar(Novembro, [cartao], []);
        var conferencia = new CartaoConferencia(
            cartao.Pagina, Colaborador.Id, [Colaborador.Nome], true,
            AvaliadorDias.Avaliar(cartao, calendario, meioPeriodoSemBatidaEhAusencia: true),
            new Dictionary<DateOnly, Guid>());
        var conciliacao = new ResultadoConciliacao(
            [new Cobertura { TitularId = Colaborador.Id, Data = Nov(3), Efetiva = true }], [], 0);

        return MontadorLinhaMedicao.Montar(
            Competencia, Novembro, lancamento, Colaborador, Cargo.Id, tabela ?? ValoresCargoNoMes.Fixa(Tabela, Novembro),
            semCartao ? null : conferencia, conciliacao, p ?? Parametros(), Agora, dispensas);
    }

    // ---------- Q29: vigência nova no dia 15 ----------

    /// <summary>Dias 1 a 14: posto 6000, remuneração 3000, VA 46,38. Dias 15 a 30: 6600, 3300, 50,00.</summary>
    private static TabelaCargoMes RepactuadoNoDia15()
    {
        var cargo = new Cargo(Guid.NewGuid(), "Cargo Repactuado", null, null);
        cargo.DefinirNovaVigencia(6000m, 3000m, 46.38m, new DateOnly(2026, 1, 1));
        cargo.DefinirNovaVigencia(6600m, 3300m, 50m, Nov(15));
        return ValoresCargoNoMes.NoMes(cargo, Novembro)!;
    }

    [Fact]
    public void Q29_vigencia_no_dia_15_media_ponderada_no_posto_e_va_dia_a_dia()
    {
        var tabela = RepactuadoNoDia15();

        // Sem E, F e VA/dia na planilha: valem os do sistema (nada a comparar com "o menor").
        var r = Montar(Lancamento(l: 3, o: 1, e: null, f: null, vaDia: null, vaDias: null), tabela: tabela);

        var e = (6000m * 14 + 6600m * 16) / 30; // 6.320,00
        e.ShouldBe(6320m);
        r.Linha.ValorPosto.ShouldBe(6320m);
        r.Linha.Remuneracao.ShouldBe((3000m * 14 + 3300m * 16) / 30);
        r.Linha.TotalPosto.ShouldBe(CalculadoraMedicao.Arredondar(28m * e / 30)); // 28 dias pagos × diária média
        r.Linha.Glosa.ShouldBe(6320m - r.Linha.TotalPosto);

        // VA: cada dia com o seu valor.
        var diasVa = r.Conta!.DiasComVa;
        diasVa.Count.ShouldBe(r.Linha.VaDias);
        diasVa.ShouldContain(d => d.Day < 15);
        diasVa.ShouldContain(d => d.Day >= 15);
        var somaDiaADia = diasVa.Sum(d => d.Day < 15 ? 46.38m : 50m);
        r.Linha.VaTotal.ShouldBe(CalculadoraMedicao.Arredondar(somaDiaADia));
    }

    [Theory]
    [InlineData(6000, false)]    // valor da 1ª vigência: aceito
    [InlineData(6600, false)]    // valor da 2ª vigência: aceito
    [InlineData(6320, false)]    // média ponderada: aceita
    [InlineData(6320.04, false)] // dentro da tolerância de 0,05
    [InlineData(6500, true)]     // nenhum dos três: R19 (b)
    public void Q29_R19b_aceita_qualquer_valor_vigente_no_mes_ou_a_media(double valorPosto, bool diverge)
    {
        var r = Montar(Lancamento(l: 3, o: 1, e: (decimal)valorPosto, f: null, vaDia: null), tabela: RepactuadoNoDia15());

        var divergencia = r.ValoresCargo.SingleOrDefault(d => d.Campo == CampoPlanilha.ValorPosto);
        (divergencia is not null).ShouldBe(diverge);
        if (diverge)
        {
            (divergencia!.Tabela, divergencia.Sollo).ShouldBe((6320m, 6500m)); // o aviso mostra a média
        }
    }

    [Theory]
    [InlineData("2026-12", 2)]  // D5: competência anterior à vigência → a dispensa do dia 4 não vira falta
    [InlineData("2026-11", 3)]  // a partir da vigência → vira falta (dispensa não é cobertura)
    public void Dispensa_so_gera_glosa_a_partir_da_vigencia(string vigencia, int faltas)
    {
        var p = Parametros();
        p.VigenciaGlosaDispensa = vigencia;

        var r = Montar(Lancamento(l: faltas, o: 1), p: p, dispensas: new HashSet<DateOnly> { Nov(4) });

        r.Linha.FaltaDias.ShouldBe(faltas);
        r.Dias.ShouldBeNull();
    }

    [Fact]
    public void Planilha_igual_ao_ponto_calcula_a_linha_sem_achados()
    {
        var r = Montar(Lancamento(l: 3, o: 1));
        var linha = r.Linha;

        (linha.DiasFaturados, linha.FaltaDias, linha.CoberturaDias).ShouldBe((30m, 3m, 1m));
        (linha.DiasPagosMedicao, linha.DiasPagosPonto).ShouldBe((28m, 28m));
        linha.TotalPosto.ShouldBe(5600m);   // 28 × 200
        linha.Glosa.ShouldBe(400m);
        (linha.VaDia, linha.VaDias, linha.VaTotal).ShouldBe((46.38m, 20, 927.60m));
        linha.SalarioBruto.ShouldBe(2700m); // 3000/30 × 27
        linha.ProvisaoTotal.ShouldBe(886.14m); // 224,91 + 326,70 + 135,00 + 199,53
        (linha.CompetenciaId, linha.ColaboradorId, linha.CargoId, linha.LinhaPlanilha, linha.CalculadaEm)
            .ShouldBe((Competencia, Colaborador.Id, Cargo.Id, 12, Agora));
        (linha.FaltaDiasSollo, linha.CoberturaDiasSollo).ShouldBe(((decimal?)3m, (decimal?)1m));
        r.Dias.ShouldBeNull();
        r.Calculo.ShouldBeEmpty();
        r.ValoresCargo.ShouldBeEmpty();
    }

    [Fact]
    public void Falta_a_menos_na_planilha_vira_divergencia_com_proposta_e_prevalece_o_ponto()
    {
        // Sollo: L 1, O 1 → 30 dias pagos; ponto: 28. A cobertura lançada (1) é a comprovada; sobe a falta.
        var r = Montar(Lancamento(l: 1, o: 1));

        var d = r.Dias.ShouldNotBeNull();
        (d.DiasPagosMedicao, d.DiasPagosPonto, d.Diferenca, d.FaturadoAMais).ShouldBe((30m, 28m, 2m, true));
        (d.FaltaProposta, d.CoberturaProposta).ShouldBe(((decimal?)3m, (decimal?)1m));
        d.AusenciasSemCobertura.ShouldBe(new[] { Nov(4), Nov(5) }); // as datas da R01
        (r.Linha.FaltaDias, r.Linha.CoberturaDias, r.Linha.TotalPosto).ShouldBe((3m, 1m, 5600m));
    }

    [Theory]
    [InlineData(3, 3, 3, 1)]   // cobertura sem respaldo: a proposta tira só a cobertura
    [InlineData(2, 2, 3, 1)]   // tira a cobertura a mais (1) e sobe a falta com o resto (1)
    public void Proposta_tira_primeiro_a_cobertura_nao_comprovada(int l, int o, int faltaProposta, int coberturaProposta)
    {
        var d = Montar(Lancamento(l: l, o: o)).Dias.ShouldNotBeNull();

        (d.FaltaProposta, d.CoberturaProposta).ShouldBe(((decimal?)faltaProposta, (decimal?)coberturaProposta));
    }

    [Fact]
    public void Faturado_abaixo_do_ponto_fica_como_veio_e_vira_aviso_sem_proposta()
    {
        // Sollo: L 4 → 27 dias pagos, 1 a menos que os 28 do ponto. O sistema nunca aumenta o faturado.
        var r = Montar(Lancamento(l: 4, o: 1));

        (r.Linha.FaltaDias, r.Linha.CoberturaDias, r.Linha.TotalPosto).ShouldBe((4m, 1m, 5400m));
        (r.Linha.DiasPagosMedicao, r.Linha.DiasPagosPonto).ShouldBe((27m, 28m));
        var d = r.Dias.ShouldNotBeNull();
        (d.Diferenca, d.FaturadoAMais).ShouldBe((-1m, false));
        d.FaltaProposta.ShouldBeNull();
        d.CoberturaProposta.ShouldBeNull();
    }

    [Theory]
    [InlineData("3.5", false)]  // meio dia a mais: abaixo do corte
    [InlineData("2.5", false)]  // meio dia a menos: abaixo do corte
    [InlineData("2", true)]     // 1 dia a mais
    [InlineData("4", true)]     // 1 dia a menos
    public void Corte_de_um_dia_nos_dois_sentidos(string faltaSollo, bool diverge)
    {
        // Ponto: 28 dias pagos. Sollo: 30 − L + 1.
        var l = decimal.Parse(faltaSollo, System.Globalization.CultureInfo.InvariantCulture);

        (Montar(Lancamento(l: l, o: 1)).Dias is not null).ShouldBe(diverge);
    }

    [Fact]
    public void Valor_do_posto_acima_da_tabela_vira_R19b_e_a_linha_usa_a_tabela()
    {
        var r = Montar(Lancamento(l: 3, o: 1, e: 6500m));

        r.ValoresCargo.ShouldHaveSingleItem().ShouldBe(new DivergenciaValorCargo(CampoPlanilha.ValorPosto, 6000m, 6500m));
        r.Linha.ValorPosto.ShouldBe(6000m);
        r.Linha.TotalPosto.ShouldBe(5600m);
    }

    [Fact]
    public void Valores_abaixo_da_tabela_tambem_divergem_mas_o_faturado_nao_aumenta()
    {
        var r = Montar(Lancamento(l: 3, o: 1, e: 5700m, vaDia: 46m, f: 2900m));

        r.ValoresCargo.Select(v => (v.Campo, v.Tabela, v.Sollo)).ToArray().ShouldBe(new[]
        {
            (CampoPlanilha.ValorPosto, 6000m, 5700m),
            (CampoPlanilha.Remuneracao, 3000m, 2900m),
            (CampoPlanilha.ValorVaDia, 46.38m, 46m),
        });
        r.Linha.ValorPosto.ShouldBe(5700m);   // o menor
        r.Linha.VaDia.ShouldBe(46m);          // o menor
        r.Linha.Remuneracao.ShouldBe(3000m);  // não é faturada: vale a tabela
        r.Linha.TotalPosto.ShouldBe(5320m);   // 28 × 5700/30
    }

    [Fact]
    public void Diferenca_de_centavos_na_tabela_fica_dentro_da_tolerancia()
    {
        Montar(Lancamento(l: 3, o: 1, e: 6000.04m)).ValoresCargo.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(22, 20)]  // a planilha paga 22 dias de VA; o ponto, 20
    [InlineData(18, 18)]  // a planilha paga menos: fica como veio
    public void Dias_de_VA_pelo_menor(int sollo, int esperado)
    {
        Montar(Lancamento(l: 3, o: 1, vaDias: sollo)).Linha.VaDias.ShouldBe(esperado);
    }

    [Fact]
    public void Sem_cartao_a_linha_fica_como_a_planilha_lancou()
    {
        var r = Montar(Lancamento(l: 2, o: 0, vaDias: 21), semCartao: true);

        r.Conta.ShouldBeNull();
        r.Dias.ShouldBeNull();
        (r.Linha.DiasFaturados, r.Linha.FaltaDias, r.Linha.CoberturaDias, r.Linha.VaDias).ShouldBe((30m, 2m, 0m, 21));
        (r.Linha.DiasPagosMedicao, r.Linha.DiasPagosPonto).ShouldBe((28m, 28m));
    }

    [Fact]
    public void Demissao_no_mes_limita_o_vinculo()
    {
        // Demitido em 20/11 (sexta): K 20; as ausências 3, 4 e 5 continuam dentro.
        var r = Montar(Lancamento(k: 20, l: 3, o: 1, vaDias: 14, demissao: Nov(20)));

        (r.Linha.DiasFaturados, r.Linha.FaltaDias, r.Linha.CoberturaDias).ShouldBe((20m, 3m, 1m));
        r.Linha.VaDias.ShouldBe(14); // 15 úteis até 20/11, menos a falta
        r.Dias.ShouldBeNull();
    }

    [Theory]
    [InlineData(false, 3)]  // Q28 desligado: férias do cargo da R17 não viram falta
    [InlineData(true, 4)]
    public void Ferias_de_cargo_isento(bool feriasIsentasGeramGlosa, int faltas)
    {
        var p = Parametros();
        p.CargosSemCoberturaFerias = [Cargo.Id];
        p.FeriasIsentasGeramGlosa = feriasIsentasGeramGlosa;
        Func<DateOnly, DiaLido?> comFerias = d => d.Day == 6 ? Dia(d, "FERIAS", 0) : CartaoPadrao(d);

        var r = Montar(Lancamento(l: faltas, o: 1), comFerias, p: p);

        r.Conta!.Faltas.ShouldBe(faltas);
        r.Linha.FaltaDias.ShouldBe(faltas);
        r.Dias.ShouldBeNull();
    }

    [Fact]
    public void Erro_de_formula_da_planilha_sai_na_R19a()
    {
        var lancamento = Lancamento(l: 3, o: 1);
        lancamento.Calculados.TotalPosto = 6000m; // deveria ser 5600

        Montar(lancamento).Calculo.ShouldHaveSingleItem().Campo.ShouldBe(CampoPlanilha.TotalPosto);
    }

    [Fact]
    public void Copiar_valores_mantem_o_id_da_linha_gravada()
    {
        var gravada = new LinhaMedicao { CompetenciaId = Competencia, ColaboradorId = Colaborador.Id, TotalPosto = 1m };
        var id = gravada.Id;
        var nova = Montar(Lancamento(l: 3, o: 1)).Linha;

        MontadorLinhaMedicao.CopiarValores(nova, gravada);

        gravada.Id.ShouldBe(id);
        (gravada.TotalPosto, gravada.Glosa, gravada.VaTotal, gravada.ProvisaoTotal, gravada.LinhaPlanilha)
            .ShouldBe((nova.TotalPosto, nova.Glosa, nova.VaTotal, nova.ProvisaoTotal, nova.LinhaPlanilha));
    }
}
