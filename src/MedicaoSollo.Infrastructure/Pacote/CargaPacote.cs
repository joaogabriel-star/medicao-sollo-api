using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Pacote;

/// <summary>
/// Lê do banco os registros do mês (com titulares, substitutos, cargos e arquivos) e monta os itens com
/// <see cref="PacoteDia28.Montar"/>. Usada pelo pacote do dia 28 (M2: <c>Registrado</c> e <c>Confirmado</c>, sem a
/// dispensa) e pelo PDF final da medição (M4: só <c>Confirmado</c>, com a dispensa e o ponto de quem cobriu como
/// complementos).
/// </summary>
public static class CargaPacote
{
    public const string RotuloDispensa = "E-mail de dispensa da cobertura";
    public const string RotuloPontoCobertura = "Ponto de quem cobriu";

    public static async Task<IReadOnlyList<ItemPacote>> CarregarAsync(
        MedicaoSolloDbContext db, IReadOnlyCollection<Guid> contratoIds, MesCompetencia mes, bool medicaoFinal, CancellationToken ct)
    {
        var contratos = contratoIds.ToList();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
        var registros = await db.RegistrosAusencia.AsNoTracking()
            .Where(r => contratos.Contains(r.ContratoId) && !r.Excluido
                        && (r.Status == StatusRegistroAusencia.Confirmado
                            || (!medicaoFinal && r.Status == StatusRegistroAusencia.Registrado))
                        && r.DataInicio <= fim && r.DataFim >= inicio)
            .ToListAsync(ct);

        var idsColaboradores = registros.Select(r => r.ColaboradorId)
            .Concat(registros.Where(r => r.SubstitutoId is not null).Select(r => r.SubstitutoId!.Value))
            .Distinct()
            .ToList();
        var colaboradores = await db.Colaboradores.AsNoTracking()
            .Where(c => idsColaboradores.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var idsCargos = colaboradores.Values.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        var cargos = await db.Cargos.AsNoTracking().Where(c => idsCargos.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var idsRegistros = registros.Select(r => r.Id).ToList();
        var arquivos = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.RegistroAusenciaId != null && idsRegistros.Contains(a.RegistroAusenciaId.Value) && !a.Excluido)
            .Select(a => new { RegistroId = a.RegistroAusenciaId!.Value, a.Id, a.CaminhoStorage, a.TamanhoBytes, a.PontoCobertura, a.TipoAnexo })
            .ToListAsync(ct);

        DocumentoPacote Documento(Guid id, string caminho, long tamanho, string? rotulo = null) =>
            new(id, caminho, Path.GetExtension(caminho), tamanho, rotulo);

        // 4-C: o ponto da cobertura não é documento da ausência; só marca o que falta. A dispensa nunca vai ao DP.
        var documentos = arquivos
            .Where(a => !a.PontoCobertura && a.TipoAnexo != TipoAnexo.EmailDispensa)
            .ToLookup(a => a.RegistroId, a => Documento(a.Id, a.CaminhoStorage, a.TamanhoBytes));
        var comPonto = arquivos.Where(a => a.PontoCobertura).Select(a => a.RegistroId).ToHashSet();

        // M4: a dispensa (só vale sem cobertura) e o ponto de quem cobriu (só com cobertura), nessa ordem.
        var porRegistro = registros.ToDictionary(r => r.Id);
        var complementos = medicaoFinal
            ? arquivos
                .Where(a => (a.TipoAnexo == TipoAnexo.EmailDispensa && !porRegistro[a.RegistroId].HouveCobertura)
                            || (a.PontoCobertura && porRegistro[a.RegistroId].HouveCobertura))
                .OrderBy(a => a.PontoCobertura)
                .ThenBy(a => a.Id)
                .ToLookup(a => a.RegistroId, a => Documento(
                    a.Id, a.CaminhoStorage, a.TamanhoBytes, a.PontoCobertura ? RotuloPontoCobertura : RotuloDispensa))
            : null;

        return PacoteDia28.Montar(mes, registros, colaboradores, cargos, documentos, comPonto, complementos);
    }

    /// <summary>
    /// docs/04 4-H: os pontos anexados às coberturas do mês, para o PDF único da Medição. Entram os registros não excluídos
    /// que cruzam o mês, <c>Registrado</c> ou <c>Confirmado</c> (a regra do pacote; <c>Devolvido</c> fica de fora até ser
    /// corrigido), com cobertura e com o arquivo do ponto de quem cobriu. Cada item leva só esse arquivo em
    /// <see cref="ItemPacote.Documentos"/>. Ordem do pacote: nome do colaborador ausente (sem acento), depois a data.
    /// </summary>
    public static async Task<IReadOnlyList<ItemPacote>> CarregarPontosCoberturaAsync(
        MedicaoSolloDbContext db, IReadOnlyCollection<Guid> contratoIds, MesCompetencia mes, CancellationToken ct)
    {
        var contratos = contratoIds.ToList();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
        var registros = await db.RegistrosAusencia.AsNoTracking()
            .Where(r => contratos.Contains(r.ContratoId) && !r.Excluido && r.HouveCobertura
                        && (r.Status == StatusRegistroAusencia.Registrado || r.Status == StatusRegistroAusencia.Confirmado)
                        && r.DataInicio <= fim && r.DataFim >= inicio
                        && db.ArquivosImportados.Any(a => a.RegistroAusenciaId == r.Id && !a.Excluido && a.PontoCobertura))
            .ToListAsync(ct);
        if (registros.Count == 0)
        {
            return [];
        }

        var idsColaboradores = registros.Select(r => r.ColaboradorId)
            .Concat(registros.Where(r => r.SubstitutoId is not null).Select(r => r.SubstitutoId!.Value))
            .Distinct()
            .ToList();
        var colaboradores = await db.Colaboradores.AsNoTracking()
            .Where(c => idsColaboradores.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);
        var idsCargos = colaboradores.Values.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        var cargos = await db.Cargos.AsNoTracking().Where(c => idsCargos.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var idsRegistros = registros.Select(r => r.Id).ToList();
        var pontos = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.RegistroAusenciaId != null && idsRegistros.Contains(a.RegistroAusenciaId.Value) && !a.Excluido && a.PontoCobertura)
            .Select(a => new { RegistroId = a.RegistroAusenciaId!.Value, a.Id, a.CaminhoStorage, a.TamanhoBytes })
            .ToListAsync(ct);
        var documentos = pontos.ToLookup(
            a => a.RegistroId,
            a => new DocumentoPacote(a.Id, a.CaminhoStorage, Path.GetExtension(a.CaminhoStorage), a.TamanhoBytes, RotuloPontoCobertura));

        return PacoteDia28.Montar(mes, registros, colaboradores, cargos, documentos, pontos.Select(p => p.RegistroId).ToHashSet())
            .Where(i => i.TemDocumento)
            .ToList();
    }
}
