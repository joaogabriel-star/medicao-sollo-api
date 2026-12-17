using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Medicao;

namespace MedicaoSollo.Tests.Medicao;

/// <summary>
/// docs/04 4-F (M4): cálculo por colaborador (K, L, M, N, O, P, Y e provisões), um caso por teste. Valores fictícios e
/// redondos para a conta caber de cabeça: E = 3.000 em mês de 30 dias = 100 por dia. Novembro de 2081 (30 dias, começa
/// num sábado) e dezembro de 2081 (31 dias).
/// </summary>
public sealed class CalculoMedicaoMesTests
{
    private static readonly MesCompetencia Novembro = MesCompetencia.De(2081, 11);
    private static readonly MesCompetencia Dezembro = MesCompetencia.De(2081, 12);

    private static readonly PercentuaisProvisao Percentuais = new() { DecimoTerceiro = 8.33m, Ferias = 12.10m, FgtsRescisao = 5m, GrupoA = 7.39m };

    private static ParametrosCalculoMedicao Parametros(decimal va = 0, IReadOnlyDictionary<Guid, decimal>? vts = null) =>
        new(va, vts ?? new Dictionary<Guid, decimal>(), 8.8m, Percentuais);

    private static ColaboradorMedicao Colaborador(
        decimal? valorPosto = 3000m, decimal? remuneracao = 1500m, DateOnly? admissao = null, DateOnly? demissao = null,
        string? matricula = "M4-001", string? cargo = "Recepcionista", string nome = "Pessoa Ficticia M4") =>
        new(Guid.NewGuid(), nome, matricula, cargo, admissao ?? new DateOnly(2080, 1, 2), demissao, valorPosto, remuneracao);

    private static RegistroDiaConferencia Registro(
        TipoDocumentoAusencia tipo = TipoDocumentoAusencia.AtestadoMedico, decimal fracao = 1m, bool cobertura = false,
        bool dispensa = false, bool pontoCoberturaPendente = false) =>
        new(Guid.NewGuid(), tipo, fracao, StatusRegistroAusencia.Confirmado, cobertura, dispensa, pontoCoberturaPendente);

    private static readonly PontoDiaConferencia SemBatida = new(SituacaoDiaPonto.SemBatida, null);
    private static readonly PontoDiaConferencia Atestado = new(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Atestado);

    private static DiaConferencia Dia(
        ColaboradorMedicao c, DateOnly data, PontoDiaConferencia? ponto, IReadOnlyList<RegistroDiaConferencia> registros,
        StatusConferencia? status = StatusConferencia.Confirmado)
    {
        var diaPonto = ponto is null ? null : new DiaPontoConferencia(Guid.Empty, c.Id, data, ponto.Situacao, ponto.OcorrenciaTipo, null);
        return new DiaConferencia(Guid.Empty, c.Id, data, diaPonto, registros, ConferenciaDiaPonto.Avaliar(ponto, registros), null, status);
    }

    private static DateOnly N(int dia) => new(2081, 11, dia);

    private static LinhaMedicaoGerada Linha(ColaboradorMedicao c, params DiaConferencia[] dias) =>
        CalculoMedicaoMes.Linha(c, Novembro, dias, Parametros());

    [Fact]
    public void Mes_de_30_dias_sem_falta_fatura_o_posto_cheio()
    {
        var linha = Linha(Colaborador());

        (linha.DiasNoMes, linha.DiasFaturados, linha.FaltaDias, linha.FaltaHoras, linha.FaltaMinutos, linha.CoberturaDias)
            .ShouldBe((30, 30m, 0m, 0m, 0m, 0m));
        linha.Valores!.TotalPosto.ShouldBe(3000m);
        linha.Valores.Glosa.ShouldBe(0m);
        linha.Valores.SalarioBruto.ShouldBe(1500m);
        // Provisões sobre Y: 8,33% + 12,10% + 5% + 7,39% de 1.500.
        (linha.Valores.DecimoTerceiro, linha.Valores.Ferias, linha.Valores.FgtsRescisao, linha.Valores.GrupoA, linha.Valores.ProvisaoTotal)
            .ShouldBe((124.95m, 181.50m, 75.00m, 110.85m, 492.30m));
    }

