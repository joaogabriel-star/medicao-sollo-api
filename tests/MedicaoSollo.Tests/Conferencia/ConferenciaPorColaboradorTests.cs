using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>docs/04 4-H: a faixa da conferência por colaborador (regra pura). Datas fictícias de março de 2084.</summary>
public sealed class ConferenciaPorColaboradorTests
{
    private static readonly Guid Contrato = Guid.NewGuid();

    private static DateOnly D(int dia) => new(2084, 3, dia);

    private static DiaPontoFaixa Ponto(Guid colaborador, int dia, SituacaoDiaPonto situacao, int? saldo = null, TipoTraducaoPonto? tipo = null) =>
        new(Contrato, colaborador, D(dia), situacao, tipo, saldo);

    private static DiaConferencia Dia(
        Guid colaborador, int dia, PontoDiaConferencia? ponto, IReadOnlyList<RegistroDiaConferencia> registros, StatusConferencia? status = null)
    {
        var diaPonto = ponto is null ? null : new DiaPontoConferencia(Contrato, colaborador, D(dia), ponto.Situacao, ponto.OcorrenciaTipo, null);
        return new DiaConferencia(Contrato, colaborador, D(dia), diaPonto, registros, ConferenciaDiaPonto.Avaliar(ponto, registros), null, status);
    }

    private static RegistroDiaConferencia Registro(bool cobertura = false) =>
        new(Guid.NewGuid(), TipoDocumentoAusencia.AtestadoMedico, 1m, StatusRegistroAusencia.Confirmado, cobertura, false, false);

    private static readonly PontoDiaConferencia SemBatida = new(SituacaoDiaPonto.SemBatida, null);

    [Fact]
    public void Junta_os_dias_do_ponto_com_os_da_conferencia_por_data()
    {
        var c = Guid.NewGuid();
        var ponto = new[]
        {
            Ponto(c, 3, SituacaoDiaPonto.SemBatida),
            Ponto(c, 2, SituacaoDiaPonto.Trabalhado, saldo: -10),
            Ponto(c, 1, SituacaoDiaPonto.Folga),
        };
        var conferencia = new ConferenciaMes(false, [Dia(c, 3, SemBatida, [])]);

        var item = ConferenciaPorColaborador.Montar(ponto, conferencia).Single();

        item.Dias.Select(d => d.Data).ShouldBe([D(1), D(2), D(3)]);
        item.Dias[0].ShouldBe(new DiaFaixa(D(1), SituacaoDiaPonto.Folga, ResultadoConferencia.SemOcorrencia, null, null, false));
        item.Dias[2].Resultado.ShouldBe(ResultadoConferencia.FaltaSemRegistro);
        item.Dias[2].Decisao.ShouldBe(StatusConferencia.Pendente); // sem decisão = pendente
    }

    [Fact]
    public void Dia_so_com_registro_entra_sem_situacao_e_com_a_cobertura()
    {
        var c = Guid.NewGuid();
        var conferencia = new ConferenciaMes(false, [Dia(c, 5, null, [Registro(cobertura: true)], StatusConferencia.Confirmado)]);

        var item = ConferenciaPorColaborador.Montar([], conferencia).Single();

        var dia = item.Dias.Single();
        (dia.Situacao, dia.Resultado, dia.Decisao, dia.Cobertura)
            .ShouldBe(((SituacaoDiaPonto?)null, ResultadoConferencia.RegistroSemOcorrenciaNoPonto, (StatusConferencia?)StatusConferencia.Confirmado, true));
    }

    [Fact]
    public void Contagens_e_saldo_do_mes()
    {
        var c = Guid.NewGuid();
        var atestado = new PontoDiaConferencia(SituacaoDiaPonto.Ocorrencia, TipoTraducaoPonto.Atestado);
        var ponto = new[]
        {
            Ponto(c, 1, SituacaoDiaPonto.Trabalhado, saldo: 30),
            Ponto(c, 2, SituacaoDiaPonto.Trabalhado, saldo: -45),
            Ponto(c, 3, SituacaoDiaPonto.SemBatida),
            Ponto(c, 4, SituacaoDiaPonto.SemBatida),
            Ponto(c, 5, SituacaoDiaPonto.Ocorrencia, tipo: TipoTraducaoPonto.Atestado),
        };
        var conferencia = new ConferenciaMes(false,
        [
            Dia(c, 3, SemBatida, [], StatusConferencia.Confirmado),
            Dia(c, 4, SemBatida, [], StatusConferencia.Devolvido),
            Dia(c, 5, atestado, [Registro()]),
        ]);

        var item = ConferenciaPorColaborador.Montar(ponto, conferencia).Single();

        // 2 trabalhados; 2 faltas sem registro (as duas glosam); 1 justificada (atestado sem cobertura também glosa);
        // pendente = só o dia 5 (sem decisão); devolvido = o dia 4.
        item.Contagens.ShouldBe(new ContagensFaixa(Trabalhados: 2, Faltas: 2, Justificados: 1, Glosas: 3, Pendentes: 1, Devolvidos: 1));
        item.SaldoMinutos.ShouldBe(-15);
    }

    [Fact]
    public void Um_item_por_colaborador_e_filtro_de_pendentes()
    {
        var comPendente = Guid.NewGuid();
        var semPendente = Guid.NewGuid();
        var soPonto = Guid.NewGuid();
        var conferencia = new ConferenciaMes(false,
        [
            Dia(comPendente, 3, SemBatida, []),
            Dia(semPendente, 3, SemBatida, [], StatusConferencia.Confirmado),
        ]);
        var ponto = new[] { Ponto(soPonto, 1, SituacaoDiaPonto.Trabalhado) };

        var itens = ConferenciaPorColaborador.Montar(ponto, conferencia);

        itens.Select(i => i.ColaboradorId).ShouldBe([soPonto, comPendente, semPendente], ignoreOrder: true);
        ConferenciaPorColaborador.Filtrar(itens, true).Select(i => i.ColaboradorId).ShouldBe([comPendente]);
        ConferenciaPorColaborador.Filtrar(itens, false).Select(i => i.ColaboradorId).ShouldBe([soPonto, semPendente], ignoreOrder: true);
        ConferenciaPorColaborador.Filtrar(itens, null).Count().ShouldBe(3);
    }
}
