using System.Text.Json;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.5-A: vínculos das linhas da planilha e páginas anexas do PDF único.
/// <list type="bullet">
/// <item>Ler: O F G L sempre; a Sollo só com <c>solloOperaEnvio</c> (403 depois do 404 de contrato).</item>
/// <item>Confirmar, trocar e descartar: O F G, só com a competência em Rascunho, EmSaneamento ou Respondida (409 fora deles).</item>
/// <item>Mensagens de erro nunca citam nome, CPF ou matrícula: só números de linha e de página.</item>
/// </list>
/// </summary>
public sealed class VinculosController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    /// <summary>Os mesmos status em que a T03 fica disponível.</summary>
    private static readonly StatusCompetencia[] StatusQueAceitamDecisao =
        [StatusCompetencia.Rascunho, StatusCompetencia.EmSaneamento, StatusCompetencia.Respondida];

    /// <summary>Linhas da planilha vigente, com o colaborador ligado e as sugestões. Filtro ?status=Sugerido.</summary>
    [HttpGet("api/v1/competencias/{id:guid}/planilha/vinculos")]
    [Authorize(Policy = Politicas.VerVinculos)]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<IReadOnlyList<VinculoLinhaPlanilhaDto>>> ListarVinculos(
        Guid id, [FromQuery] StatusVinculo? status, CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        if (competencia is null)
        {
            return NaoEncontrado("Competência");
        }

        if (await ExigirLeituraAsync(competencia.ContratoId, ct) is { } proibido)
        {
            return proibido;
        }

        var consulta = db.LancamentosPlanilha.AsNoTracking().Where(l => l.CompetenciaId == id);
        if (status is not null)
        {
            consulta = consulta.Where(l => l.StatusVinculo == status);
        }

        var linhas = await consulta.OrderBy(l => l.LinhaPlanilha).ToListAsync(ct);
        var colaboradores = await db.ColaboradoresRefAsync(
            linhas.Select(l => l.ColaboradorId).Concat(linhas.SelectMany(l => l.Sugestoes.Select(s => (Guid?)s.ColaboradorId))), ct);

        return Ok(linhas.Select(l => l.ParaDto(colaboradores)).ToList());
    }

    /// <summary>
    /// Confirma o vínculo da linha e grava o nome da planilha como nome alternativo do colaborador (o mês seguinte
    /// liga sozinho). 422 se o colaborador já estiver confirmado em outra linha da mesma planilha.
    /// </summary>
    [HttpPut("api/v1/competencias/{id:guid}/planilha/vinculos/{vinculoId:guid}")]
    [Authorize(Policy = Politicas.Coseg)]
    [Auditar("LancamentoPlanilha", ParametroId = "vinculoId")]
    [ProducesResponseType<VinculoLinhaPlanilhaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<VinculoLinhaPlanilhaDto>> ConfirmarVinculo(
        Guid id, Guid vinculoId, ConfirmarVinculoRequest corpo, CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        var linha = competencia is null
            ? null
            : await db.LancamentosPlanilha.SingleOrDefaultAsync(l => l.Id == vinculoId && l.CompetenciaId == id, ct);
        if (competencia is null || linha is null)
        {
            return NaoEncontrado("Vínculo");
        }

        if (corpo.ColaboradorId is not { } colaboradorId)
        {
            return ErroDeValidacao([("colaboradorId", "Informe o colaborador.")]);
        }

        if (StatusQueAceitamDecisao.Contains(competencia.Status) is false)
        {
            return Conflito($"A competência está em {competencia.Status}. Vínculos só podem ser alterados em Rascunho, EmSaneamento ou Respondida.");
        }

        var colaborador = await db.Colaboradores.SingleOrDefaultAsync(
            c => c.Id == colaboradorId && c.ContratoId == competencia.ContratoId, ct);
        if (colaborador is null)
        {
            return Regra("O colaborador informado não existe neste contrato.");
        }

        var outraLinha = await db.LancamentosPlanilha.AsNoTracking()
            .Where(l => l.ArquivoId == linha.ArquivoId && l.Id != linha.Id
                        && l.ColaboradorId == colaboradorId && l.StatusVinculo == StatusVinculo.Confirmado)
            .Select(l => (int?)l.LinhaPlanilha)
            .FirstOrDefaultAsync(ct);
        if (outraLinha is { } numero)
        {
            return Regra($"Este colaborador já está confirmado na linha {numero} da mesma planilha.");
        }

        var anterior = new { status = linha.StatusVinculo, colaboradorId = linha.ColaboradorId };
        linha.Confirmar(colaboradorId, UsuarioId, tempo.GetUtcNow());
        colaborador.RegistrarNomeAlternativo(linha.NomeNaPlanilha);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.ColaboradorConfirmadoNaPlanilha))
        {
            // Outra confirmação do mesmo colaborador passou pela checagem acima ao mesmo tempo: o índice barrou esta.
            return Regra("Este colaborador acabou de ser confirmado em outra linha da mesma planilha.");
        }

        AuditarDetalhes(new { anterior, novo = new { status = linha.StatusVinculo, colaboradorId = linha.ColaboradorId } });
        var colaboradores = await db.ColaboradoresRefAsync(
            [linha.ColaboradorId, .. linha.Sugestoes.Select(s => (Guid?)s.ColaboradorId)], ct);
        return Ok(linha.ParaDto(colaboradores));
    }

    /// <summary>
    /// Confirma, numa só transação, as linhas <c>Sugerido</c> com um único candidato de similaridade ≥ ao mínimo e sem
    /// disputa por colaborador (<see cref="SelecaoLote"/>). Grava o nome alternativo e um LogAcesso por linha.
    /// Ordem: 404 → 400 (mínimo fora de 0,70 a 1,00) → 409 (status).
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/planilha/vinculos/confirmar-lote")]
    [Authorize(Policy = Politicas.Coseg)]
    [Auditar("LancamentoPlanilha", ParametroId = "id")]
    [ProducesResponseType<ConfirmarLoteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ConfirmarLoteResponse>> ConfirmarLote(Guid id, ConfirmarLoteRequest corpo, CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        if (competencia is null)
        {
            return NaoEncontrado("Competência");
        }

        if (corpo.MinimoSimilaridade is not { } minimo || minimo < SelecaoLote.MinimoPermitido || minimo > 1m)
        {
            return ErroDeValidacao([("minimoSimilaridade", "Informe um valor de 0,70 a 1,00.")]);
        }

        if (StatusQueAceitamDecisao.Contains(competencia.Status) is false)
        {
            return Conflito($"A competência está em {competencia.Status}. Vínculos só podem ser alterados em Rascunho, EmSaneamento ou Respondida.");
        }

        var linhas = await db.LancamentosPlanilha
            .Where(l => l.CompetenciaId == id && (l.StatusVinculo == StatusVinculo.Sugerido || l.StatusVinculo == StatusVinculo.Confirmado))
            .ToListAsync(ct);
        var jaConfirmados = linhas
            .Where(l => l.StatusVinculo == StatusVinculo.Confirmado && l.ColaboradorId is not null)
            .Select(l => l.ColaboradorId!.Value)
            .ToHashSet();
        var (confirmar, ignorados) = SelecaoLote.Selecionar(linhas, minimo, jaConfirmados);

        var ids = confirmar.Select(c => c.ColaboradorId).ToList();
        var colaboradores = await db.Colaboradores
            .Where(c => c.ContratoId == competencia.ContratoId && ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var agora = tempo.GetUtcNow();
        var acao = $"{Request.Method} /{ControllerContext.ActionDescriptor.AttributeRouteInfo?.Template}";
        foreach (var (linha, colaboradorId) in confirmar)
        {
            var anterior = new { status = linha.StatusVinculo, colaboradorId = linha.ColaboradorId };
            linha.Confirmar(colaboradorId, UsuarioId, agora);
            colaboradores[colaboradorId].RegistrarNomeAlternativo(linha.NomeNaPlanilha);
            db.LogsAcesso.Add(new LogAcesso
            {
                UsuarioId = UsuarioId,
                UsuarioNome = User.ObterNome(),
                Perfil = PerfilUsuario,
                Acao = acao,
                Entidade = "LancamentoPlanilha",
                EntidadeId = linha.Id.ToString(),
                Finalidade = "Confirmação em lote",
                Ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                Em = agora,
                StatusHttp = StatusCodes.Status200OK,
                Detalhes = JsonSerializer.Serialize(
                    new { minimoSimilaridade = minimo, linhaPlanilha = linha.LinhaPlanilha, anterior, novo = new { status = linha.StatusVinculo, colaboradorId } },
                    OpcoesJson),
            });
        }

        try
        {
            await db.SaveChangesAsync(ct); // uma só transação: ou confirma todas, ou nenhuma
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.ColaboradorConfirmadoNaPlanilha))
        {
            return Regra("Um colaborador acabou de ser confirmado em outra linha da mesma planilha. Nada foi confirmado; tente de novo.");
        }

        AuditarDetalhes(new { minimoSimilaridade = minimo, confirmados = confirmar.Count, ignorados });
        return Ok(new ConfirmarLoteResponse(confirmar.Count, ignorados));
    }

    private static readonly JsonSerializerOptions OpcoesJson = new(JsonSerializerDefaults.Web);

    /// <summary>Páginas do PDF único que não são cartão. Filtros ?status= e ?colaboradorId= (dono confirmado ou, sem confirmação, o sugerido).</summary>
    [HttpGet("api/v1/competencias/{id:guid}/paginas-anexas")]
    [Authorize(Policy = Politicas.VerVinculos)]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<IReadOnlyList<PaginaAnexaDto>>> ListarPaginasAnexas(
        Guid id, [FromQuery] StatusVinculo? status, [FromQuery] Guid? colaboradorId, CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        if (competencia is null)
        {
            return NaoEncontrado("Competência");
        }

        if (await ExigirLeituraAsync(competencia.ContratoId, ct) is { } proibido)
        {
            return proibido;
        }

        var consulta = db.PaginasAnexas.AsNoTracking().Where(p => p.CompetenciaId == id);
        if (status is not null)
        {
            consulta = consulta.Where(p => p.Status == status);
        }

        if (colaboradorId is { } dono)
        {
            consulta = consulta.Where(p => p.Status != StatusVinculo.Descartado && (p.ColaboradorId ?? p.ColaboradorSugeridoId) == dono);
        }

        var paginas = await consulta.OrderBy(p => p.PaginaInicial).ToListAsync(ct);
        var colaboradores = await db.ColaboradoresRefAsync(
            paginas.SelectMany(p => new[] { p.ColaboradorId, p.ColaboradorSugeridoId }), ct);

        return Ok(paginas.Select(p => p.ParaDto(colaboradores)).ToList());
    }

    /// <summary>
    /// Confirma (<c>colaboradorId</c>), troca o colaborador ou descarta a página (<c>descartar</c>). A decisão vale para
    /// cada página do item e fica guardada pela chave contrato + SHA-256 do PDF + página: sobrevive ao reprocessamento.
    /// </summary>
    [HttpPut("api/v1/competencias/{id:guid}/paginas-anexas/{paginaId:guid}")]
    [Authorize(Policy = Politicas.Coseg)]
    [Auditar("PaginaAnexa", ParametroId = "paginaId")]
    [ProducesResponseType<PaginaAnexaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<PaginaAnexaDto>> DecidirPaginaAnexa(
        Guid id, Guid paginaId, DecidirPaginaAnexaRequest corpo, CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        var pagina = competencia is null
            ? null
            : await db.PaginasAnexas.SingleOrDefaultAsync(p => p.Id == paginaId && p.CompetenciaId == id, ct);
        if (competencia is null || pagina is null)
        {
            return NaoEncontrado("Página anexa");
        }

        if (corpo.Descartar && corpo.ColaboradorId is not null)
        {
            return ErroDeValidacao([("descartar", "Para descartar, não informe o colaborador.")]);
        }

        if (!corpo.Descartar && corpo.ColaboradorId is null)
        {
            return ErroDeValidacao([("colaboradorId", "Informe o colaborador ou use descartar = true.")]);
        }

        if (StatusQueAceitamDecisao.Contains(competencia.Status) is false)
        {
            return Conflito($"A competência está em {competencia.Status}. Páginas só podem ser decididas em Rascunho, EmSaneamento ou Respondida.");
        }

        if (corpo.ColaboradorId is { } colaboradorId &&
            !await db.Colaboradores.AnyAsync(c => c.Id == colaboradorId && c.ContratoId == competencia.ContratoId, ct))
        {
            return Regra("O colaborador informado não existe neste contrato.");
        }

        var sha256 = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.Id == pagina.ArquivoId)
            .Select(a => a.Sha256)
            .SingleAsync(ct);

        var anterior = new { status = pagina.Status, colaboradorId = pagina.ColaboradorId, tipoAnexo = pagina.TipoAnexo };
        var agora = tempo.GetUtcNow();
        if (corpo.Descartar)
        {
            pagina.Descartar(UsuarioId, agora);
        }
        else
        {
            pagina.Confirmar(corpo.ColaboradorId!.Value, corpo.TipoAnexo, UsuarioId, agora);
        }

        await GravarDecisoesAsync(competencia.ContratoId, sha256, pagina, ct);
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new { anterior, novo = new { status = pagina.Status, colaboradorId = pagina.ColaboradorId, tipoAnexo = pagina.TipoAnexo } });
        var colaboradores = await db.ColaboradoresRefAsync([pagina.ColaboradorId, pagina.ColaboradorSugeridoId], ct);
        return Ok(pagina.ParaDto(colaboradores));
    }

    /// <summary>Cria ou atualiza a decisão de cada página do item (chave: contrato + SHA-256 do PDF + página).</summary>
    private async Task GravarDecisoesAsync(Guid contratoId, string sha256, PaginaAnexa item, CancellationToken ct)
    {
        var numeros = item.Paginas.ToList();
        var existentes = await db.DecisoesPaginasAnexas
            .Where(d => d.ContratoId == contratoId && d.Sha256Pdf == sha256 && numeros.Contains(d.Pagina))
            .ToDictionaryAsync(d => d.Pagina, ct);

        foreach (var numero in numeros)
        {
            if (!existentes.TryGetValue(numero, out var decisao))
            {
                decisao = new DecisaoPaginaAnexa(contratoId, sha256, numero);
                db.DecisoesPaginasAnexas.Add(decisao);
            }

            decisao.Registrar(item);
        }
    }

    private async Task<Competencia?> CompetenciaAcessivelAsync(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        return competencia is not null && PodeAcessarContrato(competencia.ContratoId) ? competencia : null;
    }

    /// <summary>Sollo só lê vínculos e páginas com <c>solloOperaEnvio</c> ligado (docs/02 seção 6). Chame depois do 404.</summary>
    private async Task<ObjectResult?> ExigirLeituraAsync(Guid contratoId, CancellationToken ct)
    {
        if (OperacaoEnvio.PodeVerVinculosEPaginas(PerfilUsuario, await db.SolloOperaEnvioAsync(contratoId, ct)))
        {
            return null;
        }

        return Proibido("Neste contrato, os vínculos e as páginas anexas são vistos pela fiscalização (parâmetro solloOperaEnvio desligado).");
    }

    private ObjectResult Regra(string detalhe) =>
        Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Regra de negócio violada", detail: detalhe);
}
