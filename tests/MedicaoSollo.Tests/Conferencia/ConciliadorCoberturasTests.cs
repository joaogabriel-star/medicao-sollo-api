using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// Docs/02 seção 3.6, passo 5: conciliação "Cob.:" × "Sub.:" e os achados R05, R06 e R21. Nomes FICTÍCIOS.
/// Dia usado: 03/11/2026, uma terça.
/// </summary>
public sealed class ConciliadorCoberturasTests
{
    private static readonly Guid Competencia = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Bruno = Guid.NewGuid();
    private static readonly Guid Carla = Guid.NewGuid();

    private const string NomeAna = "ANA FICTICIA PRIMEIRA";
    private const string NomeBruno = "BRUNO FICTICIO SEGUNDO";
    private const string NomeCarla = "CARLA FICTICIA TERCEIRA";

    private static readonly DateOnly Dia3 = Nov(3);

    private sealed record Pessoa(int Pagina, Guid Id, string Nome, bool TemLinha, Func<DateOnly, DiaLido?> Trocar);

    private static Pessoa P(int pagina, Guid id, string nome, Func<DateOnly, DiaLido?>? trocar = null, bool temLinha = false) =>
        new(pagina, id, nome, temLinha, trocar ?? (_ => null));

    private static List<CartaoConferencia> Cartoes(params Pessoa[] pessoas)
    {
        var lidos = pessoas.Select(p => (Pessoa: p, Cartao: Cartao(p.Pagina, p.Trocar))).ToList();
        var calendario = CalendarioCompetencia.Montar(Novembro, lidos.Select(l => l.Cartao), []);
        return lidos
            .Select(l => new CartaoConferencia(
                l.Cartao.Pagina, l.Pessoa.Id, [l.Pessoa.Nome], l.Pessoa.TemLinha,
                AvaliadorDias.Avaliar(l.Cartao, calendario, meioPeriodoSemBatidaEhAusencia: true),
                l.Cartao.Dias.ToDictionary(d => d.Data, _ => Guid.NewGuid())))
            .ToList();
    }

    private static ResultadoConciliacao Conciliar(params Pessoa[] pessoas) =>
        ConciliadorCoberturas.Conciliar(Competencia, Cartoes(pessoas));

    /// <summary>Titular ausente no dia 3 com "Cob.:" (truncado, como no PDF).</summary>
    private static Func<DateOnly, DiaLido?> AusenteComCob(string nomeCobertura) =>
        d => d == Dia3 ? Dia(d, "ATESTADO MEDICO", 0, cobertura: TipoCoberturaPonto.Cob, nomeCobertura: nomeCobertura) : null;

    private static Func<DateOnly, DiaLido?> ComSub(string nomeTitular, int batidas = 4) =>
        d => d == Dia3 ? Dia(d, batidas: batidas, cobertura: TipoCoberturaPonto.Sub, nomeCobertura: nomeTitular) : null;

    private static Func<DateOnly, DiaLido?> SemBatidaNoDia3 => d => d == Dia3 ? Dia(d, batidas: 0) : null;

    [Fact]
    public void Cob_e_Sub_que_apontam_um_para_o_outro_conciliam()
    {
        var cartoes = Cartoes(
            P(10, Ana, NomeAna, AusenteComCob("BRUNO FICTICIO SEG")),
            P(11, Bruno, NomeBruno, ComSub(NomeAna)));

        var r = ConciliadorCoberturas.Conciliar(Competencia, cartoes);

        var c = r.Coberturas.ShouldHaveSingleItem();
        c.Status.ShouldBe(StatusConciliacaoCobertura.Conciliada);
        c.Efetiva.ShouldBeTrue();
        c.CompetenciaId.ShouldBe(Competencia);
        c.Data.ShouldBe(Dia3);
        c.TitularId.ShouldBe(Ana);
        c.SubstitutoId.ShouldBe(Bruno);
        c.SubstitutoNomeLido.ShouldBe("BRUNO FICTICIO SEG");
        c.Motivo.ShouldBe(TipoOcorrencia.AtestadoMedico);
        c.Origem.ShouldBe(OrigemOcorrencia.Ponto);
        c.SubstitutoComBatida.ShouldBeTrue();
        c.PrimeiraBatidaSubstituto.ShouldBe(new TimeOnly(8, 0));
        c.TitularDiaPontoId.ShouldBe(cartoes[0].DiaPontoPorData[Dia3]);
        c.SubstitutoDiaPontoId.ShouldBe(cartoes[1].DiaPontoPorData[Dia3]);
        r.Achados.ShouldBeEmpty(); // Bruno sem linha na planilha: não é cobertura em dobro
        r.SubSemTitular.ShouldBe(0);
        r.Coberto(Ana, Dia3).ShouldBeTrue();
        r.Coberto(Ana, Nov(4)).ShouldBeFalse();
    }

