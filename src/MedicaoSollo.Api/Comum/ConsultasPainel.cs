using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>Nomes dos arquivos gerados pelas saídas (o painel acha a última minuta e o último relatório pelo prefixo).</summary>
public static class NomesSaidas
{
    public const string PrefixoOficio = "oficio-";
    public const string PrefixoRelatorio = "relatorio-pendencias-";

    public static string Oficio(MesCompetencia mes) => $"{PrefixoOficio}{mes}.docx";

    public static string Relatorio(MesCompetencia mes) => $"{PrefixoRelatorio}{mes}.docx";
}

/// <summary>
/// docs/04 4-G, Painel (T04): o mês em contagens (colaboradores, registros, ponto, conferência, medição, ofício) e o
/// fechamento. Nada pessoal: só números, datas e o nome de quem gerou a medição (usuário do sistema).
/// </summary>
public static class ConsultasPainel
{
    /// <summary>As pendências que o ofício, o relatório e o painel olham: as do fluxo novo e as manuais do POST.</summary>
    public static IQueryable<Pendencia> DoFluxoNovo(this IQueryable<Pendencia> consulta)
    {
        var automaticas = RegrasFluxoMensal.Automaticas.ToList();
        return consulta.Where(p => automaticas.Contains(p.Regra) || (p.Regra == RegraId.Manual && p.LinhaPlanilha == null));
    }

    /// <summary>Os bloqueios de dados do fechamento (<see cref="FechamentoMes.Bloqueios"/>), com a conferência de agora.</summary>
    public static async Task<IReadOnlyList<string>> BloqueiosFechamentoAsync(
        this MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, CancellationToken ct)
    {
        var conferencia = await ConsultaConferencia.CarregarAsync(db, [contratoId], mes, null, ct);
        var dia1 = mes.PrimeiroDia;
        var gerada = await db.GeracoesMedicao.AsNoTracking().AnyAsync(g => g.ContratoId == contratoId && g.Mes == dia1, ct);
        return FechamentoMes.Bloqueios(conferencia.SemPonto, conferencia.Dias.Count(d => d.Pendente), gerada);
    }

    /// <summary>Quantos meses o <c>totalPUltimosMeses</c> traz (o pedido e os 5 anteriores).</summary>
    public const int MesesTotalP = 6;

