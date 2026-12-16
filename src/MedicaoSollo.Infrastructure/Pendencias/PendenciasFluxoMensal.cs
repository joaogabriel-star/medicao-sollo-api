using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Medicao;

namespace MedicaoSollo.Infrastructure.Pendencias;

/// <summary>Um registro de ausência não excluído que cruza o mês, com o que as pendências por registro precisam.</summary>
public sealed record RegistroPendenciaMes(
    Guid Id,
    Guid ColaboradorId,
    DateOnly DataInicio,
    DateOnly DataFim,
    StatusRegistroAusencia Status,
    bool Cobertura,
    bool PontoCobertura);

/// <summary>
/// docs/04 4-G, Pendências (T07) do fluxo novo. Regra pura: parte da conferência do mês (4-E) e dos registros de
/// ausência e devolve as pendências que a fiscalização leva ao ofício. A identidade (chave) é a da docs/02 seção 3.8:
/// competência + regra + colaborador + datas.
/// <list type="table">
/// <item><term>Por dia</term><description><see cref="RegraId.OcorrenciaSemRegistro"/> (resultado do dia, qualquer
/// decisão: a Sollo precisa mandar o documento); as glosas <see cref="RegraId.FaltaSemJustificativa"/>,
/// <see cref="RegraId.AtestadoMedico"/> e <see cref="RegraId.DoisComparecimentos"/> só no dia <c>Confirmado</c> (dia
/// pendente ainda está em conferência; devolvido voltou à preposta); <see cref="RegraId.AnotacaoConferencia"/> quando a
/// decisão válida (Confirmado ou Devolvido) tem <c>paraOficio</c> e anotação, na seção da origem do dia (sem origem, 2).
/// </description></item>
/// <item><term>Por registro</term><description><see cref="RegraId.RegistroDevolvido"/> (status <c>Devolvido</c>) e
/// <see cref="RegraId.PontoCoberturaPendente"/> (cobertura sem o ponto de quem cobriu), com as datas do período dentro
/// do mês.</description></item>
/// </list>
/// Textos sem nome, CPF ou matrícula (só datas), no tom do Ofício 33 (<see cref="TextosPendenciaMes"/>).
/// </summary>
public static class PendenciasFluxoMensal
{
    /// <param name="valorPosto">E (valor do posto do cargo) por colaborador, para a glosa sugerida; sem valor = null.</param>
    public static IReadOnlyList<PendenciaGerada> Gerar(
        MesCompetencia mes,
        ConferenciaMes conferencia,
        IReadOnlyList<RegistroPendenciaMes> registros,
        IReadOnlyDictionary<Guid, decimal> valorPosto)
    {
        var geradas = new List<PendenciaGerada>();
        foreach (var dia in conferencia.Dias.OrderBy(d => d.ColaboradorId).ThenBy(d => d.Data))
        {
            var origem = Origem(dia);
            if (origem is { } regra)
            {
                geradas.Add(new PendenciaGerada(
                    regra, null, Severidade.Pendencia, dia.ColaboradorId, [dia.Data],
                    TextosPendenciaMes.Titulo(regra), TextosPendenciaMes.Texto(regra, [dia.Data]),
                    GlosaSugerida: GlosaSugerida(regra, dia, mes, valorPosto)));
            }

            if (Anotacao(dia) is { } anotacao)
            {
                geradas.Add(new PendenciaGerada(
                    RegraId.AnotacaoConferencia, null, Severidade.Pendencia, dia.ColaboradorId, [dia.Data],
                    TextosPendenciaMes.Titulo(RegraId.AnotacaoConferencia),
                    TextosPendenciaMes.TextoAnotacao(dia.Data, anotacao),
                    SecaoDefinida: origem is { } r ? CatalogoRegras.SecaoOficio(r) : 2));
            }
        }

        foreach (var registro in registros.OrderBy(r => r.ColaboradorId).ThenBy(r => r.DataInicio).ThenBy(r => r.Id))
        {
            var datas = DatasNoMes(registro, mes);
            if (datas.Count == 0)
            {
                continue;
            }

            if (registro.Status == StatusRegistroAusencia.Devolvido)
            {
                geradas.Add(PorRegistro(RegraId.RegistroDevolvido, registro, datas));
            }

            if (registro.Cobertura && !registro.PontoCobertura)
            {
                geradas.Add(PorRegistro(RegraId.PontoCoberturaPendente, registro, datas));
            }
        }

        return geradas;
    }

    /// <summary>A origem do dia (no máximo uma): ocorrência sem registro, ou a glosa do dia confirmado.</summary>
    public static RegraId? Origem(DiaConferencia dia)
    {
        if (dia.Avaliacao.Resultado == ResultadoConferencia.OcorrenciaSemRegistro)
        {
            return RegraId.OcorrenciaSemRegistro;
        }

        if (!dia.Avaliacao.Glosa.Gera || dia.StatusDecisao != StatusConferencia.Confirmado)
        {
            return null;
        }

        return dia.Avaliacao.Glosa.Motivo switch
        {
            ConferenciaDiaPonto.MotivoFaltaSemJustificativa => RegraId.FaltaSemJustificativa,
            ConferenciaDiaPonto.MotivoAtestadoMedico => RegraId.AtestadoMedico,
            ConferenciaDiaPonto.MotivoDoisComparecimentos => RegraId.DoisComparecimentos,
            _ => null,
        };
    }

    private static string? Anotacao(DiaConferencia dia) =>
        dia.Decisao is { ParaOficio: true, Anotacao: { Length: > 0 } texto }
        && dia.StatusDecisao is StatusConferencia.Confirmado or StatusConferencia.Devolvido
            ? texto
            : null;

