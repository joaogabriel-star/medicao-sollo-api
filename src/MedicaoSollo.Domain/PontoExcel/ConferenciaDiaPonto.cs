using MedicaoSollo.Domain.Ausencias;

namespace MedicaoSollo.Domain.PontoExcel;

/// <summary>docs/04 4-E (M3-b): o que a conferência conclui do dia, cruzando o ponto com os registros da preposta.</summary>
public enum ResultadoConferencia
{
    SemOcorrencia,
    FaltaSemRegistro,
    Justificada,
    RegistroSemOcorrenciaNoPonto,
    OcorrenciaSemRegistro,
}

/// <summary>docs/04 4-E: a decisão da fiscalização sobre o dia. <c>Pendente</c> = sem decisão ou decisão reaberta.</summary>
public enum StatusConferencia
{
    Pendente,
    Confirmado,
    Devolvido,
}

/// <summary>O dia do ponto, como gravado na importação (situação e tipo da ocorrência).</summary>
public sealed record PontoDiaConferencia(SituacaoDiaPonto Situacao, TipoTraducaoPonto? OcorrenciaTipo);

/// <summary>
/// Um registro de ausência que cobre o dia (de <c>dataInicio</c> a <c>dataFim</c>, inclusive). <see cref="Dispensa"/> = há
/// e-mail de dispensa de cobertura; <see cref="PontoCoberturaPendente"/> = houve cobertura sem o ponto de quem cobriu.
/// </summary>
public sealed record RegistroDiaConferencia(
    Guid Id,
    TipoDocumentoAusencia TipoDocumento,
    decimal Fracao,
    StatusRegistroAusencia Status,
    bool Cobertura,
    bool Dispensa,
    bool PontoCoberturaPendente);

public sealed record GlosaDia(bool Gera, string? Motivo)
{
    public static readonly GlosaDia Nenhuma = new(false, null);
}

public sealed record AvaliacaoDiaConferencia(ResultadoConferencia Resultado, GlosaDia Glosa);

/// <summary>
/// docs/04 4-E e Q42 (regra pura). O <c>resultado</c> compara o que o ponto mostra com a existência de registro; a
/// <c>glosa</c> segue os registros (tipo, fração e cobertura), salvo nos dias de descanso e abono.
/// <list type="bullet">
/// <item>Ponto de <b>falta</b>: <c>SemBatida</c> ou ocorrência <c>Falta</c>.</item>
/// <item>Ponto de <b>justificativa</b>: ocorrência <c>Atestado</c>, <c>Comparecimento</c> ou <c>Abono</c>.</item>
/// <item>Ponto de <b>descanso</b>: situação <c>Folga</c> ou ocorrência <c>Folga</c>, <c>Feriado</c> ou <c>Compensacao</c>.</item>
/// </list>
/// Sem registro: falta → <c>FaltaSemRegistro</c>; justificativa → <c>OcorrenciaSemRegistro</c>; o resto →
/// <c>SemOcorrencia</c>. Com registro: falta, justificativa ou descanso → <c>Justificada</c> (o descanso, decisão provisória
/// da M3-b: um atestado de vários dias cobre o fim de semana); o resto (trabalhado, batida incompleta, futuro, sem jornada,
/// não reconhecida, <c>Outro</c> ou sem o dia no ponto) → <c>RegistroSemOcorrenciaNoPonto</c>.
/// </summary>
public static class ConferenciaDiaPonto
{
    public const string MotivoFaltaSemJustificativa = "FALTA_SEM_JUSTIFICATIVA";
    public const string MotivoAtestadoMedico = "ATESTADO_MEDICO";
    public const string MotivoDoisComparecimentos = "DOIS_COMPARECIMENTOS";

    /// <summary>Os motivos de glosa, na ordem do relatório.</summary>
    public static readonly IReadOnlyList<string> Motivos = [MotivoFaltaSemJustificativa, MotivoAtestadoMedico, MotivoDoisComparecimentos];

    public static AvaliacaoDiaConferencia Avaliar(PontoDiaConferencia? ponto, IReadOnlyList<RegistroDiaConferencia> registros)
    {
        var resultado = Resultado(ponto, registros.Count > 0);
        return new AvaliacaoDiaConferencia(resultado, Glosa(ponto, registros, resultado));
    }

