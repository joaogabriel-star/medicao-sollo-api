using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Seed;

namespace MedicaoSollo.Tests.Conferencia.Regras;

/// <summary>
/// Etapa 3c, passo 2 (v0.8): R12 ampliada (trecho contínuo acima de <c>limiteJornadaContinuaMinutos</c>, em qualquer
/// jornada) e R30 (registro de ponto inconsistente). Cartões fictícios de novembro/2026.
/// </summary>
public sealed class RegrasJornadaTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly HashSet<Guid> SoAna = [Ana];

    private static DateOnly Dia(int d) => new(2026, 11, d);

    private static List<BatidaLida> Batidas(params string[] horas) =>
        horas.Select(h => new BatidaLida(TimeOnly.Parse(h, CultureInfo.InvariantCulture), false)).ToList();

    private static DiaLido DiaCom(int d, int? carga, params string[] horas) => new(
        d, Dia(d), "SEG", null, carga, Batidas(horas), null, null, null, null, null, null, null, null, null, TipoDiaPonto.Normal, null);

    private static CartaoLido Cartao(int pagina, params DiaLido[] dias) =>
        new(pagina, LayoutCartao.Simples, "NOME FICTICIO", "00123", "RECEPCIONISTA", "000.000.001-XX", new DateOnly(2024, 3, 1),
            null, null, Dia(1), Dia(30), true, new RodapeLido(20, 0, 0, 0, 0), dias);

    private static List<PendenciaGerada> Gerar(int limite, params DiaLido[] dias) =>
        RegrasCartao.Gerar([new CartaoRegras(Ana, Cartao(10, dias))], SoAna, limite).ToList();

    private static List<PendenciaGerada> Gerar(params DiaLido[] dias) => Gerar(360, dias);

    // ---------- os quatro cartões pedidos ----------

    [Fact]
    public void Jornada_com_intervalo_nao_gera_nada()
    {
        Gerar(DiaCom(3, 480, "08:00", "12:00", "13:00", "17:00")).ShouldBeEmpty();
    }

    [Fact]
    public void Sete_horas_seguidas_sem_pausa_e_R12_com_a_data_e_as_batidas()
    {
        var r12 = Gerar(DiaCom(3, 420, "07:00", "14:00")).ShouldHaveSingleItem();

        (r12.Regra, r12.Severidade, r12.SecaoOficio, r12.Natureza, r12.Advertencia)
            .ShouldBe((RegraId.R12, Severidade.Pendencia, 4, NaturezaPendencia.Comprovada, false));
        r12.Titulo.ShouldBe("Ausência de intervalo");
        r12.Texto.ShouldBe("Em 03/11/2026, trabalho contínuo de 07:00 às 14:00 (7h) sem intervalo, acima do limite de 6h " +
                           "(batidas: 07:00, 14:00).");
        r12.Chave.ShouldBe($"R12|{Ana}|2026-11-03");
        r12.Paginas!.ToArray().ShouldBe(new[] { new PaginaEvidencia(10, "Cartão de ponto, dia 03/11") });
    }

    [Fact]
    public void Tres_batidas_sao_R30_e_nao_R12()
    {
        var r30 = Gerar(DiaCom(3, 480, "08:00", "12:00", "13:00")).ShouldHaveSingleItem();

        (r30.Regra, r30.Severidade, r30.SecaoOficio, r30.Natureza)
            .ShouldBe((RegraId.R30, Severidade.Aviso, 2, NaturezaPendencia.Indicio));
        r30.Titulo.ShouldBe("Registro de ponto inconsistente");
        r30.Texto.ShouldBe("Em 03/11/2026, registro de ponto inconsistente: número ímpar de batidas (batidas: 08:00, 12:00, 13:00).");
        r30.Chave.ShouldBe($"R30|{Ana}|2026-11-03");
        r30.Paginas!.ToArray().ShouldBe(new[] { new PaginaEvidencia(10, "Cartão de ponto, dia 03/11") });
    }

    [Fact]
    public void Carga_de_6_horas_com_2_batidas_de_exatamente_6_horas_nao_gera_nada()
    {
        Gerar(DiaCom(3, 360, "08:00", "14:00")).ShouldBeEmpty();
    }

    // ---------- R12: bordas ----------

    [Fact]
    public void Carga_de_8_horas_com_2_batidas_e_trecho_de_ate_6_horas_nao_e_R12()
    {
        // Coordenação, 08/12: as horas que faltam aparecem na R11, não aqui.
        Gerar(DiaCom(3, 480, "08:00", "13:30")).ShouldBeEmpty();
    }

    [Fact]
    public void Um_minuto_acima_do_limite_ja_e_R12()
    {
        Gerar(DiaCom(3, 480, "08:00", "14:01")).ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R12);
    }

    [Fact]
    public void Trecho_longo_depois_do_intervalo_tambem_conta_em_qualquer_jornada()
    {
        // Carga de 12 h: o segundo trecho (13:00 às 20:00) passa de 6 h.
        var r12 = Gerar(DiaCom(3, 720, "07:00", "12:00", "13:00", "20:00")).ShouldHaveSingleItem();

        r12.Texto.ShouldContain("trabalho contínuo de 13:00 às 20:00 (7h)");
    }

    [Fact]
    public void Dois_trechos_longos_no_mesmo_dia_sao_uma_pendencia_so()
    {
        var r12 = Gerar(DiaCom(3, 720, "06:00", "12:30", "13:00", "19:30")).ShouldHaveSingleItem();

        r12.Texto.ShouldBe("Em 03/11/2026, trabalho contínuo de 06:00 às 12:30 (6h30) e de 13:00 às 19:30 (6h30) sem intervalo, " +
                           "acima do limite de 6h (batidas: 06:00, 12:30, 13:00, 19:30).");
    }

    [Fact]
    public void O_limite_vem_do_parametro()
    {
        Gerar(420, DiaCom(3, 480, "07:00", "14:00")).ShouldBeEmpty(); // 7 h exatas com limite de 7 h
        Gerar(420, DiaCom(3, 480, "07:00", "14:30")).ShouldHaveSingleItem().Texto.ShouldContain("acima do limite de 7h");
    }

    [Fact]
    public void Advertencia_a_partir_da_3a_continua()
    {
        var r12 = Gerar(
            DiaCom(3, 480, "07:00", "14:00"), DiaCom(4, 480, "07:00", "14:00"), DiaCom(5, 480, "07:00", "14:00"));

        r12.Select(p => p.Advertencia).ToArray().ShouldBe(new[] { false, false, true });
        r12[2].Texto.ShouldEndWith("É a 3ª no mês: advertência.");
    }

    [Fact]
    public void Dia_sem_batidas_nao_gera_nada()
    {
        Gerar(DiaCom(3, 480)).ShouldBeEmpty();
    }

    // ---------- R30 e a interação com a R12 ----------

    [Fact]
    public void Batida_fora_de_ordem_e_so_R30_mesmo_com_trecho_longo()
    {
        // 07:00 → 15:00 daria 8 h, mas a saída 14:00 vem depois da 15:00: não dá para saber os pares.
        var geradas = Gerar(DiaCom(3, 480, "07:00", "15:00", "14:00", "18:00"));

        var r30 = geradas.ShouldHaveSingleItem();
        r30.Regra.ShouldBe(RegraId.R30);
        r30.Texto.ShouldBe("Em 03/11/2026, registro de ponto inconsistente: batida fora de ordem (batidas: 07:00, 15:00, 14:00, 18:00).");
    }

    [Fact]
    public void Numero_impar_com_trecho_longo_gera_R12_e_R30()
    {
        // O par completo (07:00 às 14:00) conta; a última batida, sem par, fica fora da R12.
        var geradas = Gerar(DiaCom(3, 480, "07:00", "14:00", "15:00"));

        geradas.Select(p => p.Regra).Order().ToArray().ShouldBe(new[] { RegraId.R12, RegraId.R30 });
    }

    [Fact]
    public void Batidas_repetidas_no_mesmo_minuto_sao_R30_e_contam_uma_vez_na_R12()
    {
        var geradas = Gerar(DiaCom(3, 480, "08:00", "08:00", "12:00", "13:00", "17:00"));

        var r30 = geradas.ShouldHaveSingleItem(); // sem a repetida: 08:00–12:00 e 13:00–17:00, com intervalo
        r30.Texto.ShouldBe("Em 03/11/2026, registro de ponto inconsistente: número ímpar de batidas e batidas repetidas no " +
                           "mesmo minuto (batidas: 08:00, 08:00, 12:00, 13:00, 17:00).");
    }

    [Theory]
    [InlineData(new[] { "08:00", "12:00", "13:00", "17:00" }, InconsistenciaBatidas.Nenhuma)]
    [InlineData(new[] { "08:00" }, InconsistenciaBatidas.NumeroImpar)]
    [InlineData(new[] { "12:00", "08:00" }, InconsistenciaBatidas.ForaDeOrdem)]
    [InlineData(new[] { "08:00", "08:00", "12:00", "17:00" }, InconsistenciaBatidas.RepetidaNoMesmoMinuto)]
    [InlineData(new[] { "12:00", "08:00", "08:00" },
        InconsistenciaBatidas.NumeroImpar | InconsistenciaBatidas.ForaDeOrdem | InconsistenciaBatidas.RepetidaNoMesmoMinuto)]
    public void Inconsistencias_das_batidas(string[] horas, InconsistenciaBatidas esperado)
    {
        AnaliseBatidas.Inconsistencias(Batidas(horas)).ShouldBe(esperado);
    }

    [Fact]
    public void Segundos_nao_contam_na_repeticao()
    {
        var batidas = new List<BatidaLida> { new(new TimeOnly(8, 0, 10), false), new(new TimeOnly(8, 0, 50), false) };

        AnaliseBatidas.Inconsistencias(batidas).HasFlag(InconsistenciaBatidas.RepetidaNoMesmoMinuto).ShouldBeTrue();
    }

    [Fact]
    public void R30_e_R12_so_para_quem_tem_linha_na_medicao()
    {
        RegrasCartao.Gerar([new CartaoRegras(Guid.NewGuid(), Cartao(10, DiaCom(3, 480, "07:00", "14:00", "15:00")))], SoAna)
            .ShouldBeEmpty();
    }

    [Fact]
    public void Gerador_usa_o_limite_da_entrada()
    {
        var cartoes = new[] { new CartaoRegras(Ana, Cartao(10, DiaCom(3, 480, "07:00", "14:00"))) };
        var linha = new MedicaoSollo.Infrastructure.Conferencia.LinhaConferida(
            new MedicaoSollo.Domain.Medicao.LinhaMedicao { ColaboradorId = Ana, LinhaPlanilha = 7, ValorPosto = 6000m },
            null, null, [], []);

        IReadOnlyList<PendenciaGerada> Rodar(int limite) => GeradorPendencias.Gerar(new EntradaRegras(
            MesCompetencia.De(2026, 11), [linha], [], new Dictionary<Guid, IReadOnlySet<DateOnly>>(), [],
            Cartoes: cartoes, LimiteJornadaContinuaMinutos: limite));

        Rodar(360).Count(p => p.Regra == RegraId.R12).ShouldBe(1);
        Rodar(480).Count(p => p.Regra == RegraId.R12).ShouldBe(0);
    }

    // ---------- Q34: tolerância (09/12, provisório) ----------

    private static List<PendenciaGerada> ComTolerancia(int tolerancia, params DiaLido[] dias) =>
        RegrasCartao.Gerar([new CartaoRegras(Ana, Cartao(10, dias))], SoAna, 360, tolerancia).ToList();

    [Fact]
    public void Q34_com_tolerancia_de_10_370_min_nao_e_R12_e_371_e()
    {
        ComTolerancia(10, DiaCom(3, 480, "07:00", "13:10")).ShouldBeEmpty();               // 370 min
        var r12 = ComTolerancia(10, DiaCom(3, 480, "07:00", "13:11")).ShouldHaveSingleItem(); // 371 min

        r12.Regra.ShouldBe(RegraId.R12);
        r12.Texto.ShouldBe("Em 03/11/2026, trabalho contínuo de 07:00 às 13:11 (6h11) sem intervalo, acima do limite de 6h " +
                           "(batidas: 07:00, 13:11).");
    }

    [Fact]
    public void Q34_sem_tolerancia_361_min_ja_e_R12()
    {
        ComTolerancia(0, DiaCom(3, 480, "07:00", "13:01")).ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R12);
    }

    [Fact]
    public void Q34_dia_dentro_da_tolerancia_nao_conta_para_a_advertencia()
    {
        // Dias 3 e 4 dentro da tolerância (6h05 e 6h10); 5, 6 e 9 fora. A advertência sai na 3ª R12 (dia 9), não no dia 5.
        var geradas = ComTolerancia(10,
            DiaCom(3, 480, "07:00", "13:05"), DiaCom(4, 480, "07:00", "13:10"),
            DiaCom(5, 480, "07:00", "13:30"), DiaCom(6, 480, "07:00", "14:00"), DiaCom(9, 480, "07:00", "14:00"));

        geradas.Where(g => g.Regra == RegraId.R12).Select(g => (g.Datas[0].Day, g.Advertencia)).ToArray()
            .ShouldBe(new[] { (5, false), (6, false), (9, true) });
    }

    [Fact]
    public void Q34_gerador_usa_a_tolerancia_da_entrada()
    {
        var cartoes = new[] { new CartaoRegras(Ana, Cartao(10, DiaCom(3, 480, "07:00", "13:05"))) };
        var linha = new MedicaoSollo.Infrastructure.Conferencia.LinhaConferida(
            new MedicaoSollo.Domain.Medicao.LinhaMedicao { ColaboradorId = Ana, LinhaPlanilha = 7, ValorPosto = 6000m },
            null, null, [], []);

        IReadOnlyList<PendenciaGerada> Rodar(int tolerancia) => GeradorPendencias.Gerar(new EntradaRegras(
            MesCompetencia.De(2026, 11), [linha], [], new Dictionary<Guid, IReadOnlySet<DateOnly>>(), [],
            Cartoes: cartoes, ToleranciaJornadaContinuaMinutos: tolerancia));

        Rodar(0).Count(p => p.Regra == RegraId.R12).ShouldBe(1);
        Rodar(10).Count(p => p.Regra == RegraId.R12).ShouldBe(0);
    }

    [Fact]
    public void ParametrosDto_traz_a_tolerancia_e_um_put_sem_o_campo_mantem_10()
    {
        var dto = DadosSeed.ParametrosPadrao([Guid.NewGuid()]).ParaDto() with { ToleranciaJornadaContinuaMinutos = 15 };
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opcoes.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());

        var json = JsonSerializer.Serialize(dto, opcoes);
        json.ShouldContain("\"toleranciaJornadaContinuaMinutos\":15");
        JsonSerializer.Deserialize<ParametrosDto>(json, opcoes)!.ParaDominio().ToleranciaJornadaContinuaMinutos.ShouldBe(15);

        var semCampo = JsonNode.Parse(json)!.AsObject();
        semCampo.Remove("toleranciaJornadaContinuaMinutos");
        var lido = JsonSerializer.Deserialize<ParametrosDto>(semCampo.ToJsonString(), opcoes)!;

        lido.ToleranciaJornadaContinuaMinutos.ShouldBe(10);
        lido.ParaDominio().ToleranciaJornadaContinuaMinutos.ShouldBe(10);
    }

    // ---------- parâmetro no DTO ----------

    [Fact]
    public void ParametrosDto_traz_o_limite_e_um_put_sem_o_campo_mantem_360()
    {
        var dto = DadosSeed.ParametrosPadrao([Guid.NewGuid()]).ParaDto() with { LimiteJornadaContinuaMinutos = 420 };
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opcoes.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());

        var json = JsonSerializer.Serialize(dto, opcoes);
        json.ShouldContain("\"limiteJornadaContinuaMinutos\":420");

        var semCampo = JsonNode.Parse(json)!.AsObject();
        semCampo.Remove("limiteJornadaContinuaMinutos");
        var lido = JsonSerializer.Deserialize<ParametrosDto>(semCampo.ToJsonString(), opcoes)!;

        lido.LimiteJornadaContinuaMinutos.ShouldBe(360);
        lido.ParaDominio().LimiteJornadaContinuaMinutos.ShouldBe(360);
    }
}
