using System.Data;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>O dia do ponto como a conferência precisa (sem as batidas).</summary>
public sealed record DiaPontoConferencia(
    Guid ContratoId, Guid ColaboradorId, DateOnly Data, SituacaoDiaPonto Situacao, TipoTraducaoPonto? OcorrenciaTipo, string? Observacao);

/// <summary>Um registro de ausência não excluído, com o que a conferência precisa dos arquivos dele.</summary>
public sealed record RegistroConferencia(
    Guid Id,
    Guid ContratoId,
    Guid ColaboradorId,
    DateOnly DataInicio,
    DateOnly DataFim,
    TipoDocumentoAusencia TipoDocumento,
    decimal Fracao,
    StatusRegistroAusencia Status,
    bool Cobertura,
    bool Dispensa,
    bool PontoCobertura)
{
    public RegistroDiaConferencia DoDia() => new(
        Id, TipoDocumento, Fracao == 0.5m ? 0.5m : 1m, Status, Cobertura, Dispensa && !Cobertura, Cobertura && !PontoCobertura);
}

/// <summary>Um dia da conferência (resultado diferente de <c>SemOcorrencia</c>).</summary>
public sealed record DiaConferencia(
    Guid ContratoId,
    Guid ColaboradorId,
    DateOnly Data,
    DiaPontoConferencia? Ponto,
    IReadOnlyList<RegistroDiaConferencia> Registros,
    AvaliacaoDiaConferencia Avaliacao,
    DecisaoConferencia? Decisao,
    StatusConferencia? StatusDecisao)
{
    /// <summary>4-E: <c>pendentes=true</c> = sem decisão (ou decisão reaberta).</summary>
    public bool Pendente => StatusDecisao is null or StatusConferencia.Pendente;
}

/// <summary>A conferência do mês. <see cref="SemPonto"/>: nenhum dia do ponto importado no mês (não há conferência).</summary>
public sealed record ConferenciaMes(bool SemPonto, IReadOnlyList<DiaConferencia> Dias);

/// <summary>Contagens do <c>GET /conferencia/resumo</c> e do comando <c>verificar-conferencia</c>.</summary>
public sealed record ResumoConferencia(
    int TotalDias,
    IReadOnlyDictionary<ResultadoConferencia, int> PorResultado,
    int Pendentes,
    int Confirmados,
    int Devolvidos,
    int Glosas,
    IReadOnlyDictionary<string, int> GlosasPorMotivo,
    bool SemPonto);

/// <summary>
/// docs/04 4-E (M3-b): monta a conferência do mês. Lê do banco só o necessário (dias do ponto sem batidas, registros
/// que cruzam o mês com os indicadores dos arquivos, decisões do mês) e cruza em memória com
/// <see cref="ConferenciaDiaPonto"/>. Usada pelas rotas e pelo comando <c>verificar-conferencia</c>.
/// </summary>
public static class ConsultaConferencia
{
    /// <summary>Os resultados que aparecem na conferência (todos menos <c>SemOcorrencia</c>), na ordem do contrato.</summary>
    public static readonly IReadOnlyList<ResultadoConferencia> ResultadosListados =
    [
        ResultadoConferencia.FaltaSemRegistro,
        ResultadoConferencia.Justificada,
        ResultadoConferencia.RegistroSemOcorrenciaNoPonto,
        ResultadoConferencia.OcorrenciaSemRegistro,
    ];

