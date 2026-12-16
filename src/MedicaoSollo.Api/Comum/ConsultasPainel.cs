using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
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

    public static async Task<PainelMesDto> PainelAsync(
        this MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, Perfil perfil, CancellationToken ct)
    {
        var texto = mes.ToString();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;

        var competencia = await db.Competencias.AsNoTracking()
            .Include(c => c.Historico)
            .SingleOrDefaultAsync(c => c.ContratoId == contratoId && c.Mes == texto, ct);

        var ativos = db.Colaboradores.AsNoTracking()
            .Where(c => c.ContratoId == contratoId && (c.Admissao == null || c.Admissao <= fim) && (c.Demissao == null || c.Demissao >= inicio));
        var colaboradores = new ColaboradoresPainelDto(
            await ativos.CountAsync(ct),
            await ativos.CountAsync(c => c.CargoAtualId == null, ct));

        var registros = db.RegistrosAusencia.AsNoTracking()
            .Where(r => r.ContratoId == contratoId && !r.Excluido && r.DataInicio <= fim && r.DataFim >= inicio);
        var registrosDto = new RegistrosPainelDto(
            await registros.CountAsync(ct),
            await registros.CountAsync(r => r.Status == StatusRegistroAusencia.Devolvido, ct));

        var ponto = new PontoPainelDto(
            await db.ImportacoesPonto.AsNoTracking()
                .Where(i => i.ContratoId == contratoId && i.Mes == inicio)
                .MaxAsync(i => (DateTimeOffset?)i.ImportadoEm, ct),
            await db.DiasPontoExcel.AsNoTracking().CountAsync(d => d.ContratoId == contratoId && d.Data >= inicio && d.Data <= fim, ct));

        var conferencia = await ConsultaConferencia.CarregarAsync(db, [contratoId], mes, null, ct);
        var resumo = ConsultaConferencia.Resumir(conferencia);
        var conferenciaDto = new ConferenciaPainelDto(resumo.TotalDias - resumo.Pendentes, resumo.TotalDias, resumo.Pendentes, resumo.Glosas);

        var geracao = await db.GeracoesMedicao.AsNoTracking()
            .Where(g => g.ContratoId == contratoId && g.Mes == inicio)
            .OrderByDescending(g => g.GeradoEm)
            .FirstOrDefaultAsync(ct);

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

        var medicao = geracao is null
            ? new MedicaoPainelDto(null, null, null, null, null)
            : new MedicaoPainelDto(geracao.GeradoEm, Nome(geracao.GeradoPorId), geracao.Forcada, geracao.TotalPostos, geracao.GlosaTotal);

        var oficio = new OficioPainelDto(0, null, null);
        if (competencia is not null)
        {
            var abertas = await db.Pendencias.AsNoTracking()
                .Where(p => p.CompetenciaId == competencia.Id && (p.Status == StatusPendencia.Aberta || p.Status == StatusPendencia.Respondida))
                .DoFluxoNovo()
                .CountAsync(ct);
            var saidas = await db.ArquivosImportados.AsNoTracking()
                .Where(a => a.CompetenciaId == competencia.Id && a.Tipo == TipoArquivo.SaidaGerada && !a.Excluido)
                .Select(a => new { a.NomeOriginal, a.EnviadoEm })
                .ToListAsync(ct);
            oficio = new OficioPainelDto(
                abertas,
                saidas.Where(s => s.NomeOriginal.StartsWith(NomesSaidas.PrefixoOficio, StringComparison.Ordinal)).Max(s => (DateTimeOffset?)s.EnviadoEm),
                saidas.Where(s => s.NomeOriginal.StartsWith(NomesSaidas.PrefixoRelatorio, StringComparison.Ordinal)).Max(s => (DateTimeOffset?)s.EnviadoEm));
        }

        var bloqueios = FechamentoMes.Bloqueios(conferencia.SemPonto, resumo.Pendentes, geracao is not null);
        IReadOnlyList<string> acoes = competencia is null ? [] : FechamentoMes.AcoesPermitidas(competencia.Status, perfil);
        var competenciaDto = competencia is null
            ? null
            : new CompetenciaPainelDto(
                competencia.Id,
                competencia.Status,
                acoes,
                competencia.Historico.OrderBy(h => h.Em).Select(h => new HistoricoStatusDto(h.De, h.Para, Nome(h.UsuarioId), h.Em)).ToList());

        return new PainelMesDto(
            texto,
            competenciaDto,
            new EtapasPainelDto(colaboradores, registrosDto, ponto, conferenciaDto, medicao, oficio),
            new FechamentoPainelDto(acoes.Count > 0 && bloqueios.Count == 0, bloqueios));
    }
}
