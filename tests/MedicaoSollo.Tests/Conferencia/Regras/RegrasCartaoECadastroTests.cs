using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Tests.Conferencia.Regras;

/// <summary>R07, R11, R12, R13 e R16. Novembro/2026 fictício; nomes e matrículas inventados.</summary>
public sealed class RegrasCartaoECadastroTests
{
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();
    private static readonly HashSet<Guid> SoAna = [Ana];
    private static readonly Cargo Recepcionista = new(Guid.NewGuid(), "Recepcionista", ["RECEPCAO"], new RequisitosCargo { Escolaridade = Escolaridade.Medio });
    private static readonly Cargo Secretario = new(Guid.NewGuid(), "Secretário Executivo I", null, new RequisitosCargo { Escolaridade = Escolaridade.Superior });

    private static DateOnly Dia(int d) => new(2026, 11, d);

    private static DiaLido DiaDe(int d, int? carga, int batidas) => new(
        d, Dia(d), "SEG", null, carga, Enumerable.Range(0, batidas).Select(i => new BatidaLida(new TimeOnly(8 + i, 0), false)).ToList(),
        null, null, null, null, null, null, null, null, null, TipoDiaPonto.Normal, null);

    private static CartaoLido Cartao(int pagina = 10, bool assinado = true, int? saldo = 0, IReadOnlyList<DiaLido>? dias = null,
        string nome = "ANA FICTICIA DE TESTE S.", string? matricula = "00123", string? cargo = "RECEPCIONISTA", DateOnly? admissao = null) =>
        new(pagina, LayoutCartao.Simples, nome, matricula, cargo, "000.000.001-XX", admissao ?? new DateOnly(2024, 3, 1),
            null, null, Dia(1), Dia(30), assinado, new RodapeLido(20, saldo, 0, 0, 0), dias ?? Array.Empty<DiaLido>());

    private static List<PendenciaGerada> Gerar(params CartaoLido[] cartoes) =>
        RegrasCartao.Gerar(cartoes.Select(c => new CartaoRegras(Ana, c)), SoAna).ToList();

    // ---------- R11 ----------

    [Theory]
    [InlineData(-90, "-1:30")]
    [InlineData(5, "+0:05")]
    public void R11_saldo_do_mes_diferente_de_zero_sem_tolerancia(int saldo, string horas)
    {
        var r11 = Gerar(Cartao(saldo: saldo)).ShouldHaveSingleItem();

        (r11.Regra, r11.SecaoOficio, r11.Titulo, r11.ColaboradorId).ShouldBe((RegraId.R11, 4, "Saldo de horas", (Guid?)Ana));
        r11.Texto.ShouldBe($"Saldo de horas do mês diferente de zero no cartão de ponto (pág. 10): {horas}.");
        r11.Chave.ShouldBe($"R11|{Ana}|");
    }

    [Fact]
    public void R11_saldo_zero_ou_ilegivel_nao_gera_nada()
    {
        Gerar(Cartao(saldo: 0)).ShouldBeEmpty();
        Gerar(Cartao(saldo: null)).ShouldBeEmpty();
    }

    // ---------- R12 ----------

    /// <summary>Dia com batidas explícitas ("07:00", "14:00").</summary>
    private static DiaLido DiaCom(int d, int? carga, params string[] batidas) => DiaDe(d, carga, 0) with
    {
        Batidas = batidas.Select(b => new BatidaLida(TimeOnly.Parse(b, System.Globalization.CultureInfo.InvariantCulture), false)).ToList(),
    };

    [Fact]
    public void R12_uma_por_dia_e_advertencia_a_partir_da_3a()
    {
        // v0.8: trecho contínuo acima de 6 h. O dia 4 tem intervalo; o dia 9 tem exatamente 6 h (não é R12).
        var dias = new[]
        {
            DiaCom(5, 480, "08:00", "16:00"), DiaCom(3, 480, "08:00", "16:00"), DiaCom(4, 480, "08:00", "12:00", "13:00", "17:00"),
            DiaCom(6, 480, "08:00", "16:00"), DiaCom(9, 360, "08:00", "14:00"), DiaCom(10, 480, "08:00", "16:00"),
        };

        var r12 = Gerar(Cartao(dias: dias));

        r12.Select(p => (p.Datas.Single().Day, p.Advertencia)).ToArray()
            .ShouldBe(new[] { (3, false), (5, false), (6, true), (10, true) });
        r12.ShouldAllBe(p => p.Regra == RegraId.R12 && p.SecaoOficio == 4 && p.Severidade == Severidade.Pendencia);
        r12[0].Texto.ShouldBe("Em 03/11/2026, trabalho contínuo de 08:00 às 16:00 (8h) sem intervalo, acima do limite de 6h " +
                              "(batidas: 08:00, 16:00).");
        r12[2].Texto.ShouldEndWith("É a 3ª no mês: advertência.");
        r12[0].Chave.ShouldBe($"R12|{Ana}|2026-11-03");
    }