    [Fact]
    public void Mes_de_31_dias_usa_31_no_divisor()
    {
        var c = Colaborador(valorPosto: 3100m);
        var dia = Dia(c, new DateOnly(2081, 12, 3), SemBatida, []);

        var linha = CalculoMedicaoMes.Linha(c, Dezembro, [dia], Parametros());

        (linha.DiasNoMes, linha.DiasFaturados, linha.FaltaDias).ShouldBe((31, 31m, 1m));
        linha.Valores!.TotalPosto.ShouldBe(3000m); // 3.100 − 1 × 3.100/31
    }

    [Fact]
    public void Falta_sem_registro_confirmada_vale_um_dia()
    {
        var c = Colaborador();
        var linha = Linha(c, Dia(c, N(3), SemBatida, []));

        (linha.FaltaDias, linha.CoberturaDias).ShouldBe((1m, 0m));
        linha.Valores!.TotalPosto.ShouldBe(2900m);
        linha.Valores.Glosa.ShouldBe(100m);
        linha.Valores.SalarioBruto.ShouldBe(1450m); // F/K × (K − L) = 1.500/30 × 29
    }

    [Fact]
    public void Glosa_em_reais_e_L_vezes_E_sobre_D_liquida_da_cobertura()
    {
        // 4-G: glosa total = Σ L × (E/D) líquida de O × (E/D). Uma falta (100) e um atestado coberto (L e O, sem glosa).
        var c = Colaborador();
        var linha = Linha(c, Dia(c, N(3), SemBatida, []), Dia(c, N(6), Atestado, [Registro(cobertura: true)]));

        (linha.FaltaDias, linha.CoberturaDias).ShouldBe((2m, 1m));
        linha.GlosaValor.ShouldBe(100m);
        linha.Valores!.Glosa.ShouldBe(100m); // a mesma glosa da linha (E − P), sem VT
    }

    [Fact]
    public void Glosa_em_reais_arredonda_a_2_casas_e_fica_nula_sem_valor_do_cargo()
    {
        var c = Colaborador(valorPosto: 1000m); // 1.000/30 = 33,333...
        Linha(c, Dia(c, N(3), SemBatida, [])).GlosaValor.ShouldBe(33.33m);

        var semValor = Colaborador(valorPosto: null);
        Linha(semValor, Dia(semValor, N(3), SemBatida, [])).GlosaValor.ShouldBeNull();
    }

    [Fact]
    public void Demissao_no_meio_do_mes_mantem_K_cheio_e_poe_os_dias_seguintes_em_L()
    {
        var c = Colaborador(demissao: N(20)); // trabalha até o dia 20; 21 a 30 = 10 dias
        var linha = Linha(c);

        (linha.DiasFaturados, linha.FaltaDias).ShouldBe((30m, 10m));
        linha.Valores!.TotalPosto.ShouldBe(2000m);
        linha.Valores.SalarioBruto.ShouldBe(1000m);
    }

    [Fact]
    public void Admissao_no_meio_do_mes_poe_os_dias_anteriores_em_L_provisorio()
    {
        var c = Colaborador(admissao: N(11)); // dias 1 a 10 fora do vínculo
        var linha = Linha(c);

        (linha.DiasFaturados, linha.FaltaDias).ShouldBe((30m, 10m));
        linha.Valores!.TotalPosto.ShouldBe(2000m);
    }

    [Fact]
    public void Dia_da_conferencia_fora_do_vinculo_nao_conta_duas_vezes()
    {
        var c = Colaborador(demissao: N(20));
        var linha = Linha(c, Dia(c, N(25), SemBatida, []));

        linha.FaltaDias.ShouldBe(10m);
    }

    [Fact]
    public void Atestado_com_cobertura_entra_em_L_e_em_O_e_nao_glosa()
    {
        var c = Colaborador();
        var linha = Linha(c, Dia(c, N(3), Atestado, [Registro(cobertura: true)]));

        (linha.FaltaDias, linha.CoberturaDias).ShouldBe((1m, 1m));
        linha.Valores!.TotalPosto.ShouldBe(3000m);
        linha.Valores.SalarioBruto.ShouldBe(1450m); // Y cai com L, como na planilha da Sollo
    }

