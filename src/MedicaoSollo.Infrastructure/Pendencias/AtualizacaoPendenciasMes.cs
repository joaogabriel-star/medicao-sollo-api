using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Pendencias;

/// <summary>
/// docs/04 4-G: liga o mês à competência e mantém as pendências do fluxo novo em dia.
/// <para>
/// <b>Mês × competência:</b> a competência do mês (<c>Mes = "AAAA-MM"</c>, única por contrato) é criada em
/// <c>Rascunho</c> na primeira escrita do mês no fluxo novo: registro de ausência (cada mês que o período cruza),
/// importação do ponto e decisão da conferência. Quem já existe (fluxo antigo) é reaproveitada.
/// </para>
/// <para>
/// <b>Atualização:</b> <see cref="SincronizarAsync"/> refaz as pendências automáticas do fluxo novo (do mês inteiro, ou
/// só de um colaborador) e reconcilia pela chave da docs/02 3.8 com o <see cref="ReconciliadorPendencias"/>: a que
/// continua mantém status e interações; a que sumiu (<c>Aberta</c>/<c>Respondida</c>) vira
/// <c>ResolvidaPorReprocessamento</c>; manuais e pendências do fluxo antigo (R01 a R30) não são tocadas. Competência
/// fechada não muda mais. Trava a linha da competência (<c>FOR UPDATE</c>) contra duas atualizações ao mesmo tempo.
/// </para>
/// </summary>
public static class AtualizacaoPendenciasMes
{
    /// <summary>A competência do mês, criada em Rascunho se ainda não existe (corrida pelo índice único = relê).</summary>
    public static async Task<Competencia> ObterOuCriarCompetenciaAsync(
        MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, Guid usuarioId, DateTimeOffset agora, CancellationToken ct)
    {
        var texto = mes.ToString();
        var existente = await db.Competencias.SingleOrDefaultAsync(c => c.ContratoId == contratoId && c.Mes == texto, ct);
        if (existente is not null)
        {
            return existente;
        }

        var nova = Competencia.Criar(contratoId, mes, usuarioId, agora);
        db.Competencias.Add(nova);
        try
        {
            await db.SaveChangesAsync(ct);
            return nova;
        }
        catch (DbUpdateException)
        {
            // Outra requisição criou o mesmo mês ao mesmo tempo: desfaz a inclusão e usa a dela.
            foreach (var entrada in db.ChangeTracker.Entries()
                         .Where(e => e.State == EntityState.Added
                                     && (ReferenceEquals(e.Entity, nova) || e.Entity is HistoricoStatusCompetencia { CompetenciaId: var id } && id == nova.Id))
                         .ToList())
            {
                entrada.State = EntityState.Detached;
            }

            return await db.Competencias.SingleAsync(c => c.ContratoId == contratoId && c.Mes == texto, ct);
        }
    }