    // ---------- R13 ----------

    [Fact]
    public void R13_cartao_sem_assinatura()
    {
        var r13 = Gerar(Cartao(pagina: 10), Cartao(pagina: 11, assinado: false)).ShouldHaveSingleItem();

        (r13.Regra, r13.SecaoOficio, r13.Titulo).ShouldBe((RegraId.R13, 2, "Ponto sem assinatura"));
        r13.Texto.ShouldBe("Cartão de ponto da pág. 11 sem a linha de assinatura digital.");
    }

    [Fact]
    public void Regras_do_cartao_so_para_quem_tem_linha_na_medicao()
    {
        RegrasCartao.Gerar([new CartaoRegras(Bruno, Cartao(assinado: false, saldo: 30))], SoAna).ShouldBeEmpty();
    }

    // ---------- R16 ----------

    private static LancamentoPlanilha Lancamento(string nome = "Ana Fictícia de Teste S.", string? matricula = "123",
        DateOnly? admissao = null) => new()
    {
        LinhaPlanilha = 7, NomeNaPlanilha = nome, MatriculaNaPlanilha = matricula, CargoNaPlanilha = "RECEPCIONISTA",
        Admissao = admissao ?? new DateOnly(2024, 3, 1),
    };

    private static LinhaConferida LinhaDaAna(Cargo cargo) =>
        new(new LinhaMedicao { ColaboradorId = Ana, LinhaPlanilha = 7, CargoId = cargo.Id }, null, null, [], []);

    [Fact]
    public void R16_iguais_a_menos_de_acento_caixa_e_zeros_a_esquerda_nao_geram_aviso()
    {
        RegraR16.Divergencias(Lancamento(), Cartao(), Recepcionista.Id, [Recepcionista, Secretario]).ShouldBeEmpty();
    }

    [Fact]
    public void R16_lista_os_campos_divergentes_sem_os_valores()
    {
        var lancamento = Lancamento(nome: "Ana Fictícia S.", matricula: "999", admissao: new DateOnly(2024, 4, 1));
        var cartao = Cartao(cargo: "Secretário Executivo I");

        var r16 = RegraR16.Gerar([LinhaDaAna(Recepcionista)], [lancamento], [new CartaoRegras(Ana, cartao)], [Recepcionista, Secretario])
            .ShouldHaveSingleItem();

        (r16.Regra, r16.Severidade, r16.LinhaPlanilha, r16.Titulo).ShouldBe((RegraId.R16, Severidade.Aviso, (int?)7, "Divergência cadastral planilha × ponto"));
        r16.Texto.ShouldBe("A linha 7 da planilha e o cartão de ponto da pág. 10 divergem em: nome, admissão, cargo, matrícula.");
    }

    [Fact]
    public void R16_nao_compara_o_que_falta_num_dos_lados()
    {
        var cartao = Cartao(cargo: "CARGO QUE NINGUEM RECONHECE", matricula: null);

        RegraR16.Divergencias(Lancamento(), cartao, Recepcionista.Id, [Recepcionista]).ShouldBeEmpty();
    }

    // ---------- R07 ----------

    private static Cobertura Cob(int dia, Guid titular, Guid? substituto, bool efetiva = true) =>
        new() { Data = Dia(dia), TitularId = titular, SubstitutoId = substituto, Efetiva = efetiva };

    [Fact]
    public void R07_substituto_com_escolaridade_inferior_a_do_cargo_coberto()
    {
        var coberturas = new[] { Cob(5, Ana, Bruno), Cob(3, Ana, Bruno), Cob(6, Ana, Bruno, efetiva: false) };
        var escolaridades = new Dictionary<Guid, Escolaridade> { [Bruno] = Escolaridade.Tecnico };

        var r07 = RegraR07.Gerar(coberturas, [LinhaDaAna(Secretario)], [Recepcionista, Secretario], escolaridades).ShouldHaveSingleItem();

        (r07.Regra, r07.ColaboradorId, r07.SecaoOficio, r07.Titulo).ShouldBe((RegraId.R07, (Guid?)Bruno, 1, "Requisito do substituto"));
        r07.Datas.ToArray().ShouldBe(new[] { Dia(3), Dia(5) }); // a do dia 6 não foi efetiva
        r07.Texto.ShouldBe("Cobertura de posto de Secretário Executivo I em 03/11/2026 e 05/11/2026 por colaborador com " +
                           "escolaridade nível técnico, inferior à exigida (nível superior).");
        r07.Chave.ShouldBe($"R07|{Bruno}|"); // por colaborador (Q4)
    }