    public static async Task<ConferenciaMes> CarregarAsync(
        MedicaoSolloDbContext db, IReadOnlyCollection<Guid> contratoIds, MesCompetencia mes, Guid? colaboradorId, CancellationToken ct)
    {
        var contratos = contratoIds.ToList();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
        var temPonto = await db.DiasPontoExcel.AsNoTracking()
            .AnyAsync(d => contratos.Contains(d.ContratoId) && d.Data >= inicio && d.Data <= fim, ct);
        if (!temPonto)
        {
            return new ConferenciaMes(true, []);
        }

        var diasConsulta = db.DiasPontoExcel.AsNoTracking()
            .Where(d => contratos.Contains(d.ContratoId) && d.Data >= inicio && d.Data <= fim);
        var registrosConsulta = db.RegistrosAusencia.AsNoTracking()
            .Where(r => contratos.Contains(r.ContratoId) && !r.Excluido && r.DataInicio <= fim && r.DataFim >= inicio);
        var decisoesConsulta = db.DecisoesConferencia.AsNoTracking()
            .Where(d => contratos.Contains(d.ContratoId) && d.Data >= inicio && d.Data <= fim);
        if (colaboradorId is { } id)
        {
            diasConsulta = diasConsulta.Where(d => d.ColaboradorId == id);
            registrosConsulta = registrosConsulta.Where(r => r.ColaboradorId == id);
            decisoesConsulta = decisoesConsulta.Where(d => d.ColaboradorId == id);
        }

        var dias = await diasConsulta
            .Select(d => new DiaPontoConferencia(d.ContratoId, d.ColaboradorId, d.Data, d.Situacao, d.OcorrenciaTipo, d.Observacao))
            .ToListAsync(ct);
        var registros = await registrosConsulta
            .Select(r => new RegistroConferencia(
                r.Id, r.ContratoId, r.ColaboradorId, r.DataInicio, r.DataFim, r.TipoDocumento, r.Fracao, r.Status, r.HouveCobertura,
                db.ArquivosImportados.Any(a => a.RegistroAusenciaId == r.Id && !a.Excluido && a.TipoAnexo == TipoAnexo.EmailDispensa),
                db.ArquivosImportados.Any(a => a.RegistroAusenciaId == r.Id && !a.Excluido && a.PontoCobertura)))
            .ToListAsync(ct);
        var decisoes = await decisoesConsulta.ToListAsync(ct);
        return Montar(mes, dias, registros, decisoes);
    }

    /// <summary>
    /// A parte pura: um dia por (colaborador, data) com dia do ponto ou registro, avaliado; ficam os de resultado diferente
    /// de <c>SemOcorrencia</c>, por colaborador e data. O registro cobre cada dia de <c>dataInicio</c> a <c>dataFim</c>
    /// dentro do mês.
    /// </summary>
    public static ConferenciaMes Montar(
        MesCompetencia mes,
        IReadOnlyList<DiaPontoConferencia> dias,
        IReadOnlyList<RegistroConferencia> registros,
        IReadOnlyList<DecisaoConferencia> decisoes)
    {
        if (dias.Count == 0)
        {
            return new ConferenciaMes(true, []);
        }

        var pontoPorDia = new Dictionary<(Guid, DateOnly), DiaPontoConferencia>(dias.Count);
        foreach (var dia in dias)
        {
            pontoPorDia[(dia.ColaboradorId, dia.Data)] = dia;
        }

        var registrosPorDia = new Dictionary<(Guid, DateOnly), List<RegistroConferencia>>();
        foreach (var registro in registros.OrderBy(r => r.DataInicio).ThenBy(r => r.Id))
        {
            var de = registro.DataInicio < mes.PrimeiroDia ? mes.PrimeiroDia : registro.DataInicio;
            var ate = registro.DataFim > mes.UltimoDia ? mes.UltimoDia : registro.DataFim;
            for (var data = de; data <= ate; data = data.AddDays(1))
            {
                var chave = (registro.ColaboradorId, data);
                if (!registrosPorDia.TryGetValue(chave, out var lista))
                {
                    registrosPorDia[chave] = lista = [];
                }

                lista.Add(registro);
            }
        }

        var decisaoPorDia = decisoes.ToDictionary(d => (d.ColaboradorId, d.Data));
        var resultado = new List<DiaConferencia>();
        foreach (var chave in pontoPorDia.Keys.Union(registrosPorDia.Keys))
        {
            var ponto = pontoPorDia.GetValueOrDefault(chave);
            var doDia = registrosPorDia.GetValueOrDefault(chave);
            var registrosDia = doDia?.Select(r => r.DoDia()).ToList() ?? [];
            var avaliacao = ConferenciaDiaPonto.Avaliar(
                ponto is null ? null : new PontoDiaConferencia(ponto.Situacao, ponto.OcorrenciaTipo), registrosDia);
            if (avaliacao.Resultado == ResultadoConferencia.SemOcorrencia)
            {
                continue;
            }

            var decisao = decisaoPorDia.GetValueOrDefault(chave);
            resultado.Add(new DiaConferencia(
                ponto?.ContratoId ?? doDia![0].ContratoId,
                chave.Item1,
                chave.Item2,
                ponto,
                registrosDia,
                avaliacao,
                decisao,
                ConferenciaDiaPonto.StatusDecisao(decisao?.Status, decisao?.ResultadoNaDecisao, avaliacao.Resultado)));
        }

        return new ConferenciaMes(false, resultado);
    }