    [Fact]
    public void Cobertura_parcial_glosa_a_diferenca()
    {
        var c = Colaborador();
        // Três dias de atestado: dois cobertos, um sem cobertura.
        var linha = Linha(c,
            Dia(c, N(3), Atestado, [Registro(cobertura: true)]),
            Dia(c, N(4), Atestado, [Registro(cobertura: true)]),
            Dia(c, N(5), Atestado, [Registro()]));

        (linha.FaltaDias, linha.CoberturaDias).ShouldBe((3m, 2m));
        linha.Valores!.TotalPosto.ShouldBe(2900m);
    }

    [Fact]
    public void Meio_periodo_coberto_e_meio_sem_cobertura_no_mesmo_dia()
    {
        var c = Colaborador();
        var linha = Linha(c, Dia(c, N(3), Atestado, [Registro(fracao: 0.5m, cobertura: true), Registro(fracao: 0.5m)]));

        (linha.FaltaDias, linha.CoberturaDias).ShouldBe((1m, 0.5m));
        linha.Valores!.TotalPosto.ShouldBe(2950m);
    }

    [Fact]
    public void Dispensa_de_cobertura_glosa_e_deixa_O_vazio()
    {
        var c = Colaborador();
        var linha = Linha(c, Dia(c, N(3), Atestado, [Registro(dispensa: true)]));

        (linha.FaltaDias, linha.CoberturaDias).ShouldBe((1m, 0m));
        linha.Valores!.TotalPosto.ShouldBe(2900m);
    }

    [Fact]
    public void Atestado_de_meio_periodo_vale_meio_dia()
    {
        var c = Colaborador();
        var linha = Linha(c, Dia(c, N(3), Atestado, [Registro(fracao: 0.5m)]));

        linha.FaltaDias.ShouldBe(0.5m);
        linha.Valores!.TotalPosto.ShouldBe(2950m);
    }

    [Fact]
    public void Dois_comparecimentos_de_meio_periodo_valem_um_dia()
    {
        var c = Colaborador();
        var comparecimento = new PontoDiaConferencia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Comparecimento);
        var linha = Linha(c, Dia(c, N(3), comparecimento,
            [Registro(TipoDocumentoAusencia.Comparecimento, 0.5m), Registro(TipoDocumentoAusencia.Declaracao, 0.5m)]));