    [Fact]
    public void Conciliada_sem_batida_de_quem_cobriu_nao_e_efetiva_e_gera_R05()
    {
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeBruno)),
            P(11, Bruno, NomeBruno, ComSub(NomeAna, batidas: 0)));

        var c = r.Coberturas.ShouldHaveSingleItem();
        c.Status.ShouldBe(StatusConciliacaoCobertura.Conciliada);
        c.Efetiva.ShouldBeFalse();
        c.PrimeiraBatidaSubstituto.ShouldBeNull();
        r.Achados.ShouldHaveSingleItem()
            .ShouldBe(new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemBatida, Dia3, Ana, Bruno, 10));
    }

    [Fact]
    public void Cob_de_quem_nao_tem_cartao_conta_como_coberto_e_vira_duvida_R05()
    {
        var r = Conciliar(P(10, Ana, NomeAna, AusenteComCob("DANIEL INEXISTENTE")), P(11, Bruno, NomeBruno));

        var c = r.Coberturas.ShouldHaveSingleItem();
        c.Status.ShouldBe(StatusConciliacaoCobertura.SoTitular);
        c.Efetiva.ShouldBeTrue(); // como o Conferidor
        c.SubstitutoId.ShouldBeNull();
        c.SubstitutoDiaPontoId.ShouldBeNull();
        r.Achados.ShouldHaveSingleItem()
            .ShouldBe(new AchadoCobertura(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemCartao, Dia3, Ana, null, 10));
    }

    [Theory]
    [InlineData(4, true, MotivoAchadoCobertura.SemSubNoSubstituto)]
    [InlineData(0, false, MotivoAchadoCobertura.SubstitutoSemBatida)]
    public void Cob_sem_Sub_no_cartao_de_quem_cobriu_fica_so_titular_com_R05(int batidas, bool efetiva, MotivoAchadoCobertura motivo)
    {
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeBruno)),
            P(11, Bruno, NomeBruno, d => d == Dia3 ? Dia(d, batidas: batidas) : null));

        var c = r.Coberturas.ShouldHaveSingleItem();
        c.Status.ShouldBe(StatusConciliacaoCobertura.SoTitular);
        c.SubstitutoId.ShouldBe(Bruno);
        c.Efetiva.ShouldBe(efetiva);
        r.Achados.ShouldHaveSingleItem().ShouldBe(new AchadoCobertura(RegraId.R05, motivo, Dia3, Ana, Bruno, 10));
    }

    [Fact]
    public void Sub_que_aponta_outra_pessoa_diverge_e_gera_R06()
    {
        // Ana diz que Bruno a cobriu; Bruno diz que cobriu Carla (que não tem "Cob.:" no dia).
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeBruno)),
            P(11, Bruno, NomeBruno, ComSub(NomeCarla)),
            P(12, Carla, NomeCarla));

        r.Coberturas.Select(c => (c.TitularId, c.SubstitutoId, c.Status, c.Efetiva)).ToArray().ShouldBe(new[]
        {
            (Ana, (Guid?)Bruno, StatusConciliacaoCobertura.Divergente, false),
            (Carla, (Guid?)Bruno, StatusConciliacaoCobertura.SoSubstituto, true),
        });
        r.Achados.ShouldHaveSingleItem()
            .ShouldBe(new AchadoCobertura(RegraId.R06, MotivoAchadoCobertura.PessoaDiferente, Dia3, Ana, Bruno, 10));
    }

    [Fact]
    public void Sub_que_aponta_um_titular_com_Cob_de_outra_pessoa_gera_um_unico_R06()
    {
        // Ana diz que Carla a cobriu; Carla não tem "Sub.:"; Bruno diz que cobriu Ana.
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeCarla)),
            P(11, Bruno, NomeBruno, ComSub(NomeAna)),
            P(12, Carla, NomeCarla));

        r.Coberturas.Select(c => (c.SubstitutoId, c.Status, c.Efetiva)).ToArray().ShouldBe(new[]
        {
            ((Guid?)Carla, StatusConciliacaoCobertura.SoTitular, true),
            ((Guid?)Bruno, StatusConciliacaoCobertura.Divergente, false),
        });
        r.Coberturas.ShouldAllBe(c => c.TitularId == Ana);
        r.Achados.Select(a => (a.Regra, a.Motivo, a.SubstitutoId)).ToArray().ShouldBe(new[]
        {
            (RegraId.R05, MotivoAchadoCobertura.SemSubNoSubstituto, (Guid?)Carla),
            (RegraId.R06, MotivoAchadoCobertura.PessoaDiferente, (Guid?)Bruno),
        });
    }

    [Fact]
    public void R06_nao_se_repete_quando_as_duas_pontas_divergem_do_mesmo_titular()
    {
        // Ana diz Bruno; Bruno diz Carla; Carla diz Ana. Ana: Divergente pela ponta dela e pela do Sub. de Carla.
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeBruno)),
            P(11, Bruno, NomeBruno, ComSub(NomeCarla)),
            P(12, Carla, NomeCarla, ComSub(NomeAna)));

        r.Achados.Count(a => a.Regra == RegraId.R06 && a.TitularId == Ana).ShouldBe(1);
    }

    [Fact]
    public void Sub_sem_Cob_no_titular_fica_so_substituto_sem_achado()
    {
        var r = Conciliar(P(10, Ana, NomeAna, SemBatidaNoDia3), P(11, Bruno, NomeBruno, ComSub(NomeAna)));

        var c = r.Coberturas.ShouldHaveSingleItem();
        c.Status.ShouldBe(StatusConciliacaoCobertura.SoSubstituto);
        c.Efetiva.ShouldBeTrue();
        c.TitularId.ShouldBe(Ana);
        c.SubstitutoId.ShouldBe(Bruno);
        c.SubstitutoNomeLido.ShouldBe(NomeBruno);
        r.Achados.ShouldBeEmpty();
    }

    [Fact]
    public void Sub_de_titular_que_nao_tem_cartao_so_e_contado()
    {
        var r = Conciliar(P(11, Bruno, NomeBruno, ComSub("DANIEL INEXISTENTE")));

        r.Coberturas.ShouldBeEmpty();
        r.Achados.ShouldBeEmpty();
        r.SubSemTitular.ShouldBe(1);
    }

    [Fact]
    public void Cobertura_em_fim_de_semana_e_ignorada()
    {
        var sabado = Nov(7);
        var r = Conciliar(
            P(10, Ana, NomeAna, d => d == sabado ? Dia(d, "FOLGA ESCALA", 0, carga: null, cobertura: TipoCoberturaPonto.Cob, nomeCobertura: NomeBruno) : null),
            P(11, Bruno, NomeBruno, d => d == sabado ? Dia(d, cobertura: TipoCoberturaPonto.Sub, nomeCobertura: NomeAna) : null));

        r.Coberturas.ShouldBeEmpty();
        r.SubSemTitular.ShouldBe(0);
    }

    [Fact]
    public void R21_quem_cobriu_e_tem_posto_proprio_na_planilha_cobre_em_dobro()
    {
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeBruno)),
            P(11, Bruno, NomeBruno, ComSub(NomeAna), temLinha: true));

        r.Coberturas.ShouldHaveSingleItem().Status.ShouldBe(StatusConciliacaoCobertura.Conciliada);
        r.Achados.ShouldHaveSingleItem()
            .ShouldBe(new AchadoCobertura(RegraId.R21, MotivoAchadoCobertura.CoberturaEmDobro, Dia3, Ana, Bruno, 11));
    }

    [Fact]
    public void R21_nao_vale_quando_o_proprio_posto_de_quem_cobriu_foi_coberto()
    {
        // Bruno cobre Ana; Carla declara ter coberto Bruno no mesmo dia (e bateu ponto).
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeBruno)),
            P(11, Bruno, NomeBruno, ComSub(NomeAna), temLinha: true),
            P(12, Carla, NomeCarla, ComSub(NomeBruno)));

        r.Coberto(Bruno, Dia3).ShouldBeTrue();
        r.Achados.ShouldNotContain(a => a.Regra == RegraId.R21);
    }

    [Fact]
    public void R21_nao_vale_sem_batida_de_quem_cobriu()
    {
        var r = Conciliar(
            P(10, Ana, NomeAna, AusenteComCob(NomeBruno)),
            P(11, Bruno, NomeBruno, ComSub(NomeAna, batidas: 0), temLinha: true));

        r.Achados.ShouldNotContain(a => a.Regra == RegraId.R21);
    }

    [Fact]
    public void Identificacao_pelo_nome_exige_semelhanca_minima_e_um_unico_melhor()
    {
        var gemeo = Guid.NewGuid();
        var cartoes = Cartoes(P(10, Ana, NomeAna), P(11, Bruno, NomeBruno), P(12, Carla, NomeCarla));
        var comGemeo = Cartoes(P(10, Ana, NomeAna), P(11, Bruno, NomeBruno), P(13, gemeo, NomeBruno));

        ConciliadorCoberturas.IdentificarPorNome("BRUNO FICTICIO SEG", Ana, cartoes).ShouldBe(Bruno);
        ConciliadorCoberturas.IdentificarPorNome("BRUNO FICTICIA SEGUNDO", Ana, cartoes).ShouldBe(Bruno); // um erro de leitura
        ConciliadorCoberturas.IdentificarPorNome("BRUNO", Ana, cartoes).ShouldBeNull();                 // curto demais
        ConciliadorCoberturas.IdentificarPorNome(NomeBruno, Bruno, cartoes).ShouldBeNull();              // o próprio cartão não conta
        ConciliadorCoberturas.IdentificarPorNome("  ", Ana, cartoes).ShouldBeNull();
        ConciliadorCoberturas.IdentificarPorNome(NomeBruno, Ana, comGemeo).ShouldBeNull();               // empate entre duas pessoas
    }

    [Fact]
    public void Nome_alternativo_tambem_identifica()
    {
        var cartoes = Cartoes(P(10, Ana, NomeAna), P(11, Bruno, NomeBruno));
        cartoes[1] = cartoes[1] with { Nomes = [NomeBruno, "BRUNO OUTRO NOME FICTICIO"] };

        ConciliadorCoberturas.IdentificarPorNome("BRUNO OUTRO NOME FICTICIO", Ana, cartoes).ShouldBe(Bruno);
    }

    [Fact]
    public void Ocorrencia_do_titular_recebe_a_cobertura_efetiva_do_dia()
    {
        // Ana: Cob. de Carla (SoTitular, efetiva) e Sub. de Bruno apontando para ela (Divergente). Vale Carla.
        var cartoes = Cartoes(
            P(10, Ana, NomeAna, d => d.Day switch
            {
                3 => Dia(d, "ATESTADO MEDICO", 0, cobertura: TipoCoberturaPonto.Cob, nomeCobertura: NomeCarla),
                4 => Dia(d, "ATESTADO MEDICO", 0),
                5 => Dia(d, "COMPENSACAO", 0),
                _ => null,
            }),
            P(11, Bruno, NomeBruno, ComSub(NomeAna)),
            P(12, Carla, NomeCarla));
        var ana = cartoes[0];
        var ocorrencias = GeradorOcorrencias.Gerar(Competencia, Ana, ana.Pagina, ana.Dias, ana.DiaPontoPorData);
        var r = ConciliadorCoberturas.Conciliar(Competencia, cartoes);

        ConciliadorCoberturas.AplicarNasOcorrencias(ocorrencias, r);

        ocorrencias.Select(o => (o.DataInicio.Day, o.Tratamento, o.SubstitutoId)).ToArray().ShouldBe(new[]
        {
            (3, Tratamento.Cobertura, (Guid?)Carla),
            (4, Tratamento.SemCobertura, (Guid?)null),
            (5, Tratamento.Compensacao, (Guid?)null),
        });
    }
}
