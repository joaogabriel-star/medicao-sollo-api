using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>
/// docs/04 4-D bis, regras 3, 6 e 7: a <c>situacao</c> do dia (regra pura), com o seed da regra 5 (textos do arquivo real,
/// sem dado pessoal) e as formas que o arquivo real de novembro mostrou.
/// </summary>
public class ClassificacaoDiaPontoTests
{
    private static readonly DateOnly Corte = new(2078, 11, 10);

    private const string Comparecimento = "Lanç. Operacional - MCID - DECLARAÇÃO COMP.";

    private static readonly IReadOnlyDictionary<string, TipoTraducaoPonto> Traducoes = new Dictionary<string, TipoTraducaoPonto>(
        TraducaoOcorrenciaPonto.Seed.Select(s => KeyValuePair.Create(ClassificacaoDiaPonto.ChaveTexto(s.Texto), s.Tipo)))
    {
        ["TEXTO IGNORADO"] = TipoTraducaoPonto.Ignorar,
        ["CARGA ATESTADO FICTICIA"] = TipoTraducaoPonto.Atestado,
    };

    /// <summary>Carga padrão 08:00; <paramref name="carga"/> null = <c>Carga</c> vazia; com <paramref name="cargaTexto"/>, sem horas.</summary>
    private static DadosDiaPontoExcel Dia(
        int dia, int? e1 = null, int? s1 = null, int? e2 = null, int? s2 = null, int? carga = 480, string? cargaTexto = null,
        string? obs = null, int? e3 = null, int? s3 = null) =>
        new(new DateOnly(2078, 11, dia), "JORNADA FICTICIA", "Relógio", e1, s1, e2, s2,
            cargaTexto is null ? carga : null, cargaTexto, null, null, null, obs, e3, s3);

    private static DadosDiaPontoExcel Quatro(int dia, int? carga = 480, string? cargaTexto = null, string? obs = null) =>
        Dia(dia, 480, 720, 780, 1020, carga, cargaTexto, obs);

    private static SituacaoDiaPonto Classificar(DadosDiaPontoExcel dia, DateOnly? corte = null) =>
        ClassificacaoDiaPonto.Classificar(dia, corte ?? Corte, Traducoes);

    // ---- Casos do arquivo real ----