    [Theory]
    [InlineData(Escolaridade.Superior)]
    [InlineData(Escolaridade.PosGraduacao)]
    public void R07_escolaridade_igual_ou_maior_nao_gera_nada(Escolaridade doSubstituto)
    {
        var escolaridades = new Dictionary<Guid, Escolaridade> { [Bruno] = doSubstituto };

        RegraR07.Gerar([Cob(3, Ana, Bruno)], [LinhaDaAna(Secretario)], [Secretario], escolaridades).ShouldBeEmpty();
    }

    private static readonly Cargo Tecnico = new(Guid.NewGuid(), "Técnico em Secretariado", null, new RequisitosCargo { Escolaridade = Escolaridade.Tecnico });
    private static readonly Cargo Assessor = new(Guid.NewGuid(), "Assessor Fictício", null, new RequisitosCargo { Escolaridade = Escolaridade.PosGraduacao });

    [Fact]
    public void R07_sem_cadastro_presume_a_escolaridade_exigida_pelo_cargo_do_proprio_substituto()
    {
        // Coordenação, 08/12. Bruno é Secretário (superior) pelo cadastro: cobrir Secretário não gera R07.
        var cargosCadastro = new Dictionary<Guid, Guid> { [Bruno] = Secretario.Id };
        var semCadastro = new Dictionary<Guid, Escolaridade>();

        RegraR07.Gerar([Cob(3, Ana, Bruno)], [LinhaDaAna(Secretario)], [Secretario, Assessor], semCadastro, cargosCadastro)
            .ShouldBeEmpty();

        // Cobrir um cargo que exige MAIS (pós-graduação) gera, e o texto diz que a escolaridade foi presumida.
        RegraR07.Gerar([Cob(3, Ana, Bruno)], [LinhaDaAna(Assessor)], [Secretario, Assessor], semCadastro, cargosCadastro)
            .ShouldHaveSingleItem().Texto.ShouldBe(
                "Cobertura de posto de Assessor Fictício em 03/11/2026 por colaborador com escolaridade nível superior " +
                "(a exigida pelo cargo dele), inferior à exigida (pós-graduação).");
    }

    [Fact]
    public void R07_o_cargo_do_substituto_na_medicao_vale_antes_do_cadastro()
    {
        var linhaDoBruno = new LinhaConferida(new LinhaMedicao { ColaboradorId = Bruno, LinhaPlanilha = 9, CargoId = Tecnico.Id }, null, null, [], []);
        var cargosCadastro = new Dictionary<Guid, Guid> { [Bruno] = Secretario.Id }; // desatualizado

        var r07 = RegraR07.Gerar([Cob(3, Ana, Bruno)], [LinhaDaAna(Secretario), linhaDoBruno], [Secretario, Tecnico],
            new Dictionary<Guid, Escolaridade>(), cargosCadastro).ShouldHaveSingleItem();

        r07.Texto.ShouldContain("nível técnico (a exigida pelo cargo dele)");
    }

    [Fact]
    public void R07_cadastro_maior_que_o_do_cargo_vale_o_cadastro()
    {
        var escolaridades = new Dictionary<Guid, Escolaridade> { [Bruno] = Escolaridade.PosGraduacao };
        var cargosCadastro = new Dictionary<Guid, Guid> { [Bruno] = Recepcionista.Id };

        RegraR07.Gerar([Cob(3, Ana, Bruno)], [LinhaDaAna(Assessor)], [Recepcionista, Assessor], escolaridades, cargosCadastro)
            .ShouldBeEmpty();
    }

    [Fact]
    public void R07_sem_cadastro_vale_nivel_medio_e_cargo_de_nivel_medio_nao_gera()
    {
        RegraR07.Gerar([Cob(3, Ana, Bruno)], [LinhaDaAna(Recepcionista)], [Recepcionista], new Dictionary<Guid, Escolaridade>())
            .ShouldBeEmpty();
        RegraR07.Gerar([Cob(3, Ana, Bruno)], [LinhaDaAna(Secretario)], [Secretario], new Dictionary<Guid, Escolaridade>())
            .ShouldHaveSingleItem().Texto.ShouldContain("nível médio");
    }
}
