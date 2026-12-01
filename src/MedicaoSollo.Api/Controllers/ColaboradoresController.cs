using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.3 (colaboradores). Todo acesso aqui devolve dados pessoais,
/// então toda chamada, inclusive GET, gera LogAcesso (cláusula 11.10).
/// </summary>
public sealed class ColaboradoresController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    /// <summary>Lista com busca (?q=nome-ou-matricula) e filtros (?cargoId=, ?ativo=). Paginada.</summary>
    [HttpGet("api/v1/contratos/{contratoId:guid}/colaboradores")]
    [Authorize(Policy = Politicas.CosegELeitura)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    public async Task<ActionResult<PaginaDto<ColaboradorDto>>> Listar(
        Guid contratoId,
        [FromQuery] string? q,
        [FromQuery] Guid? cargoId,
        [FromQuery] bool? ativo,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        [FromQuery] string? sort,
        CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var (pagina, tamanho) = Paginacao.Normalizar(page, pageSize);
        var consulta = db.Colaboradores.AsNoTracking().Where(c => c.ContratoId == contratoId);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var termoNome = TextoNormalizado.Normalizar(q);
            var termoMatricula = TextoNormalizado.LimparEspacos(q);
            consulta = consulta.Where(c => c.NomeNormalizado.Contains(termoNome) || c.Matriculas.Contains(termoMatricula));
        }

        if (cargoId is not null)
        {
            consulta = consulta.Where(c => c.CargoAtualId == cargoId);
        }

        if (ativo is not null)
        {
            var hoje = tempo.HojeEmBrasilia();
            consulta = ativo.Value
                ? consulta.Where(c => c.Demissao == null || c.Demissao >= hoje)
                : consulta.Where(c => c.Demissao != null && c.Demissao < hoje);
        }

        consulta = sort switch
        {
            "-nome" => consulta.OrderByDescending(c => c.NomeNormalizado),
            "admissao" => consulta.OrderBy(c => c.Admissao).ThenBy(c => c.NomeNormalizado),
            "-admissao" => consulta.OrderByDescending(c => c.Admissao).ThenBy(c => c.NomeNormalizado),
            _ => consulta.OrderBy(c => c.NomeNormalizado),
        };

        var total = await consulta.CountAsync(ct);
        var colaboradores = await consulta.Skip((pagina - 1) * tamanho).Take(tamanho).ToListAsync(ct);
        var cargos = await CarregarCargosAsync(colaboradores, ct);

        var itens = colaboradores.Select(c => c.ParaDto(CargoDe(c, cargos))).ToList();
        return Ok(new PaginaDto<ColaboradorDto>(itens, pagina, tamanho, total));
    }

    /// <summary>Detalhe, com qualificações e histórico de matrículas.</summary>
    [HttpGet("api/v1/colaboradores/{colaboradorId:guid}")]
    [Authorize(Policy = Politicas.CosegELeitura)]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "colaboradorId")]
    public async Task<ActionResult<ColaboradorDto>> Obter(Guid colaboradorId, CancellationToken ct)
    {
        var colaborador = await db.Colaboradores.AsNoTracking().SingleOrDefaultAsync(c => c.Id == colaboradorId, ct);
        if (colaborador is null || !PodeAcessarContrato(colaborador.ContratoId))
        {
            return NaoEncontrado("Colaborador");
        }

        var cargos = await CarregarCargosAsync([colaborador], ct);
        return Ok(colaborador.ParaDto(CargoDe(colaborador, cargos)));
    }

    /// <summary>Atualiza as qualificações comprovadas (usadas pela R07).</summary>
    [HttpPut("api/v1/colaboradores/{colaboradorId:guid}/qualificacoes")]
    [Authorize(Policy = Politicas.Coseg)]
    [Auditar("Colaborador", ParametroId = "colaboradorId")]
    public async Task<ActionResult<ColaboradorDto>> AtualizarQualificacoes(Guid colaboradorId, QualificacoesDto qualificacoes, CancellationToken ct)
    {
        var colaborador = await db.Colaboradores.SingleOrDefaultAsync(c => c.Id == colaboradorId, ct);
        if (colaborador is null || !PodeAcessarContrato(colaborador.ContratoId))
        {
            return NaoEncontrado("Colaborador");
        }

        var anteriores = colaborador.Qualificacoes.ParaDto();
        colaborador.AtualizarQualificacoes(qualificacoes.ParaDominio());
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new { anterior = anteriores, novo = colaborador.Qualificacoes.ParaDto() });
        var cargos = await CarregarCargosAsync([colaborador], ct);
        return Ok(colaborador.ParaDto(CargoDe(colaborador, cargos)));
    }

    private async Task<Dictionary<Guid, Cargo>> CarregarCargosAsync(IReadOnlyCollection<Colaborador> colaboradores, CancellationToken ct)
    {
        var ids = colaboradores.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, Cargo>();
        }

        return await db.Cargos.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
    }

    private static Cargo? CargoDe(Colaborador colaborador, Dictionary<Guid, Cargo> cargos) =>
        colaborador.CargoAtualId is { } id && cargos.TryGetValue(id, out var cargo) ? cargo : null;
}
