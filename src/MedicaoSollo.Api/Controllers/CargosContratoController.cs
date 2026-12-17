using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// D35: cargos dos contratos do usuário (M1, para a admissão) com a tabela de valores do contrato (docs/04 4-B, M2).
/// As rotas antigas do docs/02 3.3 (<c>/contratos/{id}/cargos</c>, com vigência) continuam no <see cref="CargosController"/>.
/// </summary>
public sealed class CargosContratoController(MedicaoSolloDbContext db) : ApiControllerBase
{
    /// <summary>
    /// <c>{ id, nome, valorPosto, remuneracao, vaDia }[]</c>, por nome sem acento. Os valores só vêm para Admin e Fiscalização
    /// (o servidor decide; a Preposta recebe null).
    /// </summary>
    [HttpGet("api/v1/cargos")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    public async Task<ActionResult<IReadOnlyList<CargoValoresDto>>> Listar(CancellationToken ct)
    {
        var contratos = ContratoIdsUsuario.ToList();
        var cargos = await db.Cargos.AsNoTracking()
            .Where(c => contratos.Contains(c.ContratoId))
            .ToListAsync(ct);

        var veValores = VeValores(PerfilUsuario);

        // Ordem pelo nome sem acento, aqui e não no banco (a ordenação do Postgres depende da collation).
        return Ok(cargos
            .OrderBy(c => TextoNormalizado.Normalizar(c.Nome), StringComparer.Ordinal)
            .ThenBy(c => c.Id)
            .Select(c => ParaDto(c, veValores))
            .ToList());
    }

    /// <summary>
    /// Substitui os dois valores do cargo (sem vigência) e, se vier, o VA por dia (4-H; ausente mantém). Ordem: 404 (cargo
    /// fora dos contratos) → 400 (faltando, zero ou negativo; VA negativo). O log guarda o valor anterior e o novo (são do
    /// contrato, não de pessoa).
    /// </summary>
    [HttpPut("api/v1/cargos/{cargoId:guid}/valores")]
    [Authorize(Policy = Politicas.PapelAdmin)]
    [Auditar("Cargo", ParametroId = "cargoId")]
    [ProducesResponseType<CargoValoresDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CargoValoresDto>> DefinirValores(Guid cargoId, ValoresCargoRequest corpo, CancellationToken ct)
    {
        var cargo = await db.Cargos.SingleOrDefaultAsync(c => c.Id == cargoId, ct);
        if (cargo is null || !PodeAcessarContrato(cargo.ContratoId))
        {
            return NaoEncontrado("Cargo");
        }

        var erros = new List<(string, string)>();
        if (corpo.ValorPosto is not > 0m)
        {
            erros.Add(("valorPosto", "Informe um valor maior que zero."));
        }

        if (corpo.Remuneracao is not > 0m)
        {
            erros.Add(("remuneracao", "Informe um valor maior que zero."));
        }

        if (corpo.VaDia < 0m)
        {
            erros.Add(("vaDia", "O VA por dia não pode ser negativo."));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var anterior = new { valorPosto = cargo.ValorPostoContrato, remuneracao = cargo.RemuneracaoContrato, vaDia = cargo.VaDiaContrato };
        cargo.DefinirValoresContrato(corpo.ValorPosto!.Value, corpo.Remuneracao!.Value);
        if (corpo.VaDia is { } vaDia)
        {
            cargo.DefinirVaDiaContrato(vaDia);
        }

        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new
        {
            anterior,
            novo = new { valorPosto = cargo.ValorPostoContrato, remuneracao = cargo.RemuneracaoContrato, vaDia = cargo.VaDiaContrato },
        });
        return Ok(ParaDto(cargo, veValores: true));
    }

    /// <summary>docs/04 4-B: só Admin e Fiscalização veem a tabela de valores (e o VA por dia, 4-H).</summary>
    internal static bool VeValores(Perfil perfil) => Papeis.De(perfil) is Papel.Admin or Papel.Fiscalizacao;

    private static CargoValoresDto ParaDto(Cargo c, bool veValores) =>
        new(c.Id, c.Nome, veValores ? c.ValorPostoContrato : null, veValores ? c.RemuneracaoContrato : null,
            veValores ? c.VaDiaContrato : null);
}
