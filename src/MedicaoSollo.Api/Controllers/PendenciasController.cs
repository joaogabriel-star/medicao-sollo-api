using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.8, só leitura (criação manual, interações, decisão, ciente e reabrir são da etapa 4).
/// Todos os perfis leem; para a Sollo com valores restritos, <c>pontosImr</c> e <c>glosaSugerida</c> vão null.
/// </summary>
public sealed class PendenciasController(MedicaoSolloDbContext db) : ApiControllerBase
{
    /// <summary>Lista simples, sem paginação. Filtros opcionais; ordem: colaborador, primeira data, regra.</summary>
    [HttpGet("api/v1/competencias/{id:guid}/pendencias")]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<IReadOnlyList<PendenciaDto>>> Listar(
        Guid id,
        [FromQuery] StatusPendencia? status,
        [FromQuery] RegraId? regra,
        [FromQuery] Guid? colaboradorId,
        [FromQuery] Severidade? severidade,
        CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var consulta = db.Pendencias.AsNoTracking().Include(p => p.Interacoes).Where(p => p.CompetenciaId == id);
        if (status is not null)
        {
            consulta = consulta.Where(p => p.Status == status);
        }

        if (regra is not null)
        {
            consulta = consulta.Where(p => p.Regra == regra);
        }

        if (colaboradorId is not null)
        {
            consulta = consulta.Where(p => p.ColaboradorId == colaboradorId);
        }

        if (severidade is not null)
        {
            consulta = consulta.Where(p => p.Severidade == severidade);
        }

        var pendencias = await consulta.AsSplitQuery().ToListAsync(ct);
        var restringir = await db.RestringeValoresSolloAsync(competencia.ContratoId, ct);
        return Ok(await db.ParaDtoAsync(pendencias, competencia.ValoresVisiveisPara(PerfilUsuario, restringir), ct));
    }

    /// <summary>Detalhe com as interações. Pendência de competência de outro contrato → 404.</summary>
    [HttpGet("api/v1/pendencias/{pendenciaId:guid}")]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "pendenciaId")]
    public async Task<ActionResult<PendenciaDto>> Obter(Guid pendenciaId, CancellationToken ct)
    {
        var pendencia = await db.Pendencias.AsNoTracking().Include(p => p.Interacoes).SingleOrDefaultAsync(p => p.Id == pendenciaId, ct);
        var competencia = pendencia is null
            ? null
            : await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == pendencia.CompetenciaId, ct);
        if (pendencia is null || competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Pendência");
        }

        var restringir = await db.RestringeValoresSolloAsync(competencia.ContratoId, ct);
        var dtos = await db.ParaDtoAsync([pendencia], competencia.ValoresVisiveisPara(PerfilUsuario, restringir), ct);
        return Ok(dtos[0]);
    }
}
