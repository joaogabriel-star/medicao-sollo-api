using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

public static class ConsultasContrato
{
    /// <summary>
    /// Parâmetro <c>restringirValoresSollo</c> do contrato (docs/02 v0.6, D24). Alimenta
    /// <c>Competencia.ValoresVisiveisPara</c>. Contrato inexistente conta como <c>false</c>: quem chama já trata o 404.
    /// </summary>
    public static async Task<bool> RestringeValoresSolloAsync(this MedicaoSolloDbContext db, Guid contratoId, CancellationToken ct) =>
        (await ParametrosDeFaseAsync(db, contratoId, ct)).RestringirValoresSollo;

    /// <summary>
    /// Parâmetro <c>solloOperaEnvio</c> do contrato (docs/02 v0.7, revisão de 03/12). Alimenta
    /// <c>OperacaoEnvio.Permitida</c> e o <c>acoesPermitidas</c>. Contrato inexistente conta como <c>false</c>.
    /// </summary>
    public static async Task<bool> SolloOperaEnvioAsync(this MedicaoSolloDbContext db, Guid contratoId, CancellationToken ct) =>
        (await ParametrosDeFaseAsync(db, contratoId, ct)).SolloOperaEnvio;

    /// <summary>Os dois parâmetros que dependem da fase/visibilidade, numa consulta só.</summary>
    public static async Task<(bool RestringirValoresSollo, bool SolloOperaEnvio)> ParametrosDeFaseAsync(
        this MedicaoSolloDbContext db, Guid contratoId, CancellationToken ct)
    {
        // Os parâmetros são um jsonb mapeado como objeto: o EF não traduz a leitura de uma propriedade interna em SQL.
        var contrato = await db.Contratos.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contratoId, ct);
        return contrato is null
            ? (false, false)
            : (contrato.Parametros.RestringirValoresSollo, contrato.Parametros.SolloOperaEnvio);
    }
}
