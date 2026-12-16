using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao;
using MedicaoSollo.Infrastructure.Pendencias;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.4. Lista, criação, detalhe e as transições enviar e iniciar-conferencia (etapa 2).
/// As demais transições chegam na etapa 4; a máquina de estados já está no domínio.
/// </summary>
public sealed class CompetenciasController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    [HttpGet("api/v1/contratos/{contratoId:guid}/competencias")]
    public async Task<ActionResult<IReadOnlyList<CompetenciaResumoDto>>> Listar(Guid contratoId, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId))
        {
            return NaoEncontrado("Contrato");
        }

        var competencias = await db.Competencias
            .AsNoTracking()
            .Where(c => c.ContratoId == contratoId)
            .OrderByDescending(c => c.Mes)
            .ToListAsync(ct);

        var ids = competencias.Select(c => c.Id).ToList();
        var contagens = await ContarPendenciasAsync(ids, ct);
        var totais = await db.TotaisAsync(ids, ct);
        var (restringir, solloOperaEnvio) = await db.ParametrosDeFaseAsync(contratoId, ct);

        return Ok(competencias
            .Select(c => new CompetenciaResumoDto(
                c.Id,
                c.Mes,
                c.Status,
                c.AcoesPermitidas(PerfilUsuario, solloOperaEnvio),
                Totais(c, restringir, totais),
                contagens.GetValueOrDefault(c.Id, SemPendencias),
                c.AtualizadaEm,
                !c.ValoresVisiveisPara(PerfilUsuario, restringir)))
            .ToList());
    }

    /// <summary>
    /// Cria a competência em Rascunho. O F G sempre; a Sollo só com solloOperaEnvio (v0.7, revisão de 03/12).
    /// 409 se o mês já existir no contrato.
    /// </summary>
    [HttpPost("api/v1/contratos/{contratoId:guid}/competencias")]
    [Authorize(Policy = Politicas.OperarEnvio)]
    [Auditar("Competencia")]
    [ProducesResponseType<CompetenciaDetalheDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CompetenciaDetalheDto>> Criar(Guid contratoId, CriarCompetenciaRequest requisicao, CancellationToken ct)
    {
        if (!PodeAcessarContrato(contratoId) || !await db.Contratos.AnyAsync(c => c.Id == contratoId, ct))
        {
            return NaoEncontrado("Contrato");
        }

        if (await ExigirOperacaoEnvioAsync(db, contratoId, ct) is { } proibido)
        {
            return proibido;
        }

        if (!MesCompetencia.TryParse(requisicao.Mes, out var mes))
        {
            return ErroDeValidacao([("mes", "Use o formato AAAA-MM, por exemplo 2026-09.")]);
        }

        var mesTexto = mes.ToString();
        if (await ExisteAsync(contratoId, mesTexto, ct))
        {
            return Conflito($"A competência {mesTexto} já existe neste contrato.");
        }

        var competencia = Competencia.Criar(contratoId, mes, UsuarioId, tempo.GetUtcNow());
        db.Competencias.Add(competencia);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Duas requisições ao mesmo tempo: o índice único (contrato, mês) barra a segunda.
            if (await ExisteAsync(contratoId, mesTexto, ct))
            {
                return Conflito($"A competência {mesTexto} já existe neste contrato.");
            }

            throw;
        }

        AuditarEntidadeCriada(competencia.Id);
        var detalhe = await MontarDetalheAsync(competencia.Id, ct);
        // 201 com o detalhe e Location: /api/v1/competencias/{id} (docs/02 seção 3.4).
        return Created($"/api/v1/competencias/{competencia.Id}", detalhe);
    }

    /// <summary>
    /// Detalhe. Auditado também na leitura (cláusula 11.10): desde a v0.7 os arquivos trazem o colaborador
    /// (nome e CPF mascarado) do anexo.
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}")]
    [Auditar("Competencia", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<CompetenciaDetalheDto>> Obter(Guid id, CancellationToken ct)
    {
        var detalhe = await MontarDetalheAsync(id, ct);
        return detalhe is null ? NaoEncontrado("Competência") : Ok(detalhe);
    }

    /// <summary>
    /// Rascunho → Enviada (docs/02 seção 3.4). Ordem das respostas: 404 → 403 → 409 (status) → 422 → 200.
    /// 422 quando não há processamento, o último teve erro de layout (D9) ou os arquivos vigentes mudaram depois dele.
    /// Vínculos ainda sem confirmação NÃO bloqueiam o envio (decisão de 04/12).
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/enviar")]
    [Authorize(Policy = Politicas.OperarEnvio)]
    [Auditar("Competencia", ParametroId = "id")]
    [ProducesResponseType<CompetenciaDetalheDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<CompetenciaDetalheDto>> Enviar(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        if (await ExigirOperacaoEnvioAsync(db, competencia.ContratoId, ct) is { } proibido)
        {
            return proibido;
        }

        var solloOperaEnvio = await db.SolloOperaEnvioAsync(competencia.ContratoId, ct);
        if (!MaquinaEstadosCompetencia.PodeExecutar(competencia.Status, PerfilUsuario, AcaoCompetencia.Enviar, solloOperaEnvio))
        {
            return Conflito($"A competência está em {competencia.Status}. Só é possível enviar em Rascunho.");
        }

        if (await MotivoParaNaoEnviarAsync(id, ct) is { } motivo)
        {
            return Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Regra de negócio violada", detail: motivo);
        }

        competencia.Executar(AcaoCompetencia.Enviar, PerfilUsuario, solloOperaEnvio, UsuarioId, tempo.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Ok(await MontarDetalheAsync(id, ct));
    }

    /// <summary>Enviada → EmConferencia. Só O F G (a Sollo e a Leitura recebem 403 pela policy). 409 fora de Enviada.</summary>
    [HttpPost("api/v1/competencias/{id:guid}/iniciar-conferencia")]
    [Authorize(Policy = Politicas.Coseg)]
    [Auditar("Competencia", ParametroId = "id")]
    [ProducesResponseType<CompetenciaDetalheDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CompetenciaDetalheDto>> IniciarConferencia(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var solloOperaEnvio = await db.SolloOperaEnvioAsync(competencia.ContratoId, ct);
        if (!MaquinaEstadosCompetencia.PodeExecutar(competencia.Status, PerfilUsuario, AcaoCompetencia.IniciarConferencia, solloOperaEnvio))
        {
            return Conflito($"A competência está em {competencia.Status}. Só é possível iniciar a conferência em Enviada.");
        }

        competencia.Executar(AcaoCompetencia.IniciarConferencia, PerfilUsuario, solloOperaEnvio, UsuarioId, tempo.GetUtcNow());
        await db.SaveChangesAsync(ct);
        return Ok(await MontarDetalheAsync(id, ct));
    }

    /// <summary>
    /// docs/04 4-G, Etapa 5: fecha o mês (só o Admin; a política deixa A F entrar para o 403 vir com texto). Condições:
    /// ponto importado, conferência sem pendentes e a medição do mês gerada; com bloqueio, só forçando, com motivo
    /// (gravado no histórico, nunca no log). Antes, as pendências do mês são atualizadas uma última vez. Ordem: 404 → 403
    /// (não é Admin) → 409 <c>STATUS_INVALIDO</c> → 409 <c>FECHAMENTO_BLOQUEADO</c> (+ <c>bloqueios</c>, sem forçar) → 400
    /// <c>motivo</c> (forçando: 10 a 1.000 caracteres). 200 com o painel do mês.
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/fechar")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Competencia", ParametroId = "id")]
    [ProducesResponseType<PainelMesDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<PainelMesDto>> Fechar(
        Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] FecharCompetenciaRequest? corpo, CancellationToken ct)
    {
        var competencia = await db.Competencias.SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        if (!FechamentoMes.PapelPermite(PerfilUsuario))
        {
            return Proibido("Só o Admin fecha o mês.");
        }

        if (!FechamentoMes.StatusPermite(competencia.Status))
        {
            return Conflito($"A competência está em {competencia.Status} e não pode ser fechada.", CodigoStatusInvalido);
        }

        var mes = MesCompetencia.Parse(competencia.Mes);
        await AtualizacaoPendenciasMes.SincronizarAsync(db, competencia.ContratoId, mes, null, UsuarioId, tempo.GetUtcNow(), ct);
        var bloqueios = await db.BloqueiosFechamentoAsync(competencia.ContratoId, mes, ct);
        var forcado = bloqueios.Count > 0 && corpo?.Forcar == true;
        if (bloqueios.Count > 0 && !forcado)
        {
            return Conflito(
                "O mês ainda não pode ser fechado: " + string.Join(", ", bloqueios) + ". O Admin pode fechar mesmo assim (forcar=true, com motivo).",
                CodigoFechamentoBloqueado,
                ("bloqueios", bloqueios));
        }

        var motivo = corpo?.Motivo?.Trim() ?? string.Empty;
        if (forcado && motivo.Length is < FechamentoMes.MotivoMinimo or > FechamentoMes.MotivoMaximo)
        {
            return ErroDeValidacao([("motivo",
                $"Informe o motivo de fechar com bloqueio, com {FechamentoMes.MotivoMinimo} a {FechamentoMes.MotivoMaximo} caracteres.")]);
        }

        competencia.FecharMes(PerfilUsuario, UsuarioId, tempo.GetUtcNow(), forcado, forcado ? motivo : null);
        await db.SaveChangesAsync(ct);

        if (forcado)
        {
            HttpContext.Items[FiltroAuditoria.ChaveAcao] = "Competência: fechar o mês (forçado, motivo registrado no histórico)";
        }

        AuditarDetalhes(new { mes = competencia.Mes, forcado, bloqueios, motivoTamanho = forcado ? motivo.Length : 0 });
        return Ok(await db.PainelAsync(competencia.ContratoId, mes, PerfilUsuario, ct));
    }

    public const string CodigoStatusInvalido = "STATUS_INVALIDO";
    public const string CodigoFechamentoBloqueado = "FECHAMENTO_BLOQUEADO";

    /// <summary>Texto do 422 do "enviar", ou null se o envio pode seguir.</summary>
    private async Task<string?> MotivoParaNaoEnviarAsync(Guid competenciaId, CancellationToken ct)
    {
        var ultimo = await db.Processamentos.AsNoTracking()
            .Where(p => p.CompetenciaId == competenciaId)
            .OrderByDescending(p => p.ExecutadoEm)
            .FirstOrDefaultAsync(ct);
        if (ultimo is null)
        {
            return "Processe a planilha e o PDF de ponto antes de enviar.";
        }

        if (!ultimo.Sucesso)
        {
            return "O último processamento teve erro de layout. Corrija os arquivos e processe de novo antes de enviar.";
        }

        var vigentes = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.CompetenciaId == competenciaId && a.Vigente && !a.Excluido &&
                        (a.Tipo == TipoArquivo.PlanilhaMedicao || a.Tipo == TipoArquivo.PontoPdf))
            .Select(a => new { a.Id, a.Tipo })
            .ToListAsync(ct);
        var planilha = vigentes.SingleOrDefault(a => a.Tipo == TipoArquivo.PlanilhaMedicao)?.Id;
        var pdf = vigentes.SingleOrDefault(a => a.Tipo == TipoArquivo.PontoPdf)?.Id;
        return planilha != ultimo.ArquivoPlanilhaId || pdf != ultimo.ArquivoPontoId
            ? "Os arquivos mudaram depois do último processamento. Processe de novo."
            : null;
    }

    private static readonly ContagemPendenciasDto SemPendencias = new(0, 0, 0);

    private Task<bool> ExisteAsync(Guid contratoId, string mes, CancellationToken ct) =>
        db.Competencias.AnyAsync(c => c.ContratoId == contratoId && c.Mes == mes, ct);

    /// <summary>
    /// Totais (valor cheio, faturável, glosa) somados das LinhaMedicao (C01–C02); null sem linhas ("não processada").
    /// Com restringirValoresSollo ligado, para a Sollo antes de Fechada é sempre nulo, porque
    /// glosa = valorCheio − totalFaturavel (docs/02 seção 3.7).
    /// </summary>
    private TotaisCompetenciaDto? Totais(
        Competencia competencia, bool restringirValoresSollo, IReadOnlyDictionary<Guid, TotaisCompetenciaDto> totais)
    {
        if (!competencia.ValoresVisiveisPara(PerfilUsuario, restringirValoresSollo))
        {
            return null;
        }

        return totais.GetValueOrDefault(competencia.Id);
    }

    private async Task<Dictionary<Guid, ContagemPendenciasDto>> ContarPendenciasAsync(List<Guid> competenciaIds, CancellationToken ct)
    {
        if (competenciaIds.Count == 0)
        {
            return new Dictionary<Guid, ContagemPendenciasDto>();
        }

        var grupos = await db.Pendencias
            .AsNoTracking()
            .Where(p => competenciaIds.Contains(p.CompetenciaId))
            .GroupBy(p => new { p.CompetenciaId, p.Status })
            .Select(g => new { g.Key.CompetenciaId, g.Key.Status, Quantidade = g.Count() })
            .ToListAsync(ct);

        return grupos
            .GroupBy(g => g.CompetenciaId)
            .ToDictionary(
                g => g.Key,
                g => new ContagemPendenciasDto(
                    g.Where(x => x.Status == StatusPendencia.Aberta).Sum(x => x.Quantidade),
                    g.Where(x => x.Status == StatusPendencia.Respondida).Sum(x => x.Quantidade),
                    g.Sum(x => x.Quantidade)));
    }

    private async Task<CompetenciaDetalheDto?> MontarDetalheAsync(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias
            .AsNoTracking()
            .Include(c => c.Historico)
            .SingleOrDefaultAsync(c => c.Id == id, ct);

        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return null;
        }

        var perfil = PerfilUsuario;
        var (restringir, solloOperaEnvio) = await db.ParametrosDeFaseAsync(competencia.ContratoId, ct);

        var arquivos = await db.ArquivosImportados
            .AsNoTracking()
            .Where(a => a.CompetenciaId == id && !a.Excluido)
            .OrderBy(a => a.Tipo).ThenBy(a => a.EnviadoEm)
            .ToListAsync(ct);

        var ultimoProcessamento = await db.Processamentos
            .AsNoTracking()
            .Where(p => p.CompetenciaId == id)
            .OrderByDescending(p => p.ExecutadoEm)
            .FirstOrDefaultAsync(ct);

        // B2 (3c-C): só os avisos em aberto; o alvo resolvido na T03 sai da lista (sem reprocessar, nada é gravado).
        if (ultimoProcessamento is { Avisos.Count: > 0 })
        {
            ultimoProcessamento.Avisos = AvisosEmAberto.Filtrar(ultimoProcessamento.Avisos, await db.EstadoAlvosAvisosAsync(id, ct));
        }

        var usuarioIds = competencia.Historico.Select(h => h.UsuarioId)
            .Concat(arquivos.Select(a => a.EnviadoPorId))
            .Concat(ultimoProcessamento is null ? Enumerable.Empty<Guid>() : new[] { ultimoProcessamento.ExecutadoPorId })
            .Distinct()
            .ToList();
        var nomes = await db.Usuarios
            .AsNoTracking()
            .Where(u => usuarioIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        string Nome(Guid usuarioId) => nomes.GetValueOrDefault(usuarioId, "(usuário removido)");
        var colaboradores = await db.ColaboradoresRefAsync(arquivos.Select(a => a.ColaboradorId), ct);

        var contagens = await ContarPendenciasAsync([id], ct);
        var totais = await db.TotaisAsync([id], ct);

        return new CompetenciaDetalheDto(
            competencia.Id,
            competencia.Mes,
            competencia.Status,
            competencia.AcoesPermitidas(perfil, solloOperaEnvio),
            Totais(competencia, restringir, totais),
            contagens.GetValueOrDefault(id, SemPendencias),
            competencia.AtualizadaEm,
            !competencia.ValoresVisiveisPara(perfil, restringir),
            competencia.ContratoId,
            competencia.DiasNoMes,
            competencia.NumeroOficio,
            competencia.NumeroNf,
            competencia.NumeroProcessoSei,
            arquivos.Select(a => a.ParaDto(Nome(a.EnviadoPorId), colaboradores.Ref(a.ColaboradorId))).ToList(),
            UltimoProcessamento: ultimoProcessamento?.ParaDto(Nome(ultimoProcessamento.ExecutadoPorId)),
            Imr: await MontarImrAsync(competencia, perfil, restringir, ct),
            competencia.Historico
                .OrderBy(h => h.Em)
                .Select(h => new HistoricoStatusDto(h.De, h.Para, Nome(h.UsuarioId), h.Em))
                .ToList());
    }

    /// <summary>Resumo do IMR. Oculto para a Sollo antes de Fechada, se o contrato restringir (docs/02 seção 3.7).</summary>
    private async Task<ImrResumoDto?> MontarImrAsync(Competencia competencia, Perfil perfil, bool restringirValoresSollo, CancellationToken ct)
    {
        if (!competencia.ValoresVisiveisPara(perfil, restringirValoresSollo))
        {
            return null;
        }

        var itens = await db.ItensImr.AsNoTracking().Where(i => i.CompetenciaId == competencia.Id).ToListAsync(ct);
        if (itens.Count == 0)
        {
            return null;
        }

        var pontos = itens.Sum(i => i.Subtotal);
        var contrato = await db.Contratos.AsNoTracking().SingleAsync(c => c.Id == competencia.ContratoId, ct);
        return new ImrResumoDto(pontos, contrato.Parametros.DescontoImrPercentual(pontos));
    }
}