    /// <summary>
    /// O painel do mês. Desempenho (4-H: levou 4,5 s em produção; meta &lt; 2 s): as contagens saem do banco numa consulta
    /// só (subconsultas escalares), a conferência lê só os dias que podem dar resultado
    /// (<see cref="ConsultaConferencia.CarregarDadosAsync"/>) e os registros são contados em memória a partir da mesma
    /// leitura. Ao todo, de 3 a 6 idas ao banco, nenhuma com o mês inteiro do ponto.
    /// </summary>
    public static async Task<PainelMesDto> PainelAsync(
        this MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, Perfil perfil, CancellationToken ct)
    {
        var texto = mes.ToString();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;

        // 1) A competência e a linha do tempo.
        var competencia = await db.Competencias.AsNoTracking()
            .Include(c => c.Historico)
            .SingleOrDefaultAsync(c => c.ContratoId == contratoId && c.Mes == texto, ct);
        var competenciaId = competencia?.Id ?? Guid.Empty;

        // 2) Todas as contagens numa consulta. O filtro do fluxo novo (DoFluxoNovo) vai escrito por extenso: um método
        //    dentro da projeção não seria traduzido para SQL.
        var automaticas = RegrasFluxoMensal.Automaticas.ToList();
        var prefixoOficio = NomesSaidas.PrefixoOficio;
        var prefixoRelatorio = NomesSaidas.PrefixoRelatorio;
        var contagens = await db.Contratos.AsNoTracking()
            .Where(k => k.Id == contratoId)
            .Select(k => new
            {
                Ativos = db.Colaboradores.Count(c => c.ContratoId == contratoId
                    && (c.Admissao == null || c.Admissao <= fim) && (c.Demissao == null || c.Demissao >= inicio)),
                SemCargo = db.Colaboradores.Count(c => c.ContratoId == contratoId && c.CargoAtualId == null
                    && (c.Admissao == null || c.Admissao <= fim) && (c.Demissao == null || c.Demissao >= inicio)),
                ImportadoEm = db.ImportacoesPonto
                    .Where(i => i.ContratoId == contratoId && i.Mes == inicio)
                    .Max(i => (DateTimeOffset?)i.ImportadoEm),
                DiasPonto = db.DiasPontoExcel.Count(d => d.ContratoId == contratoId && d.Data >= inicio && d.Data <= fim),
                PendenciasAbertas = db.Pendencias.Count(p => p.CompetenciaId == competenciaId
                    && (p.Status == StatusPendencia.Aberta || p.Status == StatusPendencia.Respondida)
                    && (automaticas.Contains(p.Regra) || (p.Regra == RegraId.Manual && p.LinhaPlanilha == null))),
                MinutaEm = db.ArquivosImportados
                    .Where(a => a.CompetenciaId == competenciaId && a.Tipo == TipoArquivo.SaidaGerada && !a.Excluido
                                && a.NomeOriginal.StartsWith(prefixoOficio))
                    .Max(a => (DateTimeOffset?)a.EnviadoEm),
                RelatorioEm = db.ArquivosImportados
                    .Where(a => a.CompetenciaId == competenciaId && a.Tipo == TipoArquivo.SaidaGerada && !a.Excluido
                                && a.NomeOriginal.StartsWith(prefixoRelatorio))
                    .Max(a => (DateTimeOffset?)a.EnviadoEm),
            })
            .SingleAsync(ct);

        // 3) A conferência (registros, dias que podem dar resultado e decisões), sem repetir a consulta de existência.
        var dados = await ConsultaConferencia.CarregarDadosAsync(
            db, [contratoId], mes, null, temPonto: contagens.DiasPonto > 0, registrosSemPonto: true, ct);
        var conferencia = dados.TemPonto
            ? ConsultaConferencia.Montar(mes, dados.Dias, dados.Registros, dados.Decisoes, temPonto: true)
            : new ConferenciaMes(true, []);
        var resumo = ConsultaConferencia.Resumir(conferencia);

        // 4) As gerações da medição dos últimos meses (sem a coluna dos valores usados).
        var primeiroDosMeses = inicio.AddMonths(-(MesesTotalP - 1));
        var geracoes = await db.GeracoesMedicao.AsNoTracking()
            .Where(g => g.ContratoId == contratoId && g.Mes >= primeiroDosMeses && g.Mes <= inicio)
            .Select(g => new { g.Mes, g.GeradoEm, g.GeradoPorId, g.Forcada, g.TotalPostos, g.GlosaTotal })
            .ToListAsync(ct);
        var ultimaPorMes = geracoes
            .GroupBy(g => g.Mes)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.GeradoEm).First());
        var geracao = ultimaPorMes.GetValueOrDefault(inicio);

        // 5) Os nomes dos usuários da linha do tempo e da geração (usuários do sistema, não colaboradores).
        var usuarioIds = new List<Guid>();
        if (competencia is not null)
        {
            usuarioIds.AddRange(competencia.Historico.Select(h => h.UsuarioId));
        }

        if (geracao is not null)
        {
            usuarioIds.Add(geracao.GeradoPorId);
        }

        usuarioIds = usuarioIds.Distinct().ToList();
        var nomes = usuarioIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Usuarios.AsNoTracking().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        string Nome(Guid id) => nomes.GetValueOrDefault(id, "(usuário removido)");

        var devolvidos = dados.Registros.Count(r => r.Status == StatusRegistroAusencia.Devolvido);
        var colaboradores = new ColaboradoresPainelDto(
            contagens.Ativos, contagens.SemCargo,
            contagens.SemCargo > 0 ? $"{Plural(contagens.SemCargo, "colaborador ativo", "colaboradores ativos")} sem cargo: a medição sai sem valores para eles." : null);
        var registrosDto = new RegistrosPainelDto(
            dados.Registros.Count, devolvidos,
            devolvidos > 0 ? $"{Plural(devolvidos, "registro devolvido", "registros devolvidos")} aguardando correção da preposta." : null);
        var ponto = new PontoPainelDto(
            contagens.ImportadoEm, contagens.DiasPonto,
            contagens.DiasPonto == 0 ? "O ponto do mês ainda não foi importado." : null);
        var conferenciaDto = new ConferenciaPainelDto(
            resumo.TotalDias - resumo.Pendentes, resumo.TotalDias, resumo.Pendentes, resumo.Glosas,
            resumo.Pendentes > 0 ? $"{Plural(resumo.Pendentes, "dia", "dias")} sem decisão na conferência do ponto." : null);
        var medicao = geracao is null
            ? new MedicaoPainelDto(null, null, null, null, null, "A medição do mês ainda não foi gerada.")
            : new MedicaoPainelDto(geracao.GeradoEm, Nome(geracao.GeradoPorId), geracao.Forcada, geracao.TotalPostos, geracao.GlosaTotal);
        var oficio = new OficioPainelDto(
            contagens.PendenciasAbertas, contagens.MinutaEm, contagens.RelatorioEm, contagens.MinutaEm is not null,
            contagens.PendenciasAbertas > 0 && contagens.MinutaEm is null
                ? $"{Plural(contagens.PendenciasAbertas, "pendência aberta", "pendências abertas")} sem minuta de ofício gerada."
                : null);

        var bloqueios = FechamentoMes.Bloqueios(conferencia.SemPonto, resumo.Pendentes, geracao is not null);
        IReadOnlyList<string> acoes = competencia is null ? [] : FechamentoMes.AcoesPermitidas(competencia.Status, perfil);
        List<HistoricoStatusDto> historico = competencia is null
            ? []
            : competencia.Historico.OrderBy(h => h.Em).Select(h => new HistoricoStatusDto(h.De, h.Para, Nome(h.UsuarioId), h.Em)).ToList();
        var competenciaDto = competencia is null
            ? null
            : new CompetenciaPainelDto(competencia.Id, competencia.Status, acoes, historico);

        var distribuicoes = new DistribuicoesPainelDto(
            Contar(resumo.GlosasPorMotivo.SelectMany(g => Enumerable.Repeat(g.Key, g.Value))),
            Contar(dados.Dias.Where(d => d.Situacao == SituacaoDiaPonto.Ocorrencia).Select(d => d.OcorrenciaTipo?.ToString() ?? "SemTipo")),
            Contar(dados.Registros.Select(r => r.TipoDocumento.ToString())),
            Enumerable.Range(0, MesesTotalP)
                .Select(i => primeiroDosMeses.AddMonths(i))
                .Select(m => new TotalMesPainelDto(
                    MesCompetencia.De(m.Year, m.Month).ToString(),
                    ultimaPorMes.TryGetValue(m, out var g) ? g.TotalPostos : (decimal?)null))
                .ToList());

        return new PainelMesDto(
            texto,
            competenciaDto,
            new EtapasPainelDto(colaboradores, registrosDto, ponto, conferenciaDto, medicao, oficio),
            new FechamentoPainelDto(acoes.Count > 0 && bloqueios.Count == 0, bloqueios),
            competencia?.Id,
            competencia?.Status,
            false,
            historico,
            distribuicoes);
    }

    /// <summary>Quantidade por código, só as maiores que zero, da maior para a menor (empate pelo código).</summary>
    internal static List<ContagemPainelDto> Contar(IEnumerable<string> codigos) => codigos
        .GroupBy(c => c)
        .Select(g => new ContagemPainelDto(g.Key, g.Count()))
        .OrderByDescending(c => c.Quantidade)
        .ThenBy(c => c.Codigo, StringComparer.Ordinal)
        .ToList();

    /// <summary>"1 dia", "3 dias".</summary>
    internal static string Plural(int quantidade, string singular, string plural) =>
        quantidade == 1 ? $"1 {singular}" : $"{quantidade} {plural}";
}