    [Fact]
    public void Comparecimento_com_4_batidas_e_ocorrencia()
    {
        Classificar(Quatro(3, obs: Comparecimento)).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Dia(3, 480, 720, obs: Comparecimento)).ShouldBe(SituacaoDiaPonto.Ocorrencia); // parcial
    }

    [Fact]
    public void Falta_pura_sem_batida_com_carga_em_horas_e_sem_observacao_e_sem_batida_ate_o_corte()
    {
        Classificar(Dia(9)).ShouldBe(SituacaoDiaPonto.SemBatida);
        Classificar(Dia(10)).ShouldBe(SituacaoDiaPonto.SemBatida);
        Classificar(Dia(11)).ShouldBe(SituacaoDiaPonto.Futuro);
        ClassificacaoDiaPonto.Classificar(Dia(2), null, Traducoes).ShouldBe(SituacaoDiaPonto.Futuro); // arquivo sem batida
    }

    [Fact]
    public void Folga_escala_com_batidas_e_trabalhado_e_sem_batidas_e_folga()
    {
        Classificar(Quatro(10, cargaTexto: "Folga Escala")).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, cargaTexto: "  folga   escala ")).ShouldBe(SituacaoDiaPonto.Folga);
        Classificar(Dia(20, cargaTexto: "Folga Escala")).ShouldBe(SituacaoDiaPonto.Folga); // depois do corte também
    }

    [Fact]
    public void Carga_zero_sem_batida_e_folga()
    {
        Classificar(Dia(2, carga: 0)).ShouldBe(SituacaoDiaPonto.Folga);
        Classificar(Dia(20, carga: 0)).ShouldBe(SituacaoDiaPonto.Folga);
    }

    [Fact]
    public void Carga_vazia_sem_batida_e_sem_jornada_e_com_batida_e_trabalhado()
    {
        Classificar(Dia(2, carga: null)).ShouldBe(SituacaoDiaPonto.SemJornada);
        Classificar(Dia(20, carga: null)).ShouldBe(SituacaoDiaPonto.SemJornada);
        Classificar(Quatro(2, carga: null)).ShouldBe(SituacaoDiaPonto.Trabalhado);
    }

    [Fact]
    public void Batidas_parciais_sao_trabalhado()
    {
        Classificar(Dia(2, e1: 480, s2: 1020)).ShouldBe(SituacaoDiaPonto.Trabalhado);  // sem intervalo
        Classificar(Dia(2, e2: 780, s2: 1020)).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, 480, 1020)).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, 480, 720, 780, 1020, e3: 1080, s3: 1140)).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, e1: 480, s3: 1140)).ShouldBe(SituacaoDiaPonto.Trabalhado);
    }

    [Fact]
    public void Batida_incompleta_so_com_entrada_sem_a_saida()
    {
        Classificar(Dia(2, 480, 720, 780)).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);           // ímpar
        Classificar(Dia(2, s1: 720)).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);                 // ímpar
        Classificar(Dia(2, s1: 720, e2: 780)).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);        // último par aberto
        Classificar(Dia(2, 480, 720, 780, 1020, e3: 1080)).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);
        Classificar(Dia(10, e1: 480)).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);                // dia da exportação
    }

    [Theory]
    [InlineData("Lanç. Operacional - MCID - ATESTADO COMPARECIMENTO")]
    [InlineData("Lanç. Operacional - MCID - ATEST ACOMP")]
    [InlineData(Comparecimento)]
    [InlineData("Lanç. Operacional - MCID - ABONO")]
    [InlineData("Lanç. Operacional - MCID - COMPENSAÇÃO")]
    [InlineData("Lanç. Operacional - FOLGA TSE")]
    [InlineData("FERIADO - FINADOS")]
    [InlineData("FERIADO - PROCLAMAÇÃO DA REPÚBLICA")]
    [InlineData("FERIADO - DIA DA CONSCIÊNCIA NEGRA")]
    [InlineData("FALTA")]
    public void Observacao_traduzida_e_ocorrencia_com_ou_sem_batida_antes_e_depois_do_corte(string observacao)
    {
        Classificar(Dia(2, obs: observacao)).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Dia(20, obs: observacao)).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Quatro(2, obs: observacao)).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Dia(2, cargaTexto: "Folga Escala", obs: observacao)).ShouldBe(SituacaoDiaPonto.Ocorrencia);
    }

    [Fact]
    public void Observacao_compara_sem_acento_caixa_nem_espacos_mas_com_igualdade_exata()
    {
        Classificar(Dia(2, obs: "lanc. operacional  -  mcid - abono")).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Dia(2, obs: "Lanç. Operacional - MCID - ABONO PARCIAL")).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
    }

    // ---- Tipo da ocorrência (4-E, M3-b) ----

    [Fact]
    public void Tipo_da_ocorrencia_vem_da_observacao_ou_da_carga_e_so_com_ocorrencia()
    {
        ClassificacaoDiaPonto.ClassificarComTipo(Quatro(3, obs: Comparecimento), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Comparecimento));
        ClassificacaoDiaPonto.ClassificarComTipo(Dia(2, obs: "FERIADO - FINADOS"), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Feriado));
        ClassificacaoDiaPonto.ClassificarComTipo(Dia(2, obs: "Lanç. Operacional - FOLGA TSE"), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Folga));
        ClassificacaoDiaPonto.ClassificarComTipo(Dia(2, cargaTexto: "Carga Atestado Ficticia"), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Atestado));

        // A observação vence a Carga.
        ClassificacaoDiaPonto.ClassificarComTipo(Dia(2, cargaTexto: "Carga Atestado Ficticia", obs: "FALTA"), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Falta));

        // Fora de Ocorrencia, sem tipo (inclusive a Folga Escala, que é tradução Folga, e o Ignorar).
        ClassificacaoDiaPonto.ClassificarComTipo(Dia(2, cargaTexto: "Folga Escala"), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.Folga, null));
        ClassificacaoDiaPonto.ClassificarComTipo(Dia(2, obs: "Texto Ignorado"), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.SemBatida, null));
        ClassificacaoDiaPonto.ClassificarComTipo(Dia(2, obs: "Sem Traducao"), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.OcorrenciaNaoReconhecida, null));
        ClassificacaoDiaPonto.ClassificarComTipo(Quatro(2), Corte, Traducoes)
            .ShouldBe(new ClassificacaoDia(SituacaoDiaPonto.Trabalhado, null));
    }

    [Fact]
    public void Dia_grava_o_tipo_so_com_ocorrencia()
    {
        var dia = new DiaPontoExcel(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Dia(2), SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Falta);
        dia.OcorrenciaTipo.ShouldBe(TipoTraducaoPonto.Falta);

        dia.DefinirClassificacao(new ClassificacaoDia(SituacaoDiaPonto.SemBatida, TipoTraducaoPonto.Falta));
        (dia.Situacao, dia.OcorrenciaTipo).ShouldBe((SituacaoDiaPonto.SemBatida, (TipoTraducaoPonto?)null));
    }

    // ---- Textos sem tradução e Ignorar ----

    [Fact]
    public void Texto_sem_traducao_na_observacao_ou_na_carga_e_nao_reconhecida_mesmo_com_batida()
    {
        Classificar(Dia(2, obs: "Observacao Sem Traducao")).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
        Classificar(Quatro(2, obs: "Observacao Sem Traducao")).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
        Classificar(Dia(2, cargaTexto: "Carga Sem Traducao")).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
        Classificar(Quatro(2, cargaTexto: "Carga Sem Traducao")).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
        ClassificacaoDiaPonto.Classificar(Dia(2, cargaTexto: "Folga Escala"), Corte, new Dictionary<string, TipoTraducaoPonto>())
            .ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);

        // A observação traduzida vem antes: a Carga sem tradução não tira a ocorrência.
        Classificar(Dia(2, cargaTexto: "Carga Sem Traducao", obs: "FALTA")).ShouldBe(SituacaoDiaPonto.Ocorrencia);
    }

    [Fact]
    public void Carga_em_texto_traduzida_como_ocorrencia_continua_ocorrencia()
    {
        Classificar(Dia(2, cargaTexto: "Carga Atestado Ficticia")).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Quatro(2, cargaTexto: "Carga Atestado Ficticia")).ShouldBe(SituacaoDiaPonto.Ocorrencia);
    }

    [Fact]
    public void Ignorar_vale_como_celula_vazia()
    {
        // Na observação: segue pelas batidas e pela Carga.
        Classificar(Quatro(2, obs: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, obs: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.SemBatida);
        Classificar(Dia(20, obs: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.Futuro);
        Classificar(Dia(2, cargaTexto: "Folga Escala", obs: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.Folga);

        // Na Carga: como Carga vazia.
        Classificar(Quatro(2, cargaTexto: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, 480, cargaTexto: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);
        Classificar(Dia(2, cargaTexto: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.SemJornada);
        Classificar(Dia(2, cargaTexto: "Texto Ignorado", obs: Comparecimento)).ShouldBe(SituacaoDiaPonto.Ocorrencia);
    }

    [Fact]
    public void Textos_sem_traducao_sao_os_da_carga_e_os_da_observacao()
    {
        ClassificacaoDiaPonto.TextosSemTraducao(Dia(2, cargaTexto: "Carga X", obs: "Obs Y"), Traducoes).ShouldBe(["Carga X", "Obs Y"]);
        ClassificacaoDiaPonto.TextosSemTraducao(Dia(2, cargaTexto: "Folga Escala", obs: "FALTA"), Traducoes).ShouldBeEmpty();
        ClassificacaoDiaPonto.TextosSemTraducao(Dia(2, cargaTexto: "Carga X", obs: "FALTA"), Traducoes).ShouldBe(["Carga X"]);
        ClassificacaoDiaPonto.TextosSemTraducao(Dia(2, obs: "  "), Traducoes).ShouldBeEmpty();
    }

    // ---- Seed (regra 5) ----

    [Fact]
    public void Seed_tem_os_11_textos_da_4_d_bis_com_chaves_distintas()
    {
        var seed = TraducaoOcorrenciaPonto.Seed;
        seed.Count.ShouldBe(11);
        seed.Select(s => ClassificacaoDiaPonto.ChaveTexto(s.Texto)).Distinct().Count().ShouldBe(11);
        seed.ShouldContain(("Folga Escala", TipoTraducaoPonto.Folga));
        seed.ShouldContain(("Lanç. Operacional - FOLGA TSE", TipoTraducaoPonto.Folga));
        seed.ShouldContain((Comparecimento, TipoTraducaoPonto.Comparecimento));
        seed.ShouldContain(("Lanç. Operacional - MCID - COMPENSAÇÃO", TipoTraducaoPonto.Compensacao));
        seed.Count(s => s.Tipo == TipoTraducaoPonto.Feriado).ShouldBe(3);
        seed.Count(s => s.Tipo == TipoTraducaoPonto.Atestado).ShouldBe(2);
        seed.ShouldContain(("FALTA", TipoTraducaoPonto.Falta));
        seed.ShouldAllBe(s => s.Texto.Length <= TraducaoOcorrenciaPonto.TamanhoMaximoTexto);
    }

    [Fact]
    public void Seed_completa_so_a_lista_vazia_ou_exatamente_a_do_seed_antigo()
    {
        var contrato = Guid.NewGuid();
        TraducaoOcorrenciaPonto T(string texto, TipoTraducaoPonto tipo) => new(contrato, texto, tipo);

        TraducaoOcorrenciaPonto.FaltandoNoSeed([]).ShouldBe(TraducaoOcorrenciaPonto.Seed);

        // Exatamente o seed antigo (escrito de outro jeito conta, pela chave): ganha os 10 que faltam.
        var completar = TraducaoOcorrenciaPonto.FaltandoNoSeed([T("  folga  ESCALA ", TipoTraducaoPonto.Folga)]);
        completar.Count.ShouldBe(10);
        completar.ShouldNotContain(s => s.Texto == TraducaoOcorrenciaPonto.TextoSeed);
        completar.ShouldContain(("FALTA", TipoTraducaoPonto.Falta));

        // Qualquer outra lista é do Admin: nada.
        TraducaoOcorrenciaPonto.FaltandoNoSeed([T("Folga Escala", TipoTraducaoPonto.Outro)]).ShouldBeEmpty();
        TraducaoOcorrenciaPonto.FaltandoNoSeed([T("Outro Texto", TipoTraducaoPonto.Folga)]).ShouldBeEmpty();
        TraducaoOcorrenciaPonto.FaltandoNoSeed([T("Folga Escala", TipoTraducaoPonto.Folga), T("FALTA", TipoTraducaoPonto.Falta)])
            .ShouldBeEmpty();
    }
}
