using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>docs/02 seção 3.2.</summary>
[Route("api/v1/contratos")]
public sealed class ContratosController(MedicaoSolloDbContext db) : ApiControllerBase
{
    /// <summary>Contratos a que o usuário tem acesso.</summary>
    [HttpGet]
    [AcessoPreposta] // D35: sem dado de colaborador; o front carrega o contrato depois do login
    public async Task<ActionResult<IReadOnlyList<ContratoDto>>> Listar(CancellationToken ct)
    {
        var ids = ContratoIdsUsuario.ToList();
        var contratos = await db.Contratos
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .OrderBy(c => c.Numero)
            .ToListAsync(ct);

        return Ok(contratos.Select(c => c.ParaDto(PerfilUsuario)).ToList());
    }

    [HttpGet("{contratoId:guid}")]
    [AcessoPreposta]
    public async Task<ActionResult<ContratoDto>> Obter(Guid contratoId, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var contrato = await db.Contratos.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contratoId, ct);
        return contrato is null ? NaoEncontrado("Contrato") : Ok(contrato.ParaDto(PerfilUsuario));
    }

    [HttpGet("{contratoId:guid}/parametros")]
    [Authorize(Policy = Politicas.CosegELeitura)]
    public async Task<ActionResult<ParametrosDto>> ObterParametros(Guid contratoId, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var contrato = await db.Contratos.AsNoTracking().SingleOrDefaultAsync(c => c.Id == contratoId, ct);
        return contrato is null ? NaoEncontrado("Contrato") : Ok(contrato.Parametros.ParaDto());
    }

    /// <summary>Atualiza os parâmetros. O LogAcesso guarda o valor antigo e o novo.</summary>
    [HttpPut("{contratoId:guid}/parametros")]
    [Authorize(Policy = Politicas.SomenteGestor)]
    [Auditar("Contrato", ParametroId = "contratoId")]
    public async Task<ActionResult<ParametrosDto>> AtualizarParametros(Guid contratoId, ParametrosDto parametros, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var contrato = await db.Contratos.SingleOrDefaultAsync(c => c.Id == contratoId, ct);
        if (contrato is null)
        {
            return NaoEncontrado("Contrato");
        }

        var novos = parametros.ParaDominio();
        var erros = novos.Validar().ToList();

        var cargosDoContrato = await db.Cargos
            .Where(c => c.ContratoId == contratoId)
            .Select(c => c.Id)
            .ToListAsync(ct);
        foreach (var cargoId in novos.CargosSemCoberturaFerias.Where(id => !cargosDoContrato.Contains(id)))
        {
            erros.Add(("cargosSemCoberturaFerias", $"O cargo {cargoId} não pertence a este contrato."));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var anteriores = contrato.Parametros.ParaDto();
        contrato.AtualizarParametros(novos);
        await db.SaveChangesAsync(ct);

        var atualizados = contrato.Parametros.ParaDto();
        AuditarDetalhes(new { anterior = anteriores, novo = atualizados });
        return Ok(atualizados);
    }
}
