using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Conferencia.Regras;

namespace MedicaoSollo.Tests.Conferencia.Regras;

/// <summary>Identidade da pendência automática ao reprocessar (docs/02 seção 3.8). Puro, sem banco.</summary>
public sealed class ReconciliadorPendenciasTests
{
    private static readonly Guid Competencia = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly DateTimeOffset Antes = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static PendenciaGerada R01(int dia, string texto = "Texto fictício.") =>
        new(RegraId.R01, null, Severidade.Pendencia, Ana, [new DateOnly(2026, 11, dia)], "Ausência de cobertura", texto,
            LinhaPlanilha: 7, GlosaSugerida: 200m);

    /// <summary>Primeira execução, gravada em <see cref="Antes"/>.</summary>
    private static List<Pendencia> Primeira(params PendenciaGerada[] geradas) =>
        ReconciliadorPendencias.Reconciliar(Competencia, [], geradas, Antes).Novas.ToList();

    [Fact]
    public void Primeira_execucao_cria_tudo_aberta()
    {
        var r = ReconciliadorPendencias.Reconciliar(Competencia, [], [R01(4), R01(5)], Agora);

        r.Novas.Count.ShouldBe(2);
        r.Novas.ShouldAllBe(p => p.Status == StatusPendencia.Aberta && p.CompetenciaId == Competencia && p.CriadaEm == Agora);
        r.Novas[0].ChaveIdentidade.ShouldBe($"R01|{Ana}|2026-11-04");
        (r.Novas[0].Titulo, r.Novas[0].SecaoOficio, r.Novas[0].GlosaSugerida, r.Novas[0].LinhaPlanilha)
            .ShouldBe(("Ausência de cobertura", 3, (decimal?)200m, (int?)7));
        (r.Contagem.Novas, r.Contagem.Mantidas, r.Contagem.ResolvidasPorReprocessamento).ShouldBe((2, 0, 0));
        r.Contagem.PorRegra.ShouldBe(new Dictionary<RegraId, int> { [RegraId.R01] = 2 });
    }

    [Fact]
    public void Chave_que_continua_mantem_status_e_interacoes_e_nao_muda_a_data()
    {
        var existentes = Primeira(R01(4));
        existentes[0].Status = StatusPendencia.Respondida;
        existentes[0].Interacoes.Add(new PendenciaInteracao { Texto = "Resposta fictícia." });

        var r = ReconciliadorPendencias.Reconciliar(Competencia, existentes, [R01(4)], Agora);

        r.Novas.ShouldBeEmpty();
        (r.Contagem.Novas, r.Contagem.Mantidas, r.Contagem.ResolvidasPorReprocessamento).ShouldBe((0, 1, 0));
        existentes[0].Status.ShouldBe(StatusPendencia.Respondida);
        existentes[0].Interacoes.Count.ShouldBe(1);
        existentes[0].AtualizadaEm.ShouldBe(Antes); // nada mudou
    }

    [Fact]
    public void Chave_que_continua_com_texto_novo_e_atualizada_sem_mudar_o_status()
    {
        var existentes = Primeira(R01(4));
        existentes[0].Status = StatusPendencia.Mantida;

        ReconciliadorPendencias.Reconciliar(Competencia, existentes, [R01(4, "Texto novo.")], Agora);

        existentes[0].Texto.ShouldBe("Texto novo.");
        existentes[0].Status.ShouldBe(StatusPendencia.Mantida);
        existentes[0].AtualizadaEm.ShouldBe(Agora);
        existentes[0].CriadaEm.ShouldBe(Antes);
    }

    [Theory]
    [InlineData(StatusPendencia.Aberta, StatusPendencia.ResolvidaPorReprocessamento, 1)]
    [InlineData(StatusPendencia.Respondida, StatusPendencia.ResolvidaPorReprocessamento, 1)]
    [InlineData(StatusPendencia.Sanada, StatusPendencia.Sanada, 0)]
    [InlineData(StatusPendencia.Mantida, StatusPendencia.Mantida, 0)]
    [InlineData(StatusPendencia.AceitaPelaFiscalizacao, StatusPendencia.AceitaPelaFiscalizacao, 0)]
    public void Chave_que_sumiu_so_resolve_aberta_e_respondida(StatusPendencia antes, StatusPendencia depois, int resolvidas)
    {
        var existentes = Primeira(R01(4));
        existentes[0].Status = antes;

        var r = ReconciliadorPendencias.Reconciliar(Competencia, existentes, [], Agora);

        existentes[0].Status.ShouldBe(depois);
        r.Contagem.ResolvidasPorReprocessamento.ShouldBe(resolvidas);
        r.Contagem.PorRegra.ShouldBeEmpty();
    }

    [Fact]
    public void Chave_resolvida_que_volta_reabre_a_mesma_linha_e_conta_como_nova()
    {
        var existentes = Primeira(R01(4));
        existentes[0].Status = StatusPendencia.ResolvidaPorReprocessamento;
        var id = existentes[0].Id;

        var r = ReconciliadorPendencias.Reconciliar(Competencia, existentes, [R01(4)], Agora);

        r.Novas.ShouldBeEmpty(); // o índice único (competência, chave) não deixa criar outra
        existentes[0].Id.ShouldBe(id);
        existentes[0].Status.ShouldBe(StatusPendencia.Aberta);
        existentes[0].AtualizadaEm.ShouldBe(Agora);
        (r.Contagem.Novas, r.Contagem.Mantidas).ShouldBe((1, 0));
    }

    [Fact]
    public void Pendencia_manual_nunca_e_tocada()
    {
        var manual = new Pendencia
        {
            CompetenciaId = Competencia, Regra = RegraId.Manual, Status = StatusPendencia.Aberta, Texto = "Manual fictícia.",
            ChaveIdentidade = null, AtualizadaEm = Antes,
        };

        var r = ReconciliadorPendencias.Reconciliar(Competencia, [manual], [R01(4)], Agora);

        manual.Status.ShouldBe(StatusPendencia.Aberta);
        manual.AtualizadaEm.ShouldBe(Antes);
        r.Contagem.ResolvidasPorReprocessamento.ShouldBe(0);
        r.Novas.ShouldHaveSingleItem().Regra.ShouldBe(RegraId.R01);
    }

    [Fact]
    public void Mistura_de_nova_mantida_e_resolvida()
    {
        var existentes = Primeira(R01(4), R01(5));

        var r = ReconciliadorPendencias.Reconciliar(Competencia, existentes, [R01(5), R01(6)], Agora);

        (r.Contagem.Novas, r.Contagem.Mantidas, r.Contagem.ResolvidasPorReprocessamento).ShouldBe((1, 1, 1));
        r.Novas.ShouldHaveSingleItem().Datas.ToArray().ShouldBe(new[] { new DateOnly(2026, 11, 6) });
        existentes.Single(p => p.Datas[0].Day == 4).Status.ShouldBe(StatusPendencia.ResolvidaPorReprocessamento);
        existentes.Single(p => p.Datas[0].Day == 5).Status.ShouldBe(StatusPendencia.Aberta);
    }
}
