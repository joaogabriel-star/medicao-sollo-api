using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>docs/02 seção 3.12. Só para o Gestor.</summary>
[Route("api/v1/auditoria")]
[Authorize(Policy = Politicas.SomenteGestor)]
public sealed class AuditoriaController(MedicaoSolloDbContext db) : ApiControllerBase
{
    /// <summary>
    /// LogAcesso com filtros. <paramref name="de"/> e <paramref name="ate"/> são datas (AAAA-MM-DD)
    /// no fuso de Brasília, e <paramref name="ate"/> é inclusivo (o dia inteiro).
    /// Ordem: mais recente primeiro.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PaginaDto<LogAcessoDto>>> Listar(
        [FromQuery] Guid? usuarioId,
        [FromQuery] string? entidade,
        [FromQuery] DateOnly? de,
        [FromQuery] DateOnly? ate,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        if (de is not null && ate is not null && de > ate)
        {
            return ErroDeValidacao([("de", "A data inicial não pode ser posterior à data final ('ate').")]);
        }

        var (pagina, tamanho) = Paginacao.Normalizar(page, pageSize);
        var consulta = db.LogsAcesso.AsNoTracking().AsQueryable();

        if (usuarioId is not null)
        {
            consulta = consulta.Where(l => l.UsuarioId == usuarioId);
        }

        if (!string.IsNullOrWhiteSpace(entidade))
        {
            consulta = consulta.Where(l => l.Entidade == entidade);
        }

        if (de is not null)
        {
            var inicio = Datas.InicioDoDiaUtc(de.Value);
            consulta = consulta.Where(l => l.Em >= inicio);
        }

        if (ate is not null)
        {
            var fim = Datas.InicioDoDiaUtc(ate.Value.AddDays(1));
            consulta = consulta.Where(l => l.Em < fim);
        }

        var total = await consulta.CountAsync(ct);
        var itens = await consulta
            .OrderByDescending(l => l.Em)
            .Skip((pagina - 1) * tamanho)
            .Take(tamanho)
            .Select(l => new LogAcessoDto(l.Id, l.UsuarioNome, l.Perfil, l.Acao, l.Entidade, l.EntidadeId, l.Finalidade, l.Ip, l.Em))
            .ToListAsync(ct);

        return Ok(new PaginaDto<LogAcessoDto>(itens, pagina, tamanho, total));
    }
}