        linha.FaltaDias.ShouldBe(1m);
    }

    [Fact]
    public void Um_comparecimento_so_nao_conta()
    {
        var c = Colaborador();
        var comparecimento = new PontoDiaConferencia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Comparecimento);
        var linha = Linha(c, Dia(c, N(3), comparecimento, [Registro(TipoDocumentoAusencia.Comparecimento, 0.5m)]));

        (linha.FaltaDias, linha.CoberturaDias).ShouldBe((0m, 0m));
    }

    [Fact]
    public void Dias_pendentes_e_devolvidos_nao_entram()
    {
        var c = Colaborador();
        var linha = Linha(c,
            Dia(c, N(3), SemBatida, [], status: null),
            Dia(c, N(4), SemBatida, [], status: StatusConferencia.Pendente),
            Dia(c, N(5), SemBatida, [], status: StatusConferencia.Devolvido));

        linha.FaltaDias.ShouldBe(0m);
    }

    [Fact]
    public void Cargo_sem_valor_sai_sem_valores_e_com_aviso()
    {
        var c = Colaborador(valorPosto: null, remuneracao: null);
        var conferencia = new ConferenciaMes(false, [Dia(c, N(3), SemBatida, [])]);

        var (linhas, avisos) = CalculoMedicaoMes.Calcular(Novembro, [c], conferencia, new HashSet<Guid> { c.Id }, Parametros());

        linhas.Single().Valores.ShouldBeNull();
        linhas.Single().FaltaDias.ShouldBe(1m); // os dias continuam apurados
        avisos.Select(a => (a.Codigo, a.ColaboradorId)).ShouldBe([(CalculoMedicaoMes.AvisoCargoSemValor, (Guid?)c.Id)]);
        avisos[0].Mensagem.ShouldContain("Recepcionista");
        avisos[0].Mensagem.ShouldNotContain(c.Nome);
    }

    [Fact]
    public void VA_e_VT_do_mes()
    {
        var c = Colaborador();
        var parametros = Parametros(va: 46.38m, vts: new Dictionary<Guid, decimal> { [c.Id] = 150m });

        var linha = CalculoMedicaoMes.Linha(c, Novembro, [], parametros);

        // Novembro de 2081: 30 dias, começa num sábado, 10 de fim de semana → 20 úteis.
        (linha.VaDia, linha.VaDias, linha.VtGo).ShouldBe(((decimal?)46.38m, (decimal?)20m, (decimal?)150m));
        linha.Valores!.VaTotal.ShouldBe(927.60m);
        linha.Valores.TotalPosto.ShouldBe(3150m); // V somado uma vez
    }

    [Fact]
    public void Sem_parametros_VA_e_VT_ficam_vazios()
    {
        var linha = Linha(Colaborador());

        (linha.VaDia, linha.VaDias, linha.VtGo).ShouldBe(((decimal?)null, (decimal?)null, (decimal?)null));
    }

    [Fact]
    public void VA_do_cargo_e_VT_do_colaborador_prevalecem_sobre_os_parametros_antigos()
    {
        // docs/04 4-H: VA por dia vem do cargo e VT do cadastro do colaborador.
        var c = Colaborador() with { VaDia = 47.00m, VtGo = 120m };
        var parametros = Parametros(va: 46.38m, vts: new Dictionary<Guid, decimal> { [c.Id] = 150m });

        var linha = CalculoMedicaoMes.Linha(c, Novembro, [], parametros);

        (linha.VaDia, linha.VaDias, linha.VtGo).ShouldBe(((decimal?)47.00m, (decimal?)20m, (decimal?)120m));
        linha.Valores!.VaTotal.ShouldBe(940.00m);
        linha.Valores.TotalPosto.ShouldBe(3120m);
    }

    [Fact]
    public void VA_do_cargo_igual_a_zero_e_sem_VA()
    {
        var c = Colaborador() with { VaDia = 0m };

        var linha = CalculoMedicaoMes.Linha(c, Novembro, [], Parametros(va: 46.38m));

        (linha.VaDia, linha.VaDias).ShouldBe(((decimal?)null, (decimal?)null));
    }

    [Fact]
    public void Cargo_com_VA_e_colaborador_nao_optante()
    {
        // Não optante chega ao cálculo com VtGo null (ConsultaMedicao passa o VT só do optante).
        var c = Colaborador() with { VaDia = 46.38m };

        var linha = CalculoMedicaoMes.Linha(c, Novembro, [], Parametros());

        (linha.VaDia, linha.VaDias, linha.VtGo).ShouldBe(((decimal?)46.38m, (decimal?)20m, (decimal?)null));
        linha.Valores!.TotalPosto.ShouldBe(3000m);
    }

    [Fact]
    public void Arredonda_so_no_fim_de_cada_valor()
    {
        // E = 1.000 em 30 dias: diária 33,333...; uma falta → P = 966,666... → 966,67.
        var c = Colaborador(valorPosto: 1000m, remuneracao: 1000m);
        var linha = Linha(c, Dia(c, N(3), SemBatida, []));

        linha.Valores!.TotalPosto.ShouldBe(966.67m);
        linha.Valores.SalarioBruto.ShouldBe(966.67m);
        // 13º sobre o Y SEM arredondar: 966,666... × 8,33% = 80,5233 → 80,52.
        linha.Valores.DecimoTerceiro.ShouldBe(80.52m);
        // AD sobre a soma sem arredondar (16/12): 966,666... × 32,82% = 317,26.
        linha.Valores.ProvisaoTotal.ShouldBe(317.26m);
    }

    [Fact]
    public void Dias_de_VA_ficam_dentro_do_vinculo()
    {
        // Demissão na sexta, 14/11/2081: úteis de 3 a 7 e de 10 a 14 = 10.
        var c = Colaborador(demissao: N(14));
        CalculoMedicaoMes.DiasUteisNoVinculo(c, Novembro).ShouldBe(10);
        CalculoMedicaoMes.DiasForaDoVinculo(c, Novembro).ShouldBe(16);
    }

    [Fact]
    public void Entra_quem_tem_vinculo_no_mes()
    {
        CalculoMedicaoMes.Entra(Colaborador(), Novembro).ShouldBeTrue();
        CalculoMedicaoMes.Entra(Colaborador(demissao: N(1)), Novembro).ShouldBeTrue();
        CalculoMedicaoMes.Entra(Colaborador(demissao: new DateOnly(2081, 10, 31)), Novembro).ShouldBeFalse();
        CalculoMedicaoMes.Entra(Colaborador(admissao: N(30)), Novembro).ShouldBeTrue();
        CalculoMedicaoMes.Entra(Colaborador(admissao: new DateOnly(2081, 12, 1)), Novembro).ShouldBeFalse();
    }

    [Fact]
    public void Calcular_ordena_por_nome_e_avisa_sem_matricula_sem_ponto_e_cobertura_sem_ponto()
    {
        var bia = Colaborador(nome: "Bia Ficticia M4", matricula: null);
        var ana = Colaborador(nome: "Ána Ficticia M4");
        var caio = Colaborador(nome: "Caio Ficticio M4", cargo: null, valorPosto: null, remuneracao: null);
        var fora = Colaborador(nome: "Davi Ficticio M4", demissao: new DateOnly(2081, 10, 1));
        var conferencia = new ConferenciaMes(false,
        [
            Dia(ana, N(3), Atestado, [Registro(cobertura: true, pontoCoberturaPendente: true)]),
            Dia(ana, N(4), SemBatida, [], status: null),
            Dia(ana, N(5), SemBatida, [], status: StatusConferencia.Devolvido),
        ]);

        var (linhas, avisos) = CalculoMedicaoMes.Calcular(
            Novembro, [bia, caio, fora, ana], conferencia, new HashSet<Guid> { ana.Id, caio.Id }, Parametros());

        linhas.Select(l => l.Colaborador.Id).ShouldBe([ana.Id, bia.Id, caio.Id]);
        avisos.Select(a => (a.Codigo, a.ColaboradorId)).ShouldBe(
        [
            (CalculoMedicaoMes.AvisoDiasPendentes, (Guid?)null),
            (CalculoMedicaoMes.AvisoDiaDevolvido, ana.Id),
            (CalculoMedicaoMes.AvisoPontoCoberturaPendente, ana.Id),
            (CalculoMedicaoMes.AvisoSemMatricula, bia.Id),
            (CalculoMedicaoMes.AvisoSemPonto, bia.Id),
            (CalculoMedicaoMes.AvisoSemCargo, caio.Id),
        ]);
        avisos.ShouldAllBe(a => !a.Mensagem.Contains("Ficticia") && !a.Mensagem.Contains("Ficticio"));
        avisos.Single(a => a.Codigo == CalculoMedicaoMes.AvisoPontoCoberturaPendente).Mensagem.ShouldContain("03/11/2081");
        avisos[0].Mensagem.ShouldStartWith("Falta 1 dia para decidir");
    }

    [Fact]
    public void Dias_pendentes_viram_um_aviso_so_com_o_total_do_mes()
    {
        var ana = Colaborador(nome: "Ana Ficticia M4");
        var bia = Colaborador(nome: "Bia Ficticia M4");
        var conferencia = new ConferenciaMes(false,
        [
            Dia(ana, N(3), SemBatida, [], status: null),
            Dia(ana, N(4), SemBatida, [], status: StatusConferencia.Pendente),
            Dia(bia, N(5), SemBatida, [], status: null),
        ]);

        var (_, avisos) = CalculoMedicaoMes.Calcular(
            Novembro, [ana, bia], conferencia, new HashSet<Guid> { ana.Id, bia.Id }, Parametros());

        avisos.Select(a => (a.Codigo, a.ColaboradorId)).ShouldBe([(CalculoMedicaoMes.AvisoDiasPendentes, (Guid?)null)]);
        avisos[0].Mensagem.ShouldStartWith("Faltam 3 dias para decidir");
    }

    // ------------------------------------------------------------------ M e N = 0 (correção de 15/12)
    // A Sollo não desconta atraso: M e N saem 0 e o saldo negativo fica só como informação (SaldoNegativoMinutos).

    private static SaldoNegativoDia Saldo(ColaboradorMedicao c, DateOnly data, int minutos) => new(c.Id, data, minutos);

    [Fact]
    public void Saldo_negativo_nao_entra_em_M_N_L_nem_P()
    {
        var c = Colaborador();
        // −0:25 e −0:50 = 75 min: antes da correção, M 1 e N 15 (P 2.985,80).
        var linha = CalculoMedicaoMes.Linha(c, Novembro, [], Parametros(), [Saldo(c, N(3), 25), Saldo(c, N(4), 50)]);

        (linha.FaltaHoras, linha.FaltaMinutos, linha.FaltaDias).ShouldBe((0m, 0m, 0m));
        linha.Valores!.TotalPosto.ShouldBe(3000m);
        linha.Valores.SalarioBruto.ShouldBe(1500m);
    }

    [Fact]
    public void Saldo_negativo_fica_como_informacao_na_linha()
    {
        var c = Colaborador();
        var linha = CalculoMedicaoMes.Linha(c, Novembro, [], Parametros(), [Saldo(c, N(3), 25), Saldo(c, N(4), 50)]);

        linha.SaldoNegativoMinutos.ShouldBe(75);
    }

    [Fact]
    public void Dia_com_registro_confirmado_fica_fora_do_saldo_informativo_e_o_nao_confirmado_conta()
    {
        var c = Colaborador();
        var trabalhado = new PontoDiaConferencia(SituacaoDiaPonto.Trabalhado, null);
        var naoConfirmado = new RegistroDiaConferencia(
            Guid.NewGuid(), TipoDocumentoAusencia.Comparecimento, 0.5m, StatusRegistroAusencia.Registrado, false, false, false);
        var dias = new[]
        {
            Dia(c, N(3), trabalhado, [Registro(TipoDocumentoAusencia.Comparecimento, 0.5m)]),
            Dia(c, N(5), trabalhado, [naoConfirmado]),
        };

        var linha = CalculoMedicaoMes.Linha(c, Novembro, dias, Parametros(),
            [Saldo(c, N(3), 120), Saldo(c, N(4), 30), Saldo(c, N(5), 10)]);

        linha.SaldoNegativoMinutos.ShouldBe(40); // 30 + 10; o dia 3 (−2:00) tem registro confirmado
        (linha.FaltaHoras, linha.FaltaMinutos).ShouldBe((0m, 0m));
    }

    [Fact]
    public void Saldo_informativo_ignora_saldo_fora_do_vinculo_e_de_outro_colaborador()
    {
        var c = Colaborador(demissao: N(20));
        var outro = Colaborador();

        var minutos = CalculoMedicaoMes.MinutosDeFalta(c, [Saldo(c, N(10), 60), Saldo(c, N(25), 60), Saldo(outro, N(10), 60)], []);

        minutos.ShouldBe(60);
    }

    [Fact]
    public void Calcular_leva_os_saldos_a_linha_de_cada_um()
    {
        var ana = Colaborador(nome: "Ana Ficticia M4");
        var bia = Colaborador(nome: "Bia Ficticia M4");

        var (linhas, _) = CalculoMedicaoMes.Calcular(Novembro, [ana, bia], new ConferenciaMes(false, []),
            new HashSet<Guid> { ana.Id, bia.Id }, Parametros(), [Saldo(ana, N(3), 130), Saldo(bia, N(3), 5)]);

        linhas.Select(l => (l.FaltaHoras, l.FaltaMinutos, l.SaldoNegativoMinutos)).ShouldBe([(0m, 0m, 130), (0m, 0m, 5)]);
    }

    [Fact]
    public void Mes_sem_ponto_tem_um_aviso_so()
    {
        var c = Colaborador();
        var (linhas, avisos) = CalculoMedicaoMes.Calcular(Novembro, [c], new ConferenciaMes(true, []), new HashSet<Guid>(), Parametros());

        linhas.Single().FaltaDias.ShouldBe(0m);
        avisos.Select(a => (a.Codigo, a.ColaboradorId)).ShouldBe([(CalculoMedicaoMes.AvisoMesSemPonto, (Guid?)null)]);
    }
}
