using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>docs/02 seção 3.3 (cargos).</summary>
[Route("api/v1/contratos/{contratoId:guid}/cargos")]
public sealed class CargosController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    /// <summary>Cargos com o valor vigente e os requisitos.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<CargoDto>>> Listar(Guid contratoId, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var cargos = await db.Cargos
            .AsNoTracking()
            .Include(c => c.Valores)
            .Where(c => c.ContratoId == contratoId)
            .OrderBy(c => c.Nome)
            .ToListAsync(ct);

        var hoje = tempo.HojeEmBrasilia();
        return Ok(cargos.Select(c => c.ParaDto(hoje)).ToList());
    }

    /// <summary>Nova vigência de valores. Encerra automaticamente a anterior.</summary>
    [HttpPost("{cargoId:guid}/valores")]
    [Authorize(Policy = Politicas.SomenteGestor)]
    [Auditar("ValorCargo", ParametroId = "cargoId")]
    public async Task<ActionResult<CargoDto>> NovaVigencia(Guid contratoId, Guid cargoId, NovoValorCargoRequest requisicao, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var erros = new List<(string, string)>();
        if (requisicao.ValorPosto <= 0m)
        {
            erros.Add(("valorPosto", "Deve ser maior que zero."));
        }

        if (requisicao.Remuneracao <= 0m)
        {
            erros.Add(("remuneracao", "Deve ser maior que zero."));
        }

        if (requisicao.VaDia < 0m)
        {
            erros.Add(("vaDia", "Não pode ser negativo."));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var cargo = await db.Cargos
            .Include(c => c.Valores)
            .SingleOrDefaultAsync(c => c.Id == cargoId && c.ContratoId == contratoId, ct);
        if (cargo is null)
        {
            return NaoEncontrado("Cargo");
        }

        var anterior = cargo.Valores.MaxBy(v => v.VigenciaInicio);
        // Regra de domínio (ex.: vigência que começa antes da última) vira 422 pelo ManipuladorExcecoes.
        var novo = cargo.DefinirNovaVigencia(requisicao.ValorPosto, requisicao.Remuneracao, requisicao.VaDia, requisicao.VigenteDesde);
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new
        {
            anterior = anterior is null ? null : new { anterior.ValorPosto, anterior.Remuneracao, anterior.VaDia, anterior.VigenciaInicio, anterior.VigenciaFim },
            novo = new { novo.ValorPosto, novo.Remuneracao, novo.VaDia, novo.VigenciaInicio },
        });

        // O docs/02 diz "devolve o CargoDto atualizado" e não pede 201 nem Location.
        return Ok(cargo.ParaDto(tempo.HojeEmBrasilia()));
    }

    /// <summary>Atualiza os requisitos (Anexo I).</summary>
    [HttpPut("{cargoId:guid}/requisitos")]
    [Authorize(Policy = Politicas.SomenteGestor)]
    [Auditar("Cargo", ParametroId = "cargoId")]
    public async Task<ActionResult<CargoDto>> AtualizarRequisitos(Guid contratoId, Guid cargoId, RequisitosCargoDto requisitos, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var cargo = await db.Cargos
            .Include(c => c.Valores)
            .SingleOrDefaultAsync(c => c.Id == cargoId && c.ContratoId == contratoId, ct);
        if (cargo is null)
        {
            return NaoEncontrado("Cargo");
        }

        var anteriores = cargo.Requisitos.ParaDto();
        cargo.AtualizarRequisitos(requisitos.ParaDominio());
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new { anterior = anteriores, novo = cargo.Requisitos.ParaDto() });
        return Ok(cargo.ParaDto(tempo.HojeEmBrasilia()));
    }
}
