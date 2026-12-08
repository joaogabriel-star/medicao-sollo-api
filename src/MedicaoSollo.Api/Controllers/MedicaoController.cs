using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seções 3.7 (medição) e 3.10 (IMR, só leitura; o PUT manual é da etapa 4).
/// Leitura para todos os perfis, com a restrição de valores da Sollo (regra 9 do CLAUDE.md).
/// </summary>
public sealed class MedicaoController(MedicaoSolloDbContext db) : ApiControllerBase
{
    /// <summary>
    /// Totais, por cargo e por regra. Para a Sollo, antes de Fechada e com <c>restringirValoresSollo</c>, responde 403:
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

        return Ok(await db.TotaisMedicaoAsync(id, ct));
    }

    /// <summary>
    /// Itens do IMR, pontos, faixa e desconto (C06). O F G L sempre; a Sollo segue a mesma regra dos outros valores
    /// da conferência: 403 antes de Fechada só quando o contrato restringe (D24); com o padrão, vê como os demais.
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}/imr")]
    [ProducesResponseType<ImrDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ImrDto>> ObterImr(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var restringir = await db.RestringeValoresSolloAsync(competencia.ContratoId, ct);
        if (!competencia.ValoresVisiveisPara(PerfilUsuario, restringir))
        {
            return Proibido("O IMR fica restrito à Sollo até a competência ser fechada.");
        }

        return Ok(await db.ImrAsync(competencia, ct));
    }
}
