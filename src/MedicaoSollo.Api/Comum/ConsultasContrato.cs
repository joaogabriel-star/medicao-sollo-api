using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

public static class ConsultasContrato
{
    /// <summary>
    /// Parâmetro <c>restringirValoresSollo</c> do contrato (docs/02 v0.6, D24). Alimenta
    /// <c>Competencia.ValoresVisiveisPara</c>. Contrato inexistente conta como <c>false</c>: quem chama já trata o 404.
    /// </summary>
    public static async Task<bool> RestringeValoresSolloAsync(this MedicaoSolloDbContext db, Guid contratoId, CancellationToken ct)
    {
        // Os parâmetros são um jsonb mapeado como objeto: o EF não traduz a leitura de uma propriedade interna em SQL.
        var contrato = await db.Contratos.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contratoId, ct);
        return contrato?.Parametros.RestringirValoresSollo ?? false;
    }
}
