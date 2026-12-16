using System.Globalization;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.8 e docs/04 4-G (T07). Leitura para todos os perfis (menos a preposta); para a Sollo com valores
/// restritos, <c>pontosImr</c> e <c>glosaSugerida</c> vão null.
/// <para>
/// Escrita do fluxo novo (A F): pendência manual, resposta da Sollo registrada pela fiscalização, decisão (uma ou em
/// lote) e reabrir. Competência fechada não muda (409 <c>COMPETENCIA_FECHADA</c>). O log leva ids, status e tamanhos,
/// nunca título, texto, justificativa ou origem.
/// </para>
/// </summary>
public sealed class PendenciasController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    public const string CodigoStatusInvalido = "STATUS_INVALIDO";
    public const string CodigoCompetenciaFechada = "COMPETENCIA_FECHADA";

    /// <summary>
    /// Lista simples, sem paginação. Filtros opcionais; ordem: colaborador, primeira data, regra. <c>fluxo=novo</c>
    /// (4-G): só as regras do fluxo novo e as manuais criadas pelo POST; <c>fluxo=antigo</c>: o resto (processamento do
    /// PDF e observações da planilha).
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}/pendencias")]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<IReadOnlyList<PendenciaDto>>> Listar(
        Guid id,
        [FromQuery] StatusPendencia? status,
        [FromQuery] RegraId? regra,
        [FromQuery] Guid? colaboradorId,
        [FromQuery] Severidade? severidade,
        [FromQuery] string? fluxo,
        CancellationToken ct)
    {
        if (fluxo is not (null or "novo" or "antigo"))
        {
            return ErroDeValidacao([("fluxo", "Use novo ou antigo.")]);
        }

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

        var automaticas = RegrasFluxoMensal.Automaticas.ToList();
        if (fluxo == "novo")
        {
            consulta = consulta.Where(p => automaticas.Contains(p.Regra) || (p.Regra == RegraId.Manual && p.LinhaPlanilha == null));
        }
        else if (fluxo == "antigo")
        {
            consulta = consulta.Where(p => !automaticas.Contains(p.Regra) && !(p.Regra == RegraId.Manual && p.LinhaPlanilha == null));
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

    /// <summary>
    /// Pendência manual (docs/02 3.8, body de 09/12): <c>regra: "Manual"</c>, sem chave (a atualização automática nunca a
    /// toca), na seção escolhida (1 a 4). Ordem: 404 → 409 <c>COMPETENCIA_FECHADA</c> → 400 (natureza, título, texto,
    /// seção, datas) → 422 (colaborador fora do contrato). 201 com o PendenciaDto.
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/pendencias")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Pendencia")]
    [ProducesResponseType<PendenciaDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<PendenciaDto>> Criar(Guid id, [FromBody] CriarPendenciaRequest? corpo, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        if (Competencia.EstaFechadaOuAlem(competencia.Status))
        {
            return Fechada();
        }

        var erros = new List<(string, string)>();
        NaturezaPendencia? natureza = Enum.TryParse<NaturezaPendencia>(corpo?.Natureza?.Trim(), ignoreCase: false, out var n)
                                      && Enum.IsDefined(n) && !int.TryParse(corpo!.Natureza, out _)
            ? n
            : null;
        if (natureza is null)
        {
            erros.Add(("natureza", "Informe a natureza: Comprovada, Indicio ou Esclarecimento."));
        }

        var titulo = corpo?.Titulo?.Trim() ?? string.Empty;
        if (titulo.Length == 0 || titulo.Length > RegrasDecisaoPendencia.TamanhoMaximoTitulo)
        {
            erros.Add(("titulo", $"Informe o título, com até {RegrasDecisaoPendencia.TamanhoMaximoTitulo} caracteres."));
        }

        var texto = corpo?.Texto?.Trim() ?? string.Empty;
        if (texto.Length == 0 || texto.Length > PendenciaInteracao.TamanhoMaximoTexto)
        {
            erros.Add(("texto", $"Informe o texto, com até {PendenciaInteracao.TamanhoMaximoTexto} caracteres."));
        }

        if (corpo?.SecaoOficio is not (>= 1 and <= 4))
        {
            erros.Add(("secaoOficio", "Use uma seção do ofício de 1 a 4."));
        }

        var datas = new List<DateOnly>();
        foreach (var data in corpo?.Datas ?? [])
        {
            if (DateOnly.TryParseExact(data?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            {
                datas.Add(d);
            }
            else
            {
                erros.Add(("datas", "Use datas no formato AAAA-MM-DD."));
                break;
            }
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        if (corpo!.ColaboradorId is { } colaboradorId
            && !await db.Colaboradores.AnyAsync(c => c.Id == colaboradorId && c.ContratoId == competencia.ContratoId, ct))
        {
            return Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Regra de negócio violada",
                detail: "O colaborador informado não é do contrato desta competência.");
        }

        var agora = tempo.GetUtcNow();
        var pendencia = new Pendencia
        {
            CompetenciaId = competencia.Id,
            Regra = RegraId.Manual,
            Severidade = Severidade.Pendencia,
            Status = StatusPendencia.Aberta,
            ColaboradorId = corpo.ColaboradorId,
            Datas = datas.Distinct().Order().ToList(),
            Titulo = titulo,
            Texto = texto,
            SecaoOficio = corpo.SecaoOficio!.Value,
            Natureza = natureza!.Value,
            CriadaEm = agora,
            AtualizadaEm = agora,
        };
        db.Pendencias.Add(pendencia);
        await db.SaveChangesAsync(ct);

        AuditarEntidadeCriada(pendencia.Id);
        AuditarDetalhes(new
        {
            competenciaId = competencia.Id,
            secaoOficio = pendencia.SecaoOficio,
            natureza = pendencia.Natureza.ToString(),
            datas = pendencia.Datas.Count,
            comColaborador = pendencia.ColaboradorId is not null,
            tamanhoTexto = texto.Length, // nunca o título nem o texto
        });
        var dto = (await db.ParaDtoAsync([pendencia], true, ct))[0];
        return Created($"/api/v1/pendencias/{pendencia.Id}", dto);
    }

    /// <summary>
    /// docs/04 4-G: a fiscalização registra a resposta da Sollo (a Sollo não tem acesso), com a data em que chegou e a
    /// origem (opcional). <c>Aberta</c> → <c>Respondida</c>; numa <c>Respondida</c>, acrescenta. Ordem: 404 → 409
    /// (competência fechada; status fora de Aberta e Respondida) → 400 (texto, data, origem).
    /// </summary>
    [HttpPost("api/v1/pendencias/{pendenciaId:guid}/resposta-sollo")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Pendencia", ParametroId = "pendenciaId")]
    public async Task<ActionResult<PendenciaDto>> RespostaSollo(Guid pendenciaId, [FromBody] RespostaSolloRequest? corpo, CancellationToken ct)
    {
        var (pendencia, problema) = await CarregarParaEscritaAsync(pendenciaId, ct);
        if (problema is not null)
        {
            return problema;
        }

        if (!RegrasDecisaoPendencia.PodeResponder(pendencia!.Status))
        {
            return Conflito($"A pendência está {pendencia.Status}: reabra antes de registrar outra resposta.", CodigoStatusInvalido);
        }

        var erros = new List<(string, string)>();
        var texto = corpo?.Texto?.Trim() ?? string.Empty;
        if (texto.Length == 0 || texto.Length > PendenciaInteracao.TamanhoMaximoTexto)
        {
            erros.Add(("texto", $"Informe o texto da resposta, com até {PendenciaInteracao.TamanhoMaximoTexto} caracteres."));
        }

        if (!DateOnly.TryParseExact(corpo?.RecebidaEm?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var recebidaEm))
        {
            erros.Add(("recebidaEm", "Informe a data em que a resposta chegou, no formato AAAA-MM-DD."));
        }

        var origem = string.IsNullOrWhiteSpace(corpo?.Origem) ? null : corpo.Origem.Trim();
        if (origem is { Length: > PendenciaInteracao.TamanhoMaximoOrigem })
        {
            erros.Add(("origem", $"A origem pode ter até {PendenciaInteracao.TamanhoMaximoOrigem} caracteres."));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var anterior = pendencia.Status;
        var agora = tempo.GetUtcNow();
        db.PendenciaInteracoes.Add(Interacao(pendencia.Id, TipoInteracaoPendencia.RespostaSollo, texto, agora, recebidaEm, origem));
        pendencia.Status = StatusPendencia.Respondida;
        pendencia.AtualizadaEm = agora;
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new { statusAnterior = anterior.ToString(), status = pendencia.Status.ToString(), tamanhoTexto = texto.Length, comOrigem = origem is not null });
        return Ok(await DtoAsync(pendencia.Id, ct));
    }

    /// <summary>
    /// docs/02 3.8: <c>Sanada</c>, <c>Mantida</c> ou <c>AceitaPelaFiscalizacao</c> (justificativa obrigatória nas duas
    /// últimas), a partir de Aberta ou Respondida. A justificativa fica na conversa (tipo <c>Decisao</c>). Ordem: 404 →
    /// 409 (competência fechada; status) → 400.
    /// </summary>
    [HttpPost("api/v1/pendencias/{pendenciaId:guid}/decisao")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Pendencia", ParametroId = "pendenciaId")]
    public async Task<ActionResult<PendenciaDto>> Decidir(Guid pendenciaId, [FromBody] DecisaoPendenciaRequest? corpo, CancellationToken ct)
    {
        var (pendencia, problema) = await CarregarParaEscritaAsync(pendenciaId, ct);
        if (problema is not null)
        {
            return problema;
        }

        if (!RegrasDecisaoPendencia.PodeDecidir(pendencia!.Status))
        {
            return Conflito($"A pendência está {pendencia.Status} e não pode ser decidida.", CodigoStatusInvalido);
        }

        var (decisao, justificativa, erros) = LerDecisao(corpo?.Decisao, corpo?.Justificativa);
        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var anterior = pendencia.Status;
        Aplicar(pendencia, decisao!.Value, justificativa, tempo.GetUtcNow());
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new { statusAnterior = anterior.ToString(), status = pendencia.Status.ToString(), tamanhoJustificativa = justificativa?.Length ?? 0 });
        return Ok(await DtoAsync(pendencia.Id, ct));
    }

    /// <summary>
    /// A mesma decisão para várias pendências da competência, tudo ou nada. Ordem: 404 (competência, ou id que não é
    /// dela) → 409 (competência fechada; alguma fora de Aberta e Respondida, com <c>pendenciaIds</c>) → 400.
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/pendencias/decisao-lote")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Competencia", ParametroId = "id")]
    public async Task<ActionResult<DecisaoLoteDto>> DecidirLote(Guid id, [FromBody] DecisaoLoteRequest? corpo, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var ids = (corpo?.PendenciaIds ?? []).Distinct().ToList();
        List<Pendencia> pendencias = ids.Count == 0
            ? []
            : await db.Pendencias.Where(p => p.CompetenciaId == id && ids.Contains(p.Id)).ToListAsync(ct);
        if (pendencias.Count != ids.Count)
        {
            return NaoEncontrado("Pendência");
        }

        if (Competencia.EstaFechadaOuAlem(competencia.Status))
        {
            return Fechada();
        }

        var invalidas = pendencias.Where(p => !RegrasDecisaoPendencia.PodeDecidir(p.Status)).Select(p => p.Id).ToList();
        if (invalidas.Count > 0)
        {
            return Conflito("Há pendência fora de Aberta e Respondida. Nada foi gravado.", CodigoStatusInvalido, ("pendenciaIds", invalidas));
        }

        var (decisao, justificativa, erros) = LerDecisao(corpo?.Decisao, corpo?.Justificativa);
        if (ids.Count == 0)
        {
            erros.Insert(0, ("pendenciaIds", "Informe ao menos uma pendência."));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var agora = tempo.GetUtcNow();
        foreach (var pendencia in pendencias)
        {
            Aplicar(pendencia, decisao!.Value, justificativa, agora);
        }

        await db.SaveChangesAsync(ct);
        AuditarDetalhes(new { decididas = pendencias.Count, status = decisao!.Value.ToString(), tamanhoJustificativa = justificativa?.Length ?? 0 });
        return Ok(new DecisaoLoteDto(pendencias.Count));
    }

    /// <summary>docs/02 3.8: volta a <c>Aberta</c>, com justificativa (fica na conversa). Ordem: 404 → 409 → 400.</summary>
    [HttpPost("api/v1/pendencias/{pendenciaId:guid}/reabrir")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Pendencia", ParametroId = "pendenciaId")]
    public async Task<ActionResult<PendenciaDto>> Reabrir(Guid pendenciaId, [FromBody] ReabrirPendenciaRequest? corpo, CancellationToken ct)
    {
        var (pendencia, problema) = await CarregarParaEscritaAsync(pendenciaId, ct);
        if (problema is not null)
        {
            return problema;
        }

        if (!RegrasDecisaoPendencia.PodeReabrir(pendencia!.Status))
        {
            return Conflito($"A pendência está {pendencia.Status}: só se reabre uma pendência decidida.", CodigoStatusInvalido);
        }

        var justificativa = corpo?.Justificativa?.Trim() ?? string.Empty;
        if (justificativa.Length == 0 || justificativa.Length > RegrasDecisaoPendencia.TamanhoMaximoJustificativa)
        {
            return ErroDeValidacao([("justificativa", $"Informe a justificativa, com até {RegrasDecisaoPendencia.TamanhoMaximoJustificativa} caracteres.")]);
        }

        var anterior = pendencia.Status;
        var agora = tempo.GetUtcNow();
        db.PendenciaInteracoes.Add(Interacao(pendencia.Id, TipoInteracaoPendencia.Reabertura, justificativa, agora));
        pendencia.Status = StatusPendencia.Aberta;
        pendencia.AtualizadaEm = agora;
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new { statusAnterior = anterior.ToString(), status = pendencia.Status.ToString(), tamanhoJustificativa = justificativa.Length });
        return Ok(await DtoAsync(pendencia.Id, ct));
    }

    // ------------------------------------------------------------------ apoio

    private ObjectResult Fechada() => Conflito("A competência está fechada: as pendências não mudam mais.", CodigoCompetenciaFechada);

    private async Task<(Pendencia? Pendencia, ActionResult? Problema)> CarregarParaEscritaAsync(Guid pendenciaId, CancellationToken ct)
    {
        var pendencia = await db.Pendencias.SingleOrDefaultAsync(p => p.Id == pendenciaId, ct);
        var competencia = pendencia is null
            ? null
            : await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == pendencia.CompetenciaId, ct);
        if (pendencia is null || competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return (null, NaoEncontrado("Pendência"));
        }

        return Competencia.EstaFechadaOuAlem(competencia.Status) ? (null, Fechada()) : (pendencia, null);
    }

    private static (StatusPendencia? Decisao, string? Justificativa, List<(string, string)> Erros) LerDecisao(string? decisaoTexto, string? justificativaTexto)
    {
        var erros = new List<(string, string)>();
        var decisao = RegrasDecisaoPendencia.Decisao(decisaoTexto);
        if (decisao is null)
        {
            erros.Add(("decisao", "Use Sanada, Mantida ou AceitaPelaFiscalizacao."));
        }

        var justificativa = string.IsNullOrWhiteSpace(justificativaTexto) ? null : justificativaTexto.Trim();
        if (justificativa is { Length: > RegrasDecisaoPendencia.TamanhoMaximoJustificativa })
        {
            erros.Add(("justificativa", $"A justificativa pode ter até {RegrasDecisaoPendencia.TamanhoMaximoJustificativa} caracteres."));
        }
        else if (decisao is { } d && RegrasDecisaoPendencia.ExigeJustificativa(d) && justificativa is null)
        {
            erros.Add(("justificativa", "Informe a justificativa (obrigatória em Mantida e AceitaPelaFiscalizacao)."));
        }

        return (decisao, justificativa, erros);
    }

    private void Aplicar(Pendencia pendencia, StatusPendencia decisao, string? justificativa, DateTimeOffset agora)
    {
        db.PendenciaInteracoes.Add(Interacao(pendencia.Id, TipoInteracaoPendencia.Decisao, justificativa ?? string.Empty, agora));
        pendencia.Status = decisao;
        pendencia.AtualizadaEm = agora;
    }

    private PendenciaInteracao Interacao(
        Guid pendenciaId, TipoInteracaoPendencia tipo, string texto, DateTimeOffset agora, DateOnly? recebidaEm = null, string? origem = null) => new()
    {
        PendenciaId = pendenciaId,
        AutorId = UsuarioId,
        Perfil = PerfilUsuario,
        Texto = texto,
        Em = agora,
        Tipo = tipo,
        RecebidaEm = recebidaEm,
        Origem = origem,
    };

    private async Task<PendenciaDto> DtoAsync(Guid pendenciaId, CancellationToken ct)
    {
        var pendencia = await db.Pendencias.AsNoTracking().Include(p => p.Interacoes).SingleAsync(p => p.Id == pendenciaId, ct);
        return (await db.ParaDtoAsync([pendencia], true, ct))[0];
    }
}
