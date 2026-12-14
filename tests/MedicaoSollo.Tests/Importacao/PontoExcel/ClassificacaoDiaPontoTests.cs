using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Tests.Importacao.PontoExcel;

/// <summary>docs/04 4-D, "Classificação do dia": os sete valores de <c>situacao</c> (regra pura).</summary>
public class ClassificacaoDiaPontoTests
{
    private static readonly DateOnly Corte = new(2078, 3, 10);

    private static readonly IReadOnlyDictionary<string, TipoTraducaoPonto> Traducoes = new Dictionary<string, TipoTraducaoPonto>
    {
        ["FOLGA ESCALA"] = TipoTraducaoPonto.Folga,
        ["ATESTADO FICTICIO"] = TipoTraducaoPonto.Atestado,
        ["FERIADO FICTICIO"] = TipoTraducaoPonto.Feriado,
        ["TEXTO IGNORADO"] = TipoTraducaoPonto.Ignorar,
    };

    private static DadosDiaPontoExcel Dia(
        int dia, int? e1 = null, int? s1 = null, int? e2 = null, int? s2 = null, string? cargaTexto = null, string? obs = null) =>
        new(new DateOnly(2078, 3, dia), "JORNADA FICTICIA", "Relógio", e1, s1, e2, s2,
            cargaTexto is null ? 480 : null, cargaTexto, null, null, null, obs);

    private static SituacaoDiaPonto Classificar(DadosDiaPontoExcel dia, DateOnly? corte = null) =>
        ClassificacaoDiaPonto.Classificar(dia, corte ?? Corte, Traducoes);

    [Fact]
    public void Trabalhado_com_os_pares_completos()
    {
        Classificar(Dia(2, 480, 720, 780, 1020)).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, 480, 1020)).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, e2: 780, s2: 1020)).ShouldBe(SituacaoDiaPonto.Trabalhado);
    }

    [Fact]
    public void Batida_incompleta_quando_falta_saida_ou_entrada()
    {
        Classificar(Dia(2, 480, 720, 780)).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);
        Classificar(Dia(2, s1: 720)).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);
    }

    [Fact]
    public void Dia_da_exportacao_so_com_a_entrada_e_batida_incompleta_e_nao_sem_batida()
    {
        // O arquivo foi exportado no meio do dia 10: a dataCorte é o próprio dia, que só tem a entrada.
        Classificar(Dia(10, e1: 480), Corte).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);
    }

    [Fact]
    public void Folga_e_ocorrencia_pela_traducao_do_texto_da_carga()
    {
        Classificar(Dia(2, cargaTexto: "  folga   escala ")).ShouldBe(SituacaoDiaPonto.Folga);
        Classificar(Dia(2, cargaTexto: "Atestado Fictício")).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Dia(2, cargaTexto: "Feriado Ficticio")).ShouldBe(SituacaoDiaPonto.Ocorrencia);

        // A tradução vale mesmo com batida e mesmo depois do corte.
        Classificar(Dia(2, 480, 1020, cargaTexto: "Folga Escala")).ShouldBe(SituacaoDiaPonto.Folga);
        Classificar(Dia(20, cargaTexto: "Folga Escala")).ShouldBe(SituacaoDiaPonto.Folga);
    }

    [Fact]
    public void Ocorrencia_sem_batida_com_observacao()
    {
        Classificar(Dia(2, obs: "Texto ficticio")).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Dia(20, obs: "Texto ficticio")).ShouldBe(SituacaoDiaPonto.Ocorrencia);

        // Com batida, a observação não muda nada.
        Classificar(Dia(2, 480, 1020, obs: "Texto ficticio")).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, obs: "   ")).ShouldBe(SituacaoDiaPonto.SemBatida);
    }

    [Fact]
    public void Ocorrencia_nao_reconhecida_quando_o_texto_nao_tem_traducao()
    {
        Classificar(Dia(2, cargaTexto: "Texto Sem Traducao")).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
        Classificar(Dia(2, 480, 1020, cargaTexto: "Texto Sem Traducao")).ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
        ClassificacaoDiaPonto.Classificar(Dia(2, cargaTexto: "Folga Escala"), Corte, new Dictionary<string, TipoTraducaoPonto>())
            .ShouldBe(SituacaoDiaPonto.OcorrenciaNaoReconhecida);
    }

    [Fact]
    public void Sem_batida_ate_o_corte_e_futuro_depois()
    {
        Classificar(Dia(9)).ShouldBe(SituacaoDiaPonto.SemBatida);
        Classificar(Dia(10)).ShouldBe(SituacaoDiaPonto.SemBatida);
        Classificar(Dia(11)).ShouldBe(SituacaoDiaPonto.Futuro);
    }

    [Fact]
    public void Sem_data_corte_o_dia_sem_batida_e_futuro()
    {
        // Arquivo sem batida nenhuma: não dá para saber até quando ele vai; nunca vira candidato a falta.
        ClassificacaoDiaPonto.Classificar(Dia(2), null, Traducoes).ShouldBe(SituacaoDiaPonto.Futuro);
    }

    [Fact]
    public void Ignorar_classifica_o_dia_pelas_batidas()
    {
        Classificar(Dia(2, 480, 1020, cargaTexto: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.Trabalhado);
        Classificar(Dia(2, 480, cargaTexto: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.BatidaIncompleta);
        Classificar(Dia(2, cargaTexto: "Texto Ignorado", obs: "Texto ficticio")).ShouldBe(SituacaoDiaPonto.Ocorrencia);
        Classificar(Dia(2, cargaTexto: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.SemBatida);
        Classificar(Dia(20, cargaTexto: "Texto Ignorado")).ShouldBe(SituacaoDiaPonto.Futuro);
    }
}
