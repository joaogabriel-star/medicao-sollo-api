using System.Text.Json;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;
using SituacaoDocumentos = MedicaoSollo.Infrastructure.Conferencia.SituacaoDocumentos;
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

        var observacoes = await db.ObservacoesOficioAsync(id, ct);
        return Ok(linhas.Select(l => l.ParaDto(colaboradores, observacoes)).ToList());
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
        return Ok(await DtoAsync(linha, ct));
    }

    /// <summary>
    /// 3c-B (docs/02 3.5-A): anota a linha para o ofício. Texto preenchido cria (ou atualiza) a pendência manual
    /// <see cref="ObservacaoOficio"/> (Esclarecimento, seção 2, "Linha {n} da planilha"); <c>null</c> a remove.
    /// Ordem: 404 → 400 (texto vazio ou acima de 2.000 caracteres) → 409 (status da competência) → 409 (a pendência já
    /// saiu de <c>Aberta</c>: a Sollo pode ter respondido, então não se edita nem se remove). Recalcula os "nomes
    /// pendentes" do último processamento. O log guarda a linha, a ação e o tamanho do texto, nunca o texto.
    /// </summary>
    [HttpPut("api/v1/competencias/{id:guid}/planilha/vinculos/{vinculoId:guid}/observacao")]
    [Authorize(Policy = Politicas.Coseg)]
    [Auditar("LancamentoPlanilha", ParametroId = "vinculoId")]
    [ProducesResponseType<VinculoLinhaPlanilhaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<VinculoLinhaPlanilhaDto>> AnotarParaOficio(
        Guid id, Guid vinculoId, ObservacaoOficioRequest corpo, CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        var linha = competencia is null
            ? null
            : await db.LancamentosPlanilha.AsNoTracking().SingleOrDefaultAsync(l => l.Id == vinculoId && l.CompetenciaId == id, ct);
        if (competencia is null || linha is null)
        {
            return NaoEncontrado("Vínculo");
        }

        var texto = corpo.Texto?.Trim();
        if (corpo.Texto is not null && (string.IsNullOrEmpty(texto) || texto.Length > ObservacaoOficio.MaximoCaracteres))
        {
            return ErroDeValidacao([("texto", "Informe o texto (até 2.000 caracteres) ou envie null para remover a anotação.")]);
        }

        if (StatusQueAceitamDecisao.Contains(competencia.Status) is false)
        {
            return Conflito($"A competência está em {competencia.Status}. Anotações só podem ser feitas em Rascunho, EmSaneamento ou Respondida.");
        }

        var existente = await db.Observacoes(id)
            .Where(p => p.LinhaPlanilha == linha.LinhaPlanilha)
            .OrderByDescending(p => p.CriadaEm)
            .FirstOrDefaultAsync(ct);
        if (existente is not null && existente.Status != StatusPendencia.Aberta)
        {
            return Conflito(
                $"A anotação da linha {linha.LinhaPlanilha} já está {existente.Status} e não pode mais ser alterada nem removida.");
        }

        var agora = tempo.GetUtcNow();
        string acao;
        Guid? pendenciaId;
        if (texto is null)
        {
            acao = existente is null ? "nada a remover" : "removida";
            pendenciaId = existente?.Id;
            if (existente is not null)
            {
                db.Pendencias.Remove(existente);
            }
        }
        else if (existente is null)
        {
            var nova = ObservacaoOficio.Nova(
                id, linha.LinhaPlanilha, linha.StatusVinculo == StatusVinculo.Confirmado ? linha.ColaboradorId : null, texto, agora);
            db.Pendencias.Add(nova);
            acao = "criada";
            pendenciaId = nova.Id;
        }
        else
        {
            if (existente.Texto != texto)
            {
                existente.Texto = texto;
                existente.AtualizadaEm = agora;
            }

            acao = "atualizada";
            pendenciaId = existente.Id;
        }

        await db.SaveChangesAsync(ct);
        await RecontarNomesPendentesAsync(id, ct);
        AuditarDetalhes(new { linhaPlanilha = linha.LinhaPlanilha, acao, pendenciaId, caracteres = texto?.Length });
        return Ok(await DtoAsync(linha, ct));
    }

    /// <summary>3c-B: "nomes pendentes" do último processamento (se teve sucesso), sem as linhas anotadas.</summary>
    private async Task RecontarNomesPendentesAsync(Guid competenciaId, CancellationToken ct)
    {
        var ultimo = await db.Processamentos
            .Where(p => p.CompetenciaId == competenciaId)
            .OrderByDescending(p => p.ExecutadoEm)
            .FirstOrDefaultAsync(ct);
        if (ultimo is not { Sucesso: true })
        {
            return;
        }

        var linhas = await db.LancamentosPlanilha.AsNoTracking()
            .Where(l => l.CompetenciaId == competenciaId)
            .Select(l => new { l.StatusVinculo, l.LinhaPlanilha })
            .ToListAsync(ct);
        var anotadas = (await db.Observacoes(competenciaId).Select(p => p.LinhaPlanilha!.Value).ToListAsync(ct)).ToHashSet();
        var pendentes = ObservacaoOficio.NomesPendentes(linhas.Select(l => (l.StatusVinculo, l.LinhaPlanilha)), anotadas);
        if (ultimo.Contagens.LinhasPlanilhaPendentes != pendentes)
        {
            ultimo.Contagens.LinhasPlanilhaPendentes = pendentes;
            await db.SaveChangesAsync(ct);
        }
    }

    /// <summary>O DTO da linha com os colaboradores e a observação para o ofício.</summary>
    private async Task<VinculoLinhaPlanilhaDto> DtoAsync(LancamentoPlanilha linha, CancellationToken ct)
    {
        var colaboradores = await db.ColaboradoresRefAsync(
            [linha.ColaboradorId, .. linha.Sugestoes.Select(s => (Guid?)s.ColaboradorId)], ct);
        return linha.ParaDto(colaboradores, await db.ObservacoesOficioAsync(linha.CompetenciaId, ct));
    }

    /// <summary>
    /// v0.8 (docs/02 3.5-A): para a linha sem cartão de ponto, cria o colaborador a partir da linha (nome, matrícula,
    /// cargo, admissão e demissão) com o CPF informado e confirma o vínculo, numa só transação (um SaveChanges).
    /// Ordem: 404 → 400 (CPF inválido) → 409 <c>STATUS_INVALIDO</c> → 422 (linha já confirmada, cargo não reconhecido)
    /// → 409 <c>CPF_EXISTENTE</c> (com o <c>colaborador</c> que já tem o CPF). A linha só entra no cálculo no próximo
    /// processamento. O CPF nunca volta na resposta nem vai para o log: só <c>cpfMascarado</c>.
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/planilha/vinculos/{vinculoId:guid}/cadastrar-colaborador")]
    [Authorize(Policy = Politicas.Coseg)]
    [Auditar("Colaborador", ParametroId = "vinculoId")]
    [ProducesResponseType<VinculoLinhaPlanilhaDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<VinculoLinhaPlanilhaDto>> CadastrarColaborador(
        Guid id, Guid vinculoId, CadastrarColaboradorRequest corpo, CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        var linha = competencia is null
            ? null
            : await db.LancamentosPlanilha.SingleOrDefaultAsync(l => l.Id == vinculoId && l.CompetenciaId == id, ct);
        if (competencia is null || linha is null)
        {
            return NaoEncontrado("Vínculo");
        }

        var problemaCpf = Cpf.Validar(corpo.Cpf);
        if (problemaCpf != ProblemaCpf.Nenhum)
        {
            return ErroDeValidacao([("cpf", MensagemCpf(problemaCpf))]);
        }

        if (StatusQueAceitamDecisao.Contains(competencia.Status) is false)
        {
            return Conflito(
                $"A competência está em {competencia.Status}. Vínculos só podem ser alterados em Rascunho, EmSaneamento ou Respondida.",
                CodigoStatusInvalido);
        }

        if (linha.StatusVinculo == StatusVinculo.Confirmado)
        {
            return Regra($"A linha {linha.LinhaPlanilha} já está confirmada. Para trocar o colaborador, use a confirmação de vínculo.");
        }

        var cargo = (await db.Cargos.AsNoTracking().Where(c => c.ContratoId == competencia.ContratoId).ToListAsync(ct))
            .FirstOrDefault(c => c.Corresponde(linha.CargoNaPlanilha));
        if (cargo is null)
        {
            return Regra($"O cargo da linha {linha.LinhaPlanilha} não foi reconhecido entre os cargos do contrato.");
        }

        var digitos = Cpf.Digitos(corpo.Cpf);
        var formatado = Cpf.Formatar(digitos);
        var existente = await db.Colaboradores.AsNoTracking()
            .Where(c => c.ContratoId == competencia.ContratoId && (c.Cpf == formatado || c.Cpf == digitos))
            .FirstOrDefaultAsync(ct);
        if (existente is not null)
        {
            return CpfExistente(existente);
        }

        var colaborador = new Colaborador(competencia.ContratoId, formatado, linha.NomeNaPlanilha, null);
        colaborador.DefinirAdmissaoEDemissao(linha.Admissao, linha.Demissao);
        colaborador.DefinirCargo(cargo.Id);
        if (!string.IsNullOrWhiteSpace(linha.MatriculaNaPlanilha))
        {
            colaborador.RegistrarMatricula(linha.MatriculaNaPlanilha);
        }

        colaborador.RegistrarNomeAlternativo(linha.NomeNaPlanilha);
        db.Colaboradores.Add(colaborador);

        var anterior = new { status = linha.StatusVinculo, colaboradorId = linha.ColaboradorId };
        linha.Confirmar(colaborador.Id, UsuarioId, tempo.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(ct); // colaborador e vínculo juntos: ou os dois, ou nenhum
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.CpfNoContrato))
        {
            // Outro cadastro com o mesmo CPF passou pela checagem acima ao mesmo tempo: o índice barrou este.
            db.ChangeTracker.Clear();
            var vencedor = await db.Colaboradores.AsNoTracking()
                .FirstAsync(c => c.ContratoId == competencia.ContratoId && c.Cpf == formatado, ct);
            return CpfExistente(vencedor);
        }

        AuditarEntidadeCriada(colaborador.Id);
        AuditarDetalhes(new
        {
            origem = "Linha da planilha sem cartão",
            vinculoId = linha.Id,
            linhaPlanilha = linha.LinhaPlanilha,
            cargoId = cargo.Id,
            anterior,
            novo = new { status = linha.StatusVinculo, colaboradorId = linha.ColaboradorId },
        });
        return StatusCode(StatusCodes.Status201Created, await DtoAsync(linha, ct));
    }

    /// <summary>Códigos do 409 do <c>cadastrar-colaborador</c> (campo <c>codigo</c> do ProblemDetails).</summary>
    public const string CodigoCpfExistente = "CPF_EXISTENTE";
    public const string CodigoStatusInvalido = "STATUS_INVALIDO";

    private ObjectResult CpfExistente(Colaborador existente) =>
        Conflito(
            "Já existe um colaborador com este CPF no contrato. Ligue a linha a ele pela confirmação de vínculo.",
            CodigoCpfExistente,
            ("colaborador", existente.ParaRef()));

    private static string MensagemCpf(ProblemaCpf problema) => problema switch
    {
        ProblemaCpf.Tamanho => "Informe o CPF com 11 dígitos.",
        ProblemaCpf.TodosIguais => "CPF inválido: todos os dígitos são iguais.",
        _ => "CPF inválido: o dígito verificador não confere.",
    };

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
        Guid id, [FromQuery] StatusVinculo? status, [FromQuery] Guid? colaboradorId, [FromQuery] TipoAnexo? tipo,
        [FromQuery] string? q, CancellationToken ct)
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

        // 3c-C, B4: a busca é só entre as páginas sem dono (docs/02 3.5-A).
        if (!string.IsNullOrWhiteSpace(q) && status != StatusVinculo.SemSugestao)
        {
            return ErroDeValidacao([("q", "A busca (q) vale só com status=SemSugestao.")]);
        }

        if (q is { Length: > 100 })
        {
            return ErroDeValidacao([("q", "Use até 100 caracteres na busca.")]);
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

        var paginas = (await consulta.OrderBy(p => p.PaginaInicial).ToListAsync(ct))
            .Where(p => tipo is not { } t || FiltroPaginasAnexas.TipoCorresponde(p, t))
            .Where(p => string.IsNullOrWhiteSpace(q) || FiltroPaginasAnexas.Busca(p, q))
            .ToList();
        var colaboradores = await db.ColaboradoresRefAsync(
            paginas.SelectMany(p => new[] { p.ColaboradorId, p.ColaboradorSugeridoId }), ct);
        var datas = await db.DatasDasPaginasAsync(id, paginas, ct);

        return Ok(paginas.Select(p => p.ParaDto(colaboradores, datas)).ToList());
    }

    /// <summary>
    /// v0.8 (docs/02 3.5-A): atestados com contexto, por colaborador, calculados na leitura (refletem as decisões da
    /// T03 sem reprocessar). Filtro <c>?situacao=SemDocumento</c>. Mesma visibilidade das páginas anexas.
    /// </summary>
    [HttpGet("api/v1/competencias/{id:guid}/documentos-por-colaborador")]
    [Authorize(Policy = Politicas.VerVinculos)]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<IReadOnlyList<DocumentosColaboradorDto>>> ListarDocumentosPorColaborador(
        Guid id, [FromQuery] SituacaoDocumento? situacao, CancellationToken ct)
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

        return Ok(await db.DocumentosPorColaboradorAsync(id, situacao, ct));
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
        Guid id, Guid paginaId, DecidirPaginaAnexaRequest corpo, [FromServices] ILeitorArquivosProcessamento leitor,
        CancellationToken ct)
    {
        var competencia = await CompetenciaAcessivelAsync(id, ct);
        var pagina = competencia is null
            ? null
            : await db.PaginasAnexas.SingleOrDefaultAsync(p => p.Id == paginaId && p.CompetenciaId == id, ct);
        if (competencia is null || pagina is null)
        {
            return NaoEncontrado("Página anexa");
        }

        // 3c-C, B6: devolver sozinho (sem descartar, colaborador nem datas).
        if (corpo.Devolver && (corpo.Descartar || corpo.ColaboradorId is not null || corpo.Datas is { Count: > 0 }))
        {
            return ErroDeValidacao([("devolver", "Para devolver a página, não informe descartar, colaborador nem datas.")]);
        }

        if (corpo.Descartar && corpo.ColaboradorId is not null)
        {
            return ErroDeValidacao([("descartar", "Para descartar, não informe o colaborador.")]);
        }

        if (!corpo.Devolver && !corpo.Descartar && corpo.ColaboradorId is null)
        {
            return ErroDeValidacao([("colaboradorId", "Informe o colaborador ou use descartar = true.")]);
        }

        var datas = (corpo.Datas ?? Array.Empty<DateOnly>()).Distinct().Order().ToList();
        if (corpo.Descartar && datas.Count > 0)
        {
            return ErroDeValidacao([("datas", "Página descartada não comprova dias: não informe datas.")]);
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

        if (datas.Count > 0 && await DatasSemDocumentoExigidoAsync(id, corpo.ColaboradorId!.Value, datas, ct) is { Count: > 0 } invalidas)
        {
            return Regra(
                $"{(invalidas.Count == 1 ? "A data" : "As datas")} {string.Join(", ", invalidas.Select(d => d.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)))} " +
                $"não {(invalidas.Count == 1 ? "tem" : "têm")} ocorrência do colaborador que exija documento.");
        }

        var sha256 = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.Id == pagina.ArquivoId)
            .Select(a => a.Sha256)
            .SingleAsync(ct);

        var anterior = new { status = pagina.Status, colaboradorId = pagina.ColaboradorId, tipoAnexo = pagina.TipoAnexo, datas = pagina.Datas.ToList() };
        var agora = tempo.GetUtcNow();
        if (corpo.Devolver)
        {
            pagina.Devolver(UsuarioId, agora);
            await GravarDevolucaoAsync(competencia.ContratoId, sha256, pagina, agora, ct);
            await db.SaveChangesAsync(ct);
            AuditarDetalhes(new { anterior, novo = new { status = pagina.Status }, acao = "devolver" });
            var semDono = await db.DatasDasPaginasAsync(id, [pagina], ct);
            return Ok(pagina.ParaDto(new Dictionary<Guid, ColaboradorRefDto>(), semDono));
        }

        if (corpo.Descartar)
        {
            pagina.Descartar(UsuarioId, agora);
        }
        else
        {
            pagina.Confirmar(corpo.ColaboradorId!.Value, corpo.TipoAnexo, UsuarioId, agora, datas);
        }

        var diasLigados = datas.Count == 0 && !corpo.Descartar ? await LigarAoConfirmarAsync(id, pagina, leitor, ct) : new List<DateOnly>();

        await GravarDecisoesAsync(competencia.ContratoId, sha256, pagina, ct);
        await db.SaveChangesAsync(ct);

        AuditarDetalhes(new
        {
            anterior,
            novo = new { status = pagina.Status, colaboradorId = pagina.ColaboradorId, tipoAnexo = pagina.TipoAnexo, datas = pagina.Datas },
            diasLigados,
        });
        var colaboradores = await db.ColaboradoresRefAsync([pagina.ColaboradorId, pagina.ColaboradorSugeridoId], ct);
        var datasDaPagina = await db.DatasDasPaginasAsync(id, [pagina], ct);
        return Ok(pagina.ParaDto(colaboradores, datasDaPagina));
    }

    /// <summary>
    /// Confirmação sem <c>datas</c> (coordenação, 09/12): liga a página aos dias livres do dono já no PUT, com o vínculo
    /// automático do processamento, para o dia virar Comprovado sem reprocessar. As datas escritas nas páginas do item
    /// são lidas do PDF só em memória (nunca vão para banco, log ou resposta); se o PDF não puder ser lido, o vínculo
    /// segue sem elas (primeiro período livre de tipo compatível), como no processamento. Devolve os dias ligados.
    /// </summary>
    private async Task<List<DateOnly>> LigarAoConfirmarAsync(
        Guid competenciaId, PaginaAnexa pagina, ILeitorArquivosProcessamento leitor, CancellationToken ct)
    {
        var ocorrencias = await db.Ocorrencias
            .Where(o => o.CompetenciaId == competenciaId && o.ColaboradorId == pagina.ColaboradorId && o.DocumentoExigido != null)
            .ToListAsync(ct);
        if (ocorrencias.Count == 0)
        {
            return [];
        }

        var outras = await db.PaginasAnexas.AsNoTracking()
            .Where(p => p.CompetenciaId == competenciaId && p.Id != pagina.Id)
            .ToListAsync(ct);
        var datasNaPagina = await DatasEscritasAsync(pagina, leitor, ct);
        return SituacaoDocumentos.LigarAoConfirmar(pagina, datasNaPagina, ocorrencias, outras)
            .Select(o => o.DataInicio)
            .Order()
            .ToList();
    }

    private async Task<IReadOnlySet<DiaMes>> DatasEscritasAsync(
        PaginaAnexa pagina, ILeitorArquivosProcessamento leitor, CancellationToken ct)
    {
        var pdf = await db.ArquivosImportados.AsNoTracking().SingleAsync(a => a.Id == pagina.ArquivoId, ct);
        try
        {
            return await leitor.LerDatasPaginasAsync(pdf, pagina.Paginas.ToList(), ct);
        }
        catch (Exception ex) when (ex is not (OperationCanceledException or OutOfMemoryException))
        {
            return new HashSet<DiaMes>(); // arquivo ausente ou ilegível: o vínculo segue sem as datas da página
        }
    }

    /// <summary>
    /// As datas pedidas que NÃO têm ocorrência do colaborador que exija documento (docs/02 3.5-A, v0.8: 422).
    /// Mesmo critério dos quadradinhos (<see cref="SituacaoDocumentos.ExigeDocumento"/>).
    /// </summary>
    private async Task<List<DateOnly>> DatasSemDocumentoExigidoAsync(
        Guid competenciaId, Guid colaboradorId, List<DateOnly> datas, CancellationToken ct)
    {
        var ocorrencias = await db.Ocorrencias.AsNoTracking()
            .Where(o => o.CompetenciaId == competenciaId && o.ColaboradorId == colaboradorId && o.DocumentoExigido != null)
            .ToListAsync(ct);
        var exigem = ocorrencias.Where(SituacaoDocumentos.ExigeDocumento).ToList();
        return datas.Where(d => !exigem.Any(o => o.DataInicio <= d && d <= o.DataFim)).ToList();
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

    /// <summary>3c-C, B6: a devolução também fica guardada por página, para o reprocessamento não trazer de volta a sugestão recusada.</summary>
    private async Task GravarDevolucaoAsync(Guid contratoId, string sha256, PaginaAnexa item, DateTimeOffset agora, CancellationToken ct)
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

            decisao.RegistrarDevolucao(UsuarioId, agora);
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