    /// <summary>
    /// Refaz as pendências do fluxo novo do mês (ou de um colaborador). Chame DEPOIS de gravar a mudança que a motivou
    /// (usa o próprio <c>SaveChanges</c> e uma transação). Null quando a competência já está fechada (nada muda).
    /// </summary>
    public static async Task<ContagemPendencias?> SincronizarAsync(
        MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, Guid? colaboradorId, Guid usuarioId, DateTimeOffset agora,
        CancellationToken ct)
    {
        var competencia = await ObterOuCriarCompetenciaAsync(db, contratoId, mes, usuarioId, agora, ct);
        if (Competencia.EstaFechadaOuAlem(competencia.Status))
        {
            return null;
        }

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM competencia WHERE id = {competencia.Id} FOR UPDATE", ct);

        var conferencia = await ConsultaConferencia.CarregarAsync(db, [contratoId], mes, colaboradorId, ct);
        var registros = await RegistrosAsync(db, contratoId, mes, colaboradorId, ct);
        var valores = await ValoresPostoAsync(db, contratoId, colaboradorId, ct);
        var geradas = PendenciasFluxoMensal.Gerar(mes, conferencia, registros, valores);

        var regras = RegrasFluxoMensal.Automaticas.ToList();
        var consulta = db.Pendencias.Where(p => p.CompetenciaId == competencia.Id && p.ChaveIdentidade != null && regras.Contains(p.Regra));
        if (colaboradorId is { } id)
        {
            consulta = consulta.Where(p => p.ColaboradorId == id);
        }

        var existentes = await consulta.ToListAsync(ct);
        var resultado = ReconciliadorPendencias.Reconciliar(competencia.Id, existentes, geradas, agora);
        db.Pendencias.AddRange(resultado.Novas);
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);
        return resultado.Contagem;
    }

    /// <summary>Os meses que o período cruza (o registro de 28/02 a 02/03 mexe em fevereiro e em março).</summary>
    public static IReadOnlyList<MesCompetencia> MesesDoPeriodo(DateOnly de, DateOnly ate)
    {
        var meses = new List<MesCompetencia>();
        var (ano, numero) = (de.Year, de.Month);
        while (new DateOnly(ano, numero, 1) <= ate)
        {
            meses.Add(MesCompetencia.De(ano, numero));
            if (++numero > 12)
            {
                numero = 1;
                ano++;
            }
        }

        return meses;
    }

    /// <summary><see cref="SincronizarAsync"/> de um colaborador em cada mês do período (registro de ausência).</summary>
    public static async Task SincronizarPeriodoAsync(
        MedicaoSolloDbContext db, Guid contratoId, Guid colaboradorId, IEnumerable<(DateOnly De, DateOnly Ate)> periodos, Guid usuarioId,
        DateTimeOffset agora, CancellationToken ct)
    {
        var meses = periodos.SelectMany(p => MesesDoPeriodo(p.De, p.Ate)).Distinct().OrderBy(m => m.PrimeiroDia).ToList();
        foreach (var mes in meses)
        {
            await SincronizarAsync(db, contratoId, mes, colaboradorId, usuarioId, agora, ct);
        }
    }

    private static async Task<List<RegistroPendenciaMes>> RegistrosAsync(
        MedicaoSolloDbContext db, Guid contratoId, MesCompetencia mes, Guid? colaboradorId, CancellationToken ct)
    {
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
        var consulta = db.RegistrosAusencia.AsNoTracking()
            .Where(r => r.ContratoId == contratoId && !r.Excluido && r.DataInicio <= fim && r.DataFim >= inicio);
        if (colaboradorId is { } id)
        {
            consulta = consulta.Where(r => r.ColaboradorId == id);
        }

        return await consulta
            .Select(r => new RegistroPendenciaMes(
                r.Id, r.ColaboradorId, r.DataInicio, r.DataFim, r.Status, r.HouveCobertura,
                db.ArquivosImportados.Any(a => a.RegistroAusenciaId == r.Id && !a.Excluido && a.PontoCobertura)))
            .ToListAsync(ct);
    }

    /// <summary>E (valor do posto do cargo atual) dos colaboradores do contrato que têm cargo com valor.</summary>
    private static async Task<Dictionary<Guid, decimal>> ValoresPostoAsync(
        MedicaoSolloDbContext db, Guid contratoId, Guid? colaboradorId, CancellationToken ct)
    {
        var colaboradores = db.Colaboradores.AsNoTracking().Where(c => c.ContratoId == contratoId && c.CargoAtualId != null);
        if (colaboradorId is { } id)
        {
            colaboradores = colaboradores.Where(c => c.Id == id);
        }

        var lista = await (
                from c in colaboradores
                join g in db.Cargos.AsNoTracking() on c.CargoAtualId equals (Guid?)g.Id
                where g.ValorPostoContrato != null
                select new { c.Id, Valor = g.ValorPostoContrato!.Value })
            .ToListAsync(ct);
        return lista.ToDictionary(x => x.Id, x => x.Valor);
    }
}