    public static ResumoConferencia Resumir(ConferenciaMes conferencia)
    {
        var dias = conferencia.Dias;
        return new ResumoConferencia(
            dias.Count,
            ResultadosListados.ToDictionary(r => r, r => dias.Count(d => d.Avaliacao.Resultado == r)),
            dias.Count(d => d.Pendente),
            dias.Count(d => d.StatusDecisao == StatusConferencia.Confirmado),
            dias.Count(d => d.StatusDecisao == StatusConferencia.Devolvido),
            dias.Count(d => d.Avaliacao.Glosa.Gera),
            ConferenciaDiaPonto.Motivos.ToDictionary(m => m, m => dias.Count(d => d.Avaliacao.Glosa.Motivo == m)),
            conferencia.SemPonto);
    }

    /// <summary>
    /// Comando <c>verificar-conferencia</c>: a conferência do mês do contrato do seed (22/2025), numa transação
    /// <c>READ ONLY</c> (o Postgres recusa qualquer escrita). Null se o contrato não existe neste banco. Nunca grava.
    /// </summary>
    public static async Task<ConferenciaMes?> CarregarDoSeedAsync(MedicaoSolloDbContext db, MesCompetencia mes, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        try
        {
            var contratoId = await db.Contratos.AsNoTracking()
                .Where(c => c.Numero == DadosSeed.NumeroContrato)
                .Select(c => (Guid?)c.Id)
                .SingleOrDefaultAsync(ct);
            return contratoId is null ? null : await CarregarAsync(db, [contratoId.Value], mes, null, ct);
        }
        finally
        {
            await transacao.RollbackAsync(CancellationToken.None);
        }
    }

    /// <summary>A saída do comando: só contagens (nunca nome, matrícula, observação ou anotação).</summary>
    public static IEnumerable<string> Linhas(MesCompetencia mes, ResumoConferencia resumo, TimeSpan tempo)
    {
        yield return $"Conferência de {mes} (só leitura)";
        if (resumo.SemPonto)
        {
            yield return "Sem ponto importado neste mês: não há conferência.";
            yield break;
        }

        yield return $"Dias na conferência: {resumo.TotalDias}";
        yield return "Dias por resultado:";
        foreach (var (resultado, quantidade) in resumo.PorResultado)
        {
            yield return $"  {resultado}: {quantidade}";
        }

        yield return $"Glosas: {resumo.Glosas}";
        foreach (var (motivo, quantidade) in resumo.GlosasPorMotivo)
        {
            yield return $"  {motivo}: {quantidade}";
        }

        yield return $"Pendentes: {resumo.Pendentes}  Confirmados: {resumo.Confirmados}  Devolvidos: {resumo.Devolvidos}";
        yield return $"Tempo de leitura e cálculo: {tempo.TotalMilliseconds:0} ms";
    }
}
