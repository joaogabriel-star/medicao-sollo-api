using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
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
    /// Linhas paginadas. Filtros ?q=, ?cargoId=, ?comPendencia=true, ?comGlosa=true, ?regra=R01; ?sort= (padrão
    /// "-semaforo", depois nome). Para quem não vê os valores (Sollo restrita), filtrar ou ordenar por glosa ou
    /// totalPosto dá 403: a ordem ou o recorte revelariam o resultado da conferência.
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}/medicao")]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    [ProducesResponseType<PaginaDto<LinhaMedicaoDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PaginaDto<LinhaMedicaoDto>>> Listar(
        Guid id,
        [FromQuery] string? q,
        [FromQuery] Guid? cargoId,
        [FromQuery] bool? comPendencia,
        [FromQuery] bool? comGlosa,
        [FromQuery] RegraId? regra,
        [FromQuery] string? sort,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var chave = string.IsNullOrWhiteSpace(sort) ? "semaforo" : sort.Trim().TrimStart('-');
        if (!ConsultasLinhasMedicao.ChavesOrdenacao.Contains(chave))
        {
            return ErroDeValidacao([("sort", $"Ordenação inválida. Use: {string.Join(", ", ConsultasLinhasMedicao.ChavesOrdenacao)} (com \"-\" para decrescente).")]);
        }

        var restringir = await db.RestringeValoresSolloAsync(competencia.ContratoId, ct);
        var visiveis = competencia.ValoresVisiveisPara(PerfilUsuario, restringir);
        if (!visiveis && (comGlosa == true || ConsultasLinhasMedicao.ChavesComValores.Contains(chave)))
        {
            return Proibido("A glosa e o total do posto ficam restritos à Sollo até a competência ser fechada.");
        }

        var (pagina, tamanho) = Paginacao.Normalizar(page, pageSize);
        var linhas = await db.LinhasAsync(id, visiveis, colaboradorId: null, ct);
        var filtradas = ConsultasLinhasMedicao.Filtrar(
            linhas, new FiltroMedicao(q, cargoId, comPendencia == true, comGlosa == true, regra));
        var ordenadas = ConsultasLinhasMedicao.Ordenar(filtradas, sort)!;

        var itens = ordenadas.Skip((pagina - 1) * tamanho).Take(tamanho).Select(l => l.Dto).ToList();
        return Ok(new PaginaDto<LinhaMedicaoDto>(itens, pagina, tamanho, ordenadas.Count));
    }

    /// <summary>
    /// Visão completa do colaborador no mês (T06): linha, cartão, dias, ocorrências, coberturas, anexos, páginas
    /// anexas, pendências e ajustes. Cartão sem linha (R14) vem com linha null; 404 só sem linha e sem cartão. Mesmas restrições da
    /// Sollo das outras leituras; páginas anexas só para quem pode vê-las (<c>solloOperaEnvio</c>, regra 10).
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}/colaboradores/{colaboradorId:guid}")]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "colaboradorId")]
    [ProducesResponseType<ColaboradorCompetenciaDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ColaboradorCompetenciaDto>> ObterColaborador(Guid id, Guid colaboradorId, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var (restringir, solloOperaEnvio) = await db.ParametrosDeFaseAsync(competencia.ContratoId, ct);
        var dto = await db.MontarAsync(
            competencia, colaboradorId,
            competencia.ValoresVisiveisPara(PerfilUsuario, restringir),
            OperacaoEnvio.PodeVerVinculosEPaginas(PerfilUsuario, solloOperaEnvio),
            ct);

        return dto is null ? NaoEncontrado("Colaborador nesta competência") : Ok(dto);
    }

    /// <summary>
    /// v0.8: um item por dia de ausência de cada titular, com o resultado calculado na leitura. Filtros ?resultado=,
    /// ?q= (nome), ?cargoId=, ?data=. Ordem: Pendente, Glosa, SemGlosa; dentro de cada grupo, data e nome. Lista simples.
    /// Todos os perfis; <c>valorGlosa</c> null para quem tem os valores restritos (regra 9 do CLAUDE.md). O filtro por
    /// resultado continua permitido: o resultado (com a explicação) é fato da conferência que a Sollo precisa ver para
    /// responder; o valor é que fica restrito.
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}/ausencias")]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    [ProducesResponseType<List<AusenciaDiaDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<AusenciaDiaDto>>> ListarAusencias(
        Guid id,
        [FromQuery] ResultadoAusencia? resultado,
        [FromQuery] string? q,
        [FromQuery] Guid? cargoId,
        [FromQuery] DateOnly? data,
        CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var restringir = await db.RestringeValoresSolloAsync(competencia.ContratoId, ct);
        var dias = await db.AusenciasAsync(competencia, competencia.ValoresVisiveisPara(PerfilUsuario, restringir), null, ct);
        return Ok(ConsultasAusencias.Ordenar(ConsultasAusencias.Filtrar(dias, new FiltroAusencias(resultado, q, cargoId, data))));
    }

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