    public static ResultadoConferencia Resultado(PontoDiaConferencia? ponto, bool temRegistro)
    {
        var falta = MostraFalta(ponto);
        var justificativa = MostraJustificativa(ponto);
        if (!temRegistro)
        {
            return falta ? ResultadoConferencia.FaltaSemRegistro
                : justificativa ? ResultadoConferencia.OcorrenciaSemRegistro
                : ResultadoConferencia.SemOcorrencia;
        }

        return falta || justificativa || MostraDescanso(ponto)
            ? ResultadoConferencia.Justificada
            : ResultadoConferencia.RegistroSemOcorrenciaNoPonto;
    }

    /// <summary>
    /// Q42: falta sem registro glosa; com registro, glosam o atestado médico sem cobertura e dois comparecimentos (ou
    /// declarações) de meio período sem cobertura no mesmo dia. A dispensa de cobertura é "sem cobertura": glosa. Cobertura
    /// sem o ponto de quem cobriu não glosa (fica só a marca <c>pontoCoberturaPendente</c> no registro). Folga, feriado,
    /// compensação e abono no ponto nunca glosam. Ocorrência no ponto sem registro não glosa (falta o registro para saber
    /// da cobertura).
    /// </summary>
    public static GlosaDia Glosa(PontoDiaConferencia? ponto, IReadOnlyList<RegistroDiaConferencia> registros, ResultadoConferencia resultado)
    {
        if (resultado == ResultadoConferencia.FaltaSemRegistro)
        {
            return new GlosaDia(true, MotivoFaltaSemJustificativa);
        }

        if (registros.Count == 0 || MostraDescanso(ponto) || ponto is { OcorrenciaTipo: TipoTraducaoPonto.Abono })
        {
            return GlosaDia.Nenhuma;
        }

        var semCobertura = registros.Where(r => !r.Cobertura).ToList();
        if (semCobertura.Any(r => r.TipoDocumento == TipoDocumentoAusencia.AtestadoMedico))
        {
            return new GlosaDia(true, MotivoAtestadoMedico);
        }

        var meiosComparecimentos = semCobertura.Count(r =>
            (r.TipoDocumento is TipoDocumentoAusencia.Comparecimento or TipoDocumentoAusencia.Declaracao) && r.Fracao == 0.5m);
        return meiosComparecimentos >= 2 ? new GlosaDia(true, MotivoDoisComparecimentos) : GlosaDia.Nenhuma;
    }

    /// <summary>
    /// 4-E: reimportar mantém a decisão (chave colaborador + data), mas ela volta a <c>Pendente</c> se o <c>resultado</c>
    /// mudou desde que foi tomada. Sem decisão gravada = null.
    /// </summary>
    public static StatusConferencia? StatusDecisao(StatusConferencia? gravado, ResultadoConferencia? resultadoNaDecisao, ResultadoConferencia atual) =>
        gravado is null ? null : resultadoNaDecisao == atual ? gravado : StatusConferencia.Pendente;

    private static bool MostraFalta(PontoDiaConferencia? ponto) =>
        ponto is { Situacao: SituacaoDiaPonto.SemBatida }
        or { Situacao: SituacaoDiaPonto.Ocorrencia, OcorrenciaTipo: TipoTraducaoPonto.Falta };

    private static bool MostraJustificativa(PontoDiaConferencia? ponto) =>
        ponto is { Situacao: SituacaoDiaPonto.Ocorrencia, OcorrenciaTipo: TipoTraducaoPonto.Atestado or TipoTraducaoPonto.Comparecimento or TipoTraducaoPonto.Abono };

    private static bool MostraDescanso(PontoDiaConferencia? ponto) =>
        ponto is { Situacao: SituacaoDiaPonto.Folga }
        or { Situacao: SituacaoDiaPonto.Ocorrencia, OcorrenciaTipo: TipoTraducaoPonto.Folga or TipoTraducaoPonto.Feriado or TipoTraducaoPonto.Compensacao };
}
