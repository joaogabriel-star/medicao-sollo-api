using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.7. Nesta etapa existe só o /medicao/totais, para valer a restrição de valores
/// da Sollo desde já. As linhas e a visão do colaborador chegam na etapa 3.
/// </summary>
public sealed class MedicaoController(MedicaoSolloDbContext db) : ApiControllerBase
{
    /// <summary>
    /// Totais e contagens por cargo. Para a Sollo, antes de Fechada, responde 403:
    /// o total faturável permitiria deduzir a glosa (docs/02 seção 3.7).
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}/medicao/totais")]
    [ProducesResponseType<TotaisMedicaoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<TotaisMedicaoDto>> ObterTotais(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var restringir = await db.RestringeValoresSolloAsync(competencia.ContratoId, ct);
        if (!competencia.ValoresVisiveisPara(PerfilUsuario, restringir))
        {
            return Proibido("Os totais da medição ficam restritos à Sollo até a competência ser fechada.");
        }

        // Etapa 3: preencher a partir das LinhaMedicao (C01–C02).
        return Ok(new TotaisMedicaoDto(null, []));
    }
}
