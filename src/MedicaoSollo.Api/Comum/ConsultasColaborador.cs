using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

public static class ConsultasColaborador
{
    /// <summary>
    /// <see cref="ColaboradorRefDto"/> dos ids informados (nulos são ignorados), numa consulta só.
    /// Quem devolve isso num GET precisa de <c>[Auditar(..., RegistrarLeitura = true)]</c> (regra 8 do CLAUDE.md).
    /// </summary>
    public static async Task<Dictionary<Guid, ColaboradorRefDto>> ColaboradoresRefAsync(
        this MedicaoSolloDbContext db, IEnumerable<Guid?> ids, CancellationToken ct)
    {
        var distintos = ids.Where(id => id is not null).Select(id => id!.Value).Distinct().ToList();
        if (distintos.Count == 0)
        {
            return new Dictionary<Guid, ColaboradorRefDto>();
        }

        var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => distintos.Contains(c.Id)).ToListAsync(ct);
        return colaboradores.ToDictionary(c => c.Id, c => c.ParaRef());
    }

    public static ColaboradorRefDto? Ref(this Dictionary<Guid, ColaboradorRefDto> refs, Guid? id) =>
        id is { } valor ? refs.GetValueOrDefault(valor) : null;
}
