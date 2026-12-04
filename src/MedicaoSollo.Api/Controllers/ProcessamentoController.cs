using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.6: <c>POST /competencias/{id}/processar</c>, síncrono, passos 1 a 3 na etapa 2.
/// Ordem das respostas: 404 (competência de outro contrato) → 403 (Sollo com <c>solloOperaEnvio</c> desligado) →
/// 409 (status que não permite processar) → 422 (falta a planilha ou o PDF vigente) → 200 com o resultado.
/// Erro de layout NÃO é erro HTTP: volta 200 com <c>sucesso = false</c> e a lista em <c>errosLayout</c>.
/// </summary>
public sealed class ProcessamentoController(MedicaoSolloDbContext db, ProcessadorCompetencia processador, TimeProvider tempo)
    : ApiControllerBase
{
    [HttpPost("api/v1/competencias/{id:guid}/processar")]
    [Authorize(Policy = Politicas.OperarEnvio)]
    [Auditar("Competencia", ParametroId = "id")]
    [ProducesResponseType<ResultadoProcessamentoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ResultadoProcessamentoDto>> Processar(Guid id, CancellationToken ct)
    {
        // Rastreada: Executar atualiza "atualizadaEm", gravado junto com o processamento.
        var competencia = await db.Competencias.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        if (await ExigirOperacaoEnvioAsync(db, competencia.ContratoId, ct) is { } proibido)
        {
            return proibido;
        }

        // Daqui em diante o perfil pode processar; se a máquina recusar, é o status (409).
        var solloOperaEnvio = await db.SolloOperaEnvioAsync(competencia.ContratoId, ct);
        if (!MaquinaEstadosCompetencia.PodeExecutar(competencia.Status, PerfilUsuario, AcaoCompetencia.Processar, solloOperaEnvio))
        {
            return Conflito($"A competência está em {competencia.Status}. Só é possível processar em Rascunho, EmSaneamento ou Respondida.");
        }

        var vigentes = await db.ArquivosImportados
            .AsNoTracking()
            .Where(a => a.CompetenciaId == id && a.Vigente && !a.Excluido &&
                        (a.Tipo == TipoArquivo.PlanilhaMedicao || a.Tipo == TipoArquivo.PontoPdf))
            .ToListAsync(ct);
        var planilha = vigentes.SingleOrDefault(a => a.Tipo == TipoArquivo.PlanilhaMedicao);
        var pdf = vigentes.SingleOrDefault(a => a.Tipo == TipoArquivo.PontoPdf);
        if (planilha is null || pdf is null)
        {
            var faltam = new[] { planilha is null ? "a planilha de medição" : null, pdf is null ? "o PDF de ponto" : null }
                .OfType<string>();
            return Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Regra de negócio violada",
                detail: $"Para processar, envie antes {string.Join(" e ", faltam)}.");
        }

        competencia.Executar(AcaoCompetencia.Processar, PerfilUsuario, solloOperaEnvio, UsuarioId, tempo.GetUtcNow());

        var executor = new ExecutorProcessamento(
            UsuarioId,
            User.ObterNome(),
            PerfilUsuario,
            $"{Request.Method} /{ControllerContext.ActionDescriptor.AttributeRouteInfo?.Template}",
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido");
        var processamento = await processador.ProcessarAsync(competencia, planilha, pdf, executor, ct);

        HttpContext.Items[FiltroAuditoria.ChaveFinalidade] = "Processamento";
        AuditarDetalhes(new { processamentoId = processamento.Id, processamento.Sucesso, processamento.DuracaoMs });
        return Ok(processamento.ParaDto(executor.UsuarioNome));
    }
}
