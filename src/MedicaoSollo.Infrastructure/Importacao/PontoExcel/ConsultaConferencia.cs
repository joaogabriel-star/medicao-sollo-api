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

/// <summary>
/// O que a conferência leu do banco (<see cref="ConsultaConferencia.CarregarDadosAsync"/>): só os dias do ponto que podem
/// dar resultado, os registros que cruzam o mês e as decisões.
/// </summary>
public sealed record DadosConferencia(
    bool TemPonto,
    IReadOnlyList<DiaPontoConferencia> Dias,
    IReadOnlyList<RegistroConferencia> Registros,
    IReadOnlyList<DecisaoConferencia> Decisoes);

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
        var dados = await CarregarDadosAsync(db, contratoIds, mes, colaboradorId, null, registrosSemPonto: false, ct);
        return dados.TemPonto ? Montar(mes, dados.Dias, dados.Registros, dados.Decisoes, temPonto: true) : new ConferenciaMes(true, []);
    }

    /// <summary>
    /// O que a conferência lê do banco. Desempenho (4-H, o painel levou 4,5 s em produção): dos dias do ponto, só vêm os
    /// que podem dar resultado diferente de <c>SemOcorrencia</c> (<see cref="DiasQuePodemTerResultado"/>): sem batida,
    /// ocorrência ou dia coberto por um registro; o mês cheio (~8.000 dias, quase todos trabalhados) cai para poucas
    /// centenas de linhas. <paramref name="temPonto"/>: quando o chamador já sabe (o painel conta os dias do mês),
    /// a consulta de existência não é repetida. <paramref name="registrosSemPonto"/>: carrega os registros mesmo sem ponto
    /// (o painel conta os registros por tipo).
    /// </summary>
    public static async Task<DadosConferencia> CarregarDadosAsync(
        MedicaoSolloDbContext db,
        IReadOnlyCollection<Guid> contratoIds,
        MesCompetencia mes,
        Guid? colaboradorId,
        bool? temPonto,
        bool registrosSemPonto,
        CancellationToken ct)
    {
        var contratos = contratoIds.ToList();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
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

        var existe = temPonto ?? await diasConsulta.AnyAsync(ct);
        if (!existe && !registrosSemPonto)
        {
            return new DadosConferencia(false, [], [], []);
        }

        var registros = await RegistrosAsync(db, registrosConsulta, ct);
        if (!existe)
        {
            return new DadosConferencia(false, [], registros, []);
        }

        var dias = await DiasQuePodemTerResultado(db, diasConsulta)
            .Select(d => new DiaPontoConferencia(d.ContratoId, d.ColaboradorId, d.Data, d.Situacao, d.OcorrenciaTipo, d.Observacao))
            .ToListAsync(ct);
        var decisoes = await decisoesConsulta.ToListAsync(ct);
        return new DadosConferencia(true, dias, registros, decisoes);
    }

    /// <summary>
    /// docs/04 4-H, conferência por colaborador: TODOS os dias do ponto do mês (só as colunas da faixa, sem textos nem
    /// batidas), a conferência montada com eles, os registros e as decisões. Três idas ao banco. Mês sem ponto:
    /// <c>SemPonto</c> e listas vazias.
    /// </summary>
    public static async Task<(ConferenciaMes Conferencia, IReadOnlyList<DiaPontoFaixa> DiasPonto)> CarregarPorColaboradorAsync(
        MedicaoSolloDbContext db, IReadOnlyCollection<Guid> contratoIds, MesCompetencia mes, CancellationToken ct)
    {
        var contratos = contratoIds.ToList();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
        var diasPonto = await db.DiasPontoExcel.AsNoTracking()
            .Where(d => contratos.Contains(d.ContratoId) && d.Data >= inicio && d.Data <= fim)
            .Select(d => new DiaPontoFaixa(d.ContratoId, d.ColaboradorId, d.Data, d.Situacao, d.OcorrenciaTipo, d.SaldoMinutos))
            .ToListAsync(ct);
        if (diasPonto.Count == 0)
        {
            return (new ConferenciaMes(true, []), []);
        }

        var registros = await RegistrosAsync(db, db.RegistrosAusencia.AsNoTracking()
            .Where(r => contratos.Contains(r.ContratoId) && !r.Excluido && r.DataInicio <= fim && r.DataFim >= inicio), ct);
        var decisoes = await db.DecisoesConferencia.AsNoTracking()
            .Where(d => contratos.Contains(d.ContratoId) && d.Data >= inicio && d.Data <= fim)
            .ToListAsync(ct);

        // A observação não entra na faixa: o dia vai para a montagem sem ela (a avaliação não a usa).
        var dias = diasPonto
            .Select(d => new DiaPontoConferencia(d.ContratoId, d.ColaboradorId, d.Data, d.Situacao, d.OcorrenciaTipo, null))
            .ToList();
        return (Montar(mes, dias, registros, decisoes, temPonto: true), diasPonto);
    }

    /// <summary>Os registros com os indicadores dos arquivos (e-mail de dispensa e ponto de quem cobriu).</summary>
    private static Task<List<RegistroConferencia>> RegistrosAsync(
        MedicaoSolloDbContext db, IQueryable<RegistroAusencia> consulta, CancellationToken ct) =>
        consulta
            .Select(r => new RegistroConferencia(
                r.Id, r.ContratoId, r.ColaboradorId, r.DataInicio, r.DataFim, r.TipoDocumento, r.Fracao, r.Status, r.HouveCobertura,
                db.ArquivosImportados.Any(a => a.RegistroAusenciaId == r.Id && !a.Excluido && a.TipoAnexo == TipoAnexo.EmailDispensa),
                db.ArquivosImportados.Any(a => a.RegistroAusenciaId == r.Id && !a.Excluido && a.PontoCobertura)))
            .ToListAsync(ct);

    /// <summary>
    /// Os dias do ponto que podem dar resultado diferente de <c>SemOcorrencia</c> em <see cref="ConferenciaDiaPonto.Resultado"/>:
    /// sem registro, só a falta (<c>SemBatida</c>, ou ocorrência <c>Falta</c>) e a justificativa (ocorrência); com registro,
    /// qualquer dia. Por isso: <c>SemBatida</c>, toda <c>Ocorrencia</c> (o tipo é conferido depois, em memória) e os dias
    /// cobertos por um registro não excluído do colaborador. O resto (trabalhado, folga, futuro…) sem registro é sempre
    /// <c>SemOcorrencia</c> e não precisa sair do banco.
    /// </summary>
    public static IQueryable<DiaPontoExcel> DiasQuePodemTerResultado(MedicaoSolloDbContext db, IQueryable<DiaPontoExcel> dias) =>
        dias.Where(d => d.Situacao == SituacaoDiaPonto.SemBatida
                        || d.Situacao == SituacaoDiaPonto.Ocorrencia
                        || db.RegistrosAusencia.Any(r => r.ColaboradorId == d.ColaboradorId && !r.Excluido
                                                         && r.DataInicio <= d.Data && r.DataFim >= d.Data));

    /// <summary>
    /// A parte pura: um dia por (colaborador, data) com dia do ponto ou registro, avaliado; ficam os de resultado diferente
    /// de <c>SemOcorrencia</c>, por colaborador e data. O registro cobre cada dia de <c>dataInicio</c> a <c>dataFim</c>
    /// dentro do mês. <paramref name="temPonto"/>: o mês tem ponto importado (null = deduzir de <paramref name="dias"/>,
    /// como antes; a carga do banco passa <c>true</c> porque só traz os dias que podem dar resultado).
    /// </summary>
    public static ConferenciaMes Montar(
        MesCompetencia mes,
        IReadOnlyList<DiaPontoConferencia> dias,
        IReadOnlyList<RegistroConferencia> registros,
        IReadOnlyList<DecisaoConferencia> decisoes,
        bool? temPonto = null)
    {
        if (!(temPonto ?? dias.Count > 0))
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