    /// <summary>E × (falta − cobertura do dia) / D, a 2 casas; só nas glosas e com o valor do cargo.</summary>
    private static decimal? GlosaSugerida(RegraId regra, DiaConferencia dia, MesCompetencia mes, IReadOnlyDictionary<Guid, decimal> valorPosto)
    {
        if (regra is not (RegraId.FaltaSemJustificativa or RegraId.AtestadoMedico or RegraId.DoisComparecimentos)
            || !valorPosto.TryGetValue(dia.ColaboradorId, out var e))
        {
            return null;
        }

        var contribuicao = CalculoMedicaoMes.Contribuicao(dia);
        return CalculadoraMedicao.Arredondar((contribuicao.Falta - contribuicao.Cobertura) * e / mes.DiasNoMes);
    }

    private static PendenciaGerada PorRegistro(RegraId regra, RegistroPendenciaMes registro, IReadOnlyList<DateOnly> datas) =>
        new(regra, null, Severidade.Pendencia, registro.ColaboradorId, datas, TextosPendenciaMes.Titulo(regra), TextosPendenciaMes.Texto(regra, datas));

    private static List<DateOnly> DatasNoMes(RegistroPendenciaMes registro, MesCompetencia mes)
    {
        var de = registro.DataInicio < mes.PrimeiroDia ? mes.PrimeiroDia : registro.DataInicio;
        var ate = registro.DataFim > mes.UltimoDia ? mes.UltimoDia : registro.DataFim;
        var datas = new List<DateOnly>();
        for (var data = de; data <= ate; data = data.AddDays(1))
        {
            datas.Add(data);
        }

        return datas;
    }
}

/// <summary>
/// Títulos e textos padrão das pendências do fluxo novo, no tom do Ofício 33: diretos, sem nome, CPF ou matrícula (o
/// colaborador vai à parte, no item do ofício). Datas em dd/MM/yyyy. O ofício junta os dias do mesmo colaborador e da
/// mesma origem num item só e refaz o texto com a lista (<see cref="Texto"/> aceita várias datas).
/// </summary>
public static class TextosPendenciaMes
{
    public static string Titulo(RegraId regra) => regra switch
    {
        RegraId.OcorrenciaSemRegistro => "Ocorrência no ponto sem registro de ausência",
        RegraId.RegistroDevolvido => "Registro de ausência devolvido sem correção",
        RegraId.PontoCoberturaPendente => "Ponto da cobertura não apresentado",
        RegraId.FaltaSemJustificativa => "Falta sem justificativa",
        RegraId.AtestadoMedico => "Atestado médico sem cobertura do posto",
        RegraId.DoisComparecimentos => "Dois comparecimentos no mesmo dia",
        RegraId.AnotacaoConferencia => "Anotação da fiscalização",
        _ => throw new ArgumentOutOfRangeException(nameof(regra), regra, "Regra fora do fluxo novo."),
    };

    /// <param name="datas">Os dias (por dia) ou o período do registro dentro do mês (por registro).</param>
    public static string Texto(RegraId regra, IReadOnlyList<DateOnly> datas)
    {
        var ordenadas = datas.Distinct().Order().ToList();
        return regra switch
        {
            RegraId.OcorrenciaSemRegistro =>
                $"O ponto registra ocorrência {Dias(ordenadas)} sem o registro de ausência correspondente e sem o documento " +
                "comprobatório. Solicita-se o envio do documento ou a justificativa.",
            RegraId.FaltaSemJustificativa =>
                $"Ausência {Dias(ordenadas)} sem justificativa e sem cobertura do posto. A glosa correspondente será aplicada na medição.",
            RegraId.AtestadoMedico =>
                $"Ausência {Dias(ordenadas)} justificada por atestado médico, sem cobertura do posto. A glosa correspondente " +
                "será aplicada na medição.",
            RegraId.DoisComparecimentos =>
                $"Dois comparecimentos (ou declarações) de meio período {Dias(ordenadas)}, sem cobertura do posto, somando um dia " +
                "de ausência. A glosa correspondente será aplicada na medição.",
            RegraId.RegistroDevolvido =>
                $"O registro de ausência {Periodo(ordenadas)} foi devolvido para correção e ainda não foi corrigido. " +
                "Solicita-se a correção, com o documento comprobatório.",
            RegraId.PontoCoberturaPendente =>
                $"A ausência {Periodo(ordenadas)} foi coberta, mas a folha de ponto de quem realizou a cobertura não foi " +
                "apresentada. Solicita-se o envio do ponto do substituto.",
            _ => throw new ArgumentOutOfRangeException(nameof(regra), regra, "Use TextoAnotacao para a anotação; a manual traz o próprio texto."),
        };
    }

    /// <summary>A anotação vai como a fiscalização escreveu (ela marcou "para o ofício"), com a data do dia.</summary>
    public static string TextoAnotacao(DateOnly data, string anotacao) => $"Em {TextoPendencia.Data(data)}: {anotacao.Trim()}";

    /// <summary>"em 03/11/2026" ou "nos dias 03/11/2026 e 05/11/2026".</summary>
    private static string Dias(IReadOnlyList<DateOnly> datas) =>
        datas.Count == 1 ? $"em {TextoPendencia.Data(datas[0])}" : $"nos dias {TextoPendencia.Lista(datas)}";

    /// <summary>"de 03/11/2026" (um dia) ou "de 03/11/2026 a 07/11/2026".</summary>
    private static string Periodo(IReadOnlyList<DateOnly> datas) =>
        datas.Count == 1
            ? $"de {TextoPendencia.Data(datas[0])}"
            : $"de {TextoPendencia.Data(datas[0])} a {TextoPendencia.Data(datas[^1])}";
}
