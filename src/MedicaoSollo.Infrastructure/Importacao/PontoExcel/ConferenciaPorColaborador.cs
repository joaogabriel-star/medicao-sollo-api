using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>Um dia do ponto só com o que a faixa precisa (sem textos e sem batidas).</summary>
public sealed record DiaPontoFaixa(
    Guid ContratoId, Guid ColaboradorId, DateOnly Data, SituacaoDiaPonto Situacao, TipoTraducaoPonto? OcorrenciaTipo, int? SaldoMinutos);

/// <summary>
/// Um dia da faixa. <see cref="Situacao"/> null = sem o dia no ponto (só registro). <see cref="Resultado"/>
/// <c>SemOcorrencia</c> = o dia não está na conferência; aí <see cref="Decisao"/> é null. Na conferência, a decisão é
/// <c>Pendente</c> sem decisão (ou com a decisão reaberta). <see cref="Cobertura"/> = algum registro do dia teve cobertura.
/// </summary>
public sealed record DiaFaixa(
    DateOnly Data,
    SituacaoDiaPonto? Situacao,
    ResultadoConferencia Resultado,
    StatusConferencia? Decisao,
    TipoTraducaoPonto? OcorrenciaTipo,
    bool Cobertura);

/// <summary>
/// <see cref="Trabalhados"/> = dias <c>Trabalhado</c> do ponto (como no <c>GET /ponto/resumo</c>); <see cref="Faltas"/> =
/// <c>FaltaSemRegistro</c>; <see cref="Justificados"/> = <c>Justificada</c>; <see cref="Glosas"/> = dias que geram glosa;
/// <see cref="Pendentes"/> e <see cref="Devolvidos"/> = dias da conferência por decisão.
/// </summary>
public sealed record ContagensFaixa(int Trabalhados, int Faltas, int Justificados, int Glosas, int Pendentes, int Devolvidos);

/// <summary>A conferência de um colaborador no mês. <see cref="SaldoMinutos"/> = soma da coluna Saldo do ponto (vazio = 0).</summary>
public sealed record ConferenciaColaborador(Guid ColaboradorId, ContagensFaixa Contagens, int SaldoMinutos, IReadOnlyList<DiaFaixa> Dias);

/// <summary>
/// docs/04 4-H: a conferência do ponto por colaborador, no estilo da Folha de Ponto do Tirvu (cartão com a faixa de dias,
/// contagens e saldo). Regra pura: junta os dias do ponto (todos) com os dias da conferência (<see cref="ConsultaConferencia"/>).
/// Entra quem tem algum dia no ponto ou na conferência; os dias de cada um vão por data.
/// </summary>
public static class ConferenciaPorColaborador
{
    public static IReadOnlyList<ConferenciaColaborador> Montar(IReadOnlyList<DiaPontoFaixa> diasPonto, ConferenciaMes conferencia)
    {
        var pontoPorColaborador = diasPonto.ToLookup(d => d.ColaboradorId);
        var conferenciaPorColaborador = conferencia.Dias.ToLookup(d => d.ColaboradorId);
        var ids = diasPonto.Select(d => d.ColaboradorId).Concat(conferencia.Dias.Select(d => d.ColaboradorId)).Distinct();

        var resultado = new List<ConferenciaColaborador>();
        foreach (var id in ids)
        {
            var ponto = pontoPorColaborador[id].GroupBy(d => d.Data).ToDictionary(g => g.Key, g => g.First());
            var dias = conferenciaPorColaborador[id].ToDictionary(d => d.Data);
            var faixa = ponto.Keys.Union(dias.Keys)
                .Order()
                .Select(data =>
                {
                    var diaPonto = ponto.GetValueOrDefault(data);
                    var dia = dias.GetValueOrDefault(data);
                    return dia is null
                        ? new DiaFaixa(data, diaPonto?.Situacao, ResultadoConferencia.SemOcorrencia, null, diaPonto?.OcorrenciaTipo, false)
                        : new DiaFaixa(
                            data,
                            diaPonto?.Situacao,
                            dia.Avaliacao.Resultado,
                            dia.StatusDecisao ?? StatusConferencia.Pendente,
                            diaPonto?.OcorrenciaTipo,
                            dia.Registros.Any(r => r.Cobertura));
                })
                .ToList();

            var doMes = conferenciaPorColaborador[id].ToList();
            var contagens = new ContagensFaixa(
                ponto.Values.Count(d => d.Situacao == SituacaoDiaPonto.Trabalhado),
                doMes.Count(d => d.Avaliacao.Resultado == ResultadoConferencia.FaltaSemRegistro),
                doMes.Count(d => d.Avaliacao.Resultado == ResultadoConferencia.Justificada),
                doMes.Count(d => d.Avaliacao.Glosa.Gera),
                doMes.Count(d => d.Pendente),
                doMes.Count(d => d.StatusDecisao == StatusConferencia.Devolvido));
            resultado.Add(new ConferenciaColaborador(id, contagens, ponto.Values.Sum(d => d.SaldoMinutos ?? 0), faixa));
        }

        return resultado;
    }

    /// <summary>
    /// O filtro <c>?pendentes=</c>: <c>true</c> = só quem tem dia sem decisão; <c>false</c> = só quem não tem; null = todos.
    /// </summary>
    public static IEnumerable<ConferenciaColaborador> Filtrar(IEnumerable<ConferenciaColaborador> itens, bool? pendentes) =>
        pendentes is { } p ? itens.Where(i => (i.Contagens.Pendentes > 0) == p) : itens;
}
