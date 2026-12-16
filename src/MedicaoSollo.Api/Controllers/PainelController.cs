using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/04 4-G, Painel do mês (T04), A F: status, linha do tempo, etapas com contagens e o fechamento. Só contagens e
/// valores do mês (nenhum dado de colaborador): sem auditoria de leitura.
/// </summary>
public sealed class PainelController(MedicaoSolloDbContext db) : ApiControllerBase
{
    [HttpGet("api/v1/competencias/{id:guid}/painel")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [ProducesResponseType<PainelMesDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PainelMesDto>> DaCompetencia(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new { c.ContratoId, c.Mes })
            .SingleOrDefaultAsync(ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        return Ok(await db.PainelAsync(competencia.ContratoId, MesCompetencia.Parse(competencia.Mes), PerfilUsuario, ct));
    }

    /// <summary>Pelo mês, no contrato do usuário: <c>competencia</c> null se o mês ainda não tem. 400 (mês) → 422.</summary>
    [HttpGet("api/v1/painel")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [ProducesResponseType<PainelMesDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PainelMesDto>> DoMes([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroDeValidacao([("mes", "Use o formato AAAA-MM, por exemplo 2026-11.")]);
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        return Ok(await db.PainelAsync(contratoId, m, PerfilUsuario, ct));
    }
}
