using System.Globalization;
using System.Security.Cryptography;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// Campos do multipart do POST e do PUT de <c>/registros-ausencia</c>. Datas, fração e tipo chegam como texto e são
/// lidos aqui (o binder de formulário usa a cultura do servidor, e "0.5" não pode virar 5).
/// </summary>
public sealed class RegistroAusenciaForm
{
    /// <summary>Obrigatório no POST. No PUT, se vier, precisa ser o mesmo (o colaborador não muda).</summary>
    public Guid? ColaboradorId { get; set; }

    /// <summary>AAAA-MM-DD.</summary>
    public string? DataInicio { get; set; }

    /// <summary>AAAA-MM-DD.</summary>
    public string? DataFim { get; set; }

    /// <summary>"1" ou "0.5".</summary>
    public string? Fracao { get; set; }

    /// <summary>AtestadoMedico, Comparecimento, Acompanhamento, Declaracao ou Outro.</summary>
    public string? TipoDocumento { get; set; }

    public bool? HouveCobertura { get; set; }
    public Guid? SubstitutoId { get; set; }

    /// <summary>docs/04 4-C: quem cobriu e não está na lista (até 120). Exclusivo com <see cref="SubstitutoId"/>.</summary>
    public string? SubstitutoNome { get; set; }

    /// <summary>docs/04 4-C: opcional, até 80; só vale com <see cref="SubstitutoNome"/>.</summary>
    public string? SubstitutoFuncao { get; set; }

    public string? Observacao { get; set; }

    /// <summary>Documentos (PDF, JPG ou PNG, até 100 MB cada desde 17/12). No PUT, são acrescentados aos que ficam.</summary>
    public List<IFormFile>? Arquivos { get; set; }

    /// <summary>
    /// <c>arquivoDispensa</c>: o e-mail da chefia (só sem cobertura), um único arquivo. No PUT, substitui o anterior.
    /// Outro nome de campo de arquivo dá 400 (<see cref="RegistrosAusenciaController.CamposDeArquivo"/>).
    /// </summary>
    public IFormFile? ArquivoDispensa { get; set; }

    /// <summary>
    /// docs/04 4-C: o ponto de quem cobriu (só com cobertura), um único arquivo, opcional. No PUT, substitui o anterior.
    /// </summary>
    public IFormFile? ArquivoPontoCobertura { get; set; }

    /// <summary>
    /// Só no PUT: arquivos já enviados que saem do registro: documentos, o e-mail de dispensa (item 12, 11/12) ou o
    /// ponto da cobertura (4-C).
    /// </summary>
    public List<Guid>? RemoverArquivoIds { get; set; }
}

/// <summary>
/// D35 (docs/04 seção 4, M1): registro de ausência pela preposta (RH) e pelo admin; a fiscalização só lê.
/// <list type="bullet">
/// <item>O contrato é o do colaborador, que precisa estar nos contratos do usuário. Outro contrato → 404 (registro) ou
/// 422 (colaborador ou substituto informados).</item>
/// <item>Erros, na ordem: 400 (campos e arquivos) → 413 → 422 (colaborador ou substituto inexistente ou desligado antes
/// da data) → 409 (sobreposição com outro registro do mesmo colaborador, <c>codigo: "SOBREPOSICAO"</c>).</item>
/// <item>Arquivos: <c>ArquivoImportado</c> sem competência, com <c>RegistroAusenciaId</c>; caminho
/// <c>{contratoId}/registros-ausencia/{registroId}/{arquivoId}.{ext}</c> (o nome original nunca entra no caminho).</item>
/// <item>Auditoria: o log leva contagens, nunca nomes de arquivo, datas ou a observação.</item>
/// </list>
/// </summary>
public sealed class RegistrosAusenciaController(
    MedicaoSolloDbContext db,
    IArmazenamentoArquivos armazenamento,
    TimeProvider tempo) : ApiControllerBase
{
    public const string CodigoSobreposicao = "SOBREPOSICAO";
    public const string CodigoStatusInvalido = "STATUS_INVALIDO";

    /// <summary>Documentos por registro (o e-mail de dispensa é à parte).</summary>
    public const int MaxDocumentos = 5;

    /// <summary>
    /// A requisição inteira (documentos, dispensa e ponto da cobertura, cada um até <see cref="RegrasUpload.LimiteAnexoRegistro"/>):
    /// 500 MB mais a folga dos cabeçalhos. Acima disso o Kestrel responde 413 antes da validação (17/12).
    /// </summary>
    private const long LimiteRequisicao = RegrasUpload.LimiteRequisicaoRegistro + RegrasUpload.FolgaMultipart;
    private const int TamanhoBuffer = 81920;

    /// <summary>
    /// Lista simples, por data de início, nome e hora do registro. <c>?mes=AAAA-MM</c> filtra pela data de início.
    /// <c>?semDocumento=true</c> (docs/04 4-B, 14/12: o atalho do alerta do pacote do dia 28): só registros sem nenhum
    /// documento (o e-mail da chefia não conta) e, com <c>mes</c>, o mês segue a regra do pacote (cruza o mês, status
    /// Registrado ou Confirmado), para dar o mesmo número que o <c>semDocumento</c> da prévia.
    /// </summary>
    [HttpGet("api/v1/registros-ausencia")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("RegistroAusencia", RegistrarLeitura = true)]
    public async Task<ActionResult<IReadOnlyList<RegistroAusenciaDto>>> Listar(
        [FromQuery] string? mes,
        [FromQuery] Guid? colaboradorId,
        [FromQuery] TipoDocumentoAusencia? tipo,
        [FromQuery] StatusRegistroAusencia? status,
        [FromQuery] bool? semDocumento,
        CancellationToken ct)
    {
        var contratos = ContratoIdsUsuario.ToList();
        var consulta = db.RegistrosAusencia.AsNoTracking().Where(r => contratos.Contains(r.ContratoId) && !r.Excluido);
        var soSemDocumento = semDocumento == true;
        if (mes is not null)
        {
            if (!MesCompetencia.TryParse(mes, out var m))
            {
                return ErroDeValidacao([("mes", "Use o formato AAAA-MM, por exemplo 2026-12.")]);
            }

            var inicio = m.PrimeiroDia;
            var fim = m.UltimoDia;
            consulta = soSemDocumento
                // A mesma regra de PacoteDia28.Entra.
                ? consulta.Where(r => r.DataInicio <= fim && r.DataFim >= inicio
                                      && (r.Status == StatusRegistroAusencia.Registrado || r.Status == StatusRegistroAusencia.Confirmado))
                : consulta.Where(r => r.DataInicio >= inicio && r.DataInicio <= fim);
        }

        if (soSemDocumento)
        {
            consulta = consulta.Where(r => !db.ArquivosImportados.Any(a =>
                a.RegistroAusenciaId == r.Id && !a.Excluido && a.TipoAnexo != TipoAnexo.EmailDispensa && !a.PontoCobertura));
        }

        if (colaboradorId is not null)
        {
            consulta = consulta.Where(r => r.ColaboradorId == colaboradorId);
        }

        if (tipo is not null)
        {
            consulta = consulta.Where(r => r.TipoDocumento == tipo);
        }

        if (status is not null)
        {
            consulta = consulta.Where(r => r.Status == status);
        }

        var registros = await consulta.ToListAsync(ct);
        var dtos = await ParaDtosAsync(registros, ct);
        return Ok(dtos
            .OrderBy(d => d.DataInicio)
            .ThenBy(d => TextoNormalizado.Normalizar(d.Colaborador.Nome), StringComparer.Ordinal)
            .ThenBy(d => d.RegistradoEm)
            .ToList());
    }

    [HttpPost("api/v1/registros-ausencia")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("RegistroAusencia")]
    [RequestSizeLimit(LimiteRequisicao)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteRequisicao)]
    [ProducesResponseType<RegistroAusenciaDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RegistroAusenciaDto>> Criar([FromForm] RegistroAusenciaForm form, CancellationToken ct)
    {
        var erros = ConferirCamposDeArquivo();
        if (form.ColaboradorId is null)
        {
            erros.Add(("colaboradorId", "Informe o colaborador."));
        }

        var dados = LerDados(form, form.ColaboradorId ?? Guid.Empty, erros);
        if (form.RemoverArquivoIds is { Count: > 0 })
        {
            erros.Add(("removerArquivoIds", "Só vale na edição (PUT)."));
        }

        var documentos = form.Arquivos ?? [];
        if (documentos.Count > MaxDocumentos)
        {
            erros.Add(("arquivos", $"Envie no máximo {MaxDocumentos} documentos."));
        }

        if (erros.Count > 0 || dados is null)
        {
            return ErroDeValidacao(erros);
        }

        var (analisados, erroArquivos) = await AnalisarArquivosAsync(documentos, form.ArquivoDispensa, form.ArquivoPontoCobertura, dados, ct);
        if (erroArquivos is not null)
        {
            return erroArquivos;
        }

        var colaborador = await db.Colaboradores.AsNoTracking().SingleOrDefaultAsync(c => c.Id == form.ColaboradorId, ct);
        if (colaborador is null || !PodeAcessarContrato(colaborador.ContratoId))
        {
            return Regra("O colaborador informado não existe nos contratos do usuário.");
        }

        if (await ConferirPessoasAsync(colaborador, dados, ct) is { } problemaPessoas)
        {
            return problemaPessoas;
        }

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        await TravarColaboradorAsync(colaborador.Id, ct);
        if (await SobrepostoAsync(colaborador.Id, dados, ignorar: null, ct) is { } conflito)
        {
            return conflito;
        }

        var registro = new RegistroAusencia(colaborador.ContratoId, colaborador.Id, dados, UsuarioId, tempo.GetUtcNow());
        db.RegistrosAusencia.Add(registro);
        await GravarArquivosAsync(registro, analisados, ct);
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);

        AuditarEntidadeCriada(registro.Id);
        AuditarDetalhes(new
        {
            documentos = analisados.Count(a => a.Papel == PapelArquivo.Documento),
            dispensa = analisados.Any(a => a.Papel == PapelArquivo.Dispensa),
            pontoCobertura = analisados.Any(a => a.Papel == PapelArquivo.PontoCobertura),
            substitutoExterno = registro.SubstitutoNome is not null, // só o fato, nunca o nome
        });
        // 4-G: o primeiro registro do mês cria a competência; as pendências do colaborador acompanham.
        await this.SincronizarPeriodosAsync(
            db, registro.ContratoId, registro.ColaboradorId, [(registro.DataInicio, registro.DataFim)], UsuarioId, tempo.GetUtcNow(), ct);
        return StatusCode(StatusCodes.Status201Created, (await ParaDtosAsync([registro], ct)).Single());
    }

    /// <summary>
    /// Substitui os dados (o colaborador não muda) e mexe nos arquivos: <c>arquivos</c> acrescenta,
    /// <c>removerArquivoIds</c> tira (documentos e o e-mail de dispensa), <c>arquivoDispensa</c> substitui; com cobertura, a
    /// dispensa sai. Ordem: 404 → 409 <c>STATUS_INVALIDO</c> (só Registrado ou Devolvido) → 400 → 413 → 422 → 409 <c>SOBREPOSICAO</c>.
    /// </summary>
    [HttpPut("api/v1/registros-ausencia/{registroId:guid}")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("RegistroAusencia", ParametroId = "registroId")]
    [RequestSizeLimit(LimiteRequisicao)]
    [RequestFormLimits(MultipartBodyLengthLimit = LimiteRequisicao)]
    [ProducesResponseType<RegistroAusenciaDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RegistroAusenciaDto>> Atualizar(Guid registroId, [FromForm] RegistroAusenciaForm form, CancellationToken ct)
    {
        var registro = await CarregarAsync(registroId, ct);
        if (registro is null)
        {
            return NaoEncontrado("Registro de ausência");
        }

        if (!RegrasRegistroAusencia.PodeEditar(registro.Status))
        {
            return Conflito($"O registro está {registro.Status} e não pode ser editado.", CodigoStatusInvalido);
        }

        var erros = ConferirCamposDeArquivo();
        if (form.ColaboradorId is { } outro && outro != registro.ColaboradorId)
        {
            erros.Add(("colaboradorId", "O colaborador não muda. Exclua este registro e registre de novo."));
        }

        var dados = LerDados(form, registro.ColaboradorId, erros);
        var existentes = await db.ArquivosImportados
            .Where(a => a.RegistroAusenciaId == registro.Id && !a.Excluido)
            .ToListAsync(ct);
        var documentosExistentes = existentes.Where(a => a.TipoAnexo != TipoAnexo.EmailDispensa && !a.PontoCobertura).ToList();
        var remover = form.RemoverArquivoIds ?? [];
        if (remover.Any(id => existentes.All(a => a.Id != id)))
        {
            erros.Add(("removerArquivoIds", "Há arquivo que não é deste registro."));
        }

        var novos = form.Arquivos ?? [];
        if (documentosExistentes.Count(a => !remover.Contains(a.Id)) + novos.Count > MaxDocumentos)
        {
            erros.Add(("arquivos", $"O registro pode ter no máximo {MaxDocumentos} documentos."));
        }

        if (erros.Count > 0 || dados is null)
        {
            return ErroDeValidacao(erros);
        }

        var (analisados, erroArquivos) = await AnalisarArquivosAsync(novos, form.ArquivoDispensa, form.ArquivoPontoCobertura, dados, ct);
        if (erroArquivos is not null)
        {
            return erroArquivos;
        }

        var colaborador = await db.Colaboradores.AsNoTracking().SingleAsync(c => c.Id == registro.ColaboradorId, ct);
        if (await ConferirPessoasAsync(colaborador, dados, ct) is { } problemaPessoas)
        {
            return problemaPessoas;
        }

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        await TravarColaboradorAsync(colaborador.Id, ct);
        if (await SobrepostoAsync(colaborador.Id, dados, ignorar: registro.Id, ct) is { } conflito)
        {
            return conflito;
        }

        // 4-E: editar volta o registro a Registrado e apaga as decisões da conferência dos dias dele (do período antigo e
        // do novo).
        var (inicioAntigo, fimAntigo) = (registro.DataInicio, registro.DataFim);
        var decisoesApagadas = await db.DecisoesConferencia
            .Where(d => d.ColaboradorId == registro.ColaboradorId
                        && ((d.Data >= inicioAntigo && d.Data <= fimAntigo) || (d.Data >= dados.DataInicio && d.Data <= dados.DataFim)))
            .ExecuteDeleteAsync(ct);

        var agora = tempo.GetUtcNow();
        registro.Atualizar(dados, UsuarioId, agora);

        var dispensaAtual = existentes.Where(a => a.TipoAnexo == TipoAnexo.EmailDispensa).ToList();
        var tirarDispensa = dados.HouveCobertura || form.ArquivoDispensa is not null;
        // 4-C: o ponto novo substitui o anterior; sem cobertura, o ponto da cobertura sai (como a dispensa com cobertura).
        var pontoAtual = existentes.Where(a => a.PontoCobertura).ToList();
        var tirarPonto = !dados.HouveCobertura || form.ArquivoPontoCobertura is not null;
        var excluidos = existentes.Where(a => remover.Contains(a.Id))
            .Concat(tirarDispensa ? dispensaAtual : [])
            .Concat(tirarPonto ? pontoAtual : [])
            .Distinct()
            .ToList();
        foreach (var arquivo in excluidos)
        {
            arquivo.Excluido = true;
            arquivo.ExcluidoEm = agora;
            arquivo.ExcluidoPorId = UsuarioId;
            arquivo.Vigente = false;
        }

        // O tipo do documento pode ter mudado: os que ficam acompanham.
        foreach (var arquivo in documentosExistentes.Where(a => !remover.Contains(a.Id)))
        {
            arquivo.TipoAnexo = RegrasRegistroAusencia.TipoAnexoDoDocumento(dados.TipoDocumento);
            arquivo.Data = dados.DataInicio;
        }

        await GravarArquivosAsync(registro, analisados, ct);
        await db.SaveChangesAsync(ct);
        await transacao.CommitAsync(ct);

        AuditarDetalhes(new
        {
            documentosAcrescentados = analisados.Count(a => a.Papel == PapelArquivo.Documento),
            arquivosRemovidos = excluidos.Count,
            dispensaNova = analisados.Any(a => a.Papel == PapelArquivo.Dispensa),
            pontoCoberturaNovo = analisados.Any(a => a.Papel == PapelArquivo.PontoCobertura),
            substitutoExterno = registro.SubstitutoNome is not null, // só o fato, nunca o nome
            decisoesApagadas,
        });
        await this.SincronizarPeriodosAsync(
            db, registro.ContratoId, registro.ColaboradorId,
            [(inicioAntigo, fimAntigo), (registro.DataInicio, registro.DataFim)], UsuarioId, tempo.GetUtcNow(), ct);
        return Ok((await ParaDtosAsync([registro], ct)).Single());
    }

    /// <summary>
    /// docs/04 4-E (M3-b): a fiscalização confirma o registro (Registrado ou Devolvido → Confirmado). Confirmado não se
    /// edita nem se exclui. Ordem: 404 → 409 <c>STATUS_INVALIDO</c>. 204 (4-E, decisão (h) de 15/12).
    /// </summary>
    [HttpPost("api/v1/registros-ausencia/{registroId:guid}/confirmar")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("RegistroAusencia", ParametroId = "registroId")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Confirmar(Guid registroId, CancellationToken ct)
    {
        var registro = await CarregarAsync(registroId, ct);
        if (registro is null)
        {
            return NaoEncontrado("Registro de ausência");
        }

        if (!RegrasRegistroAusencia.PodeConfirmar(registro.Status))
        {
            return Conflito($"O registro está {registro.Status} e não pode ser confirmado.", CodigoStatusInvalido);
        }

        var anterior = registro.Status;
        registro.Confirmar(UsuarioId, tempo.GetUtcNow());
        await db.SaveChangesAsync(ct);
        AuditarDetalhes(new { acao = "confirmar", statusAnterior = anterior.ToString() });
        await SincronizarRegistroAsync(registro, ct);
        return NoContent();
    }

    /// <summary>
    /// docs/04 4-E (M3-b): a fiscalização devolve o registro à preposta (Registrado → Devolvido), com o motivo; a correção
    /// (PUT) o volta a Registrado. Ordem: 404 → 409 <c>STATUS_INVALIDO</c> → 400 (motivo vazio ou longo demais). O motivo
    /// nunca vai para o log (só o tamanho). 204 (4-E, decisão (h) de 15/12); o motivo sai no <c>motivoDevolucao</c>.
    /// </summary>
    [HttpPost("api/v1/registros-ausencia/{registroId:guid}/devolver")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("RegistroAusencia", ParametroId = "registroId")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Devolver(Guid registroId, [FromBody] DevolverRegistroRequest? corpo, CancellationToken ct)
    {
        var registro = await CarregarAsync(registroId, ct);
        if (registro is null)
        {
            return NaoEncontrado("Registro de ausência");
        }

        if (!RegrasRegistroAusencia.PodeDevolver(registro.Status))
        {
            return Conflito($"O registro está {registro.Status} e não pode ser devolvido.", CodigoStatusInvalido);
        }

        var motivo = corpo?.Motivo?.Trim();
        if (string.IsNullOrEmpty(motivo))
        {
            return ErroDeValidacao([("motivo", "Informe o motivo da devolução.")]);
        }

        if (motivo.Length > RegrasRegistroAusencia.TamanhoMaximoMotivoDevolucao)
        {
            return ErroDeValidacao([("motivo", $"O motivo pode ter até {RegrasRegistroAusencia.TamanhoMaximoMotivoDevolucao} caracteres.")]);
        }

        registro.Devolver(motivo, UsuarioId, tempo.GetUtcNow());
        await db.SaveChangesAsync(ct);
        AuditarDetalhes(new { acao = "devolver", tamanhoMotivo = motivo.Length });
        await SincronizarRegistroAsync(registro, ct);
        return NoContent();
    }

    /// <summary>Exclusão lógica, só com status Registrado (senão 409 <c>STATUS_INVALIDO</c>). Os arquivos saem junto.</summary>
    [HttpDelete("api/v1/registros-ausencia/{registroId:guid}")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("RegistroAusencia", ParametroId = "registroId")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Excluir(Guid registroId, CancellationToken ct)
    {
        var registro = await CarregarAsync(registroId, ct);
        if (registro is null)
        {
            return NaoEncontrado("Registro de ausência");
        }

        if (!RegrasRegistroAusencia.PodeExcluir(registro.Status))
        {
            return Conflito($"O registro está {registro.Status} e não pode ser excluído.", CodigoStatusInvalido);
        }

        var agora = tempo.GetUtcNow();
        registro.Excluir(UsuarioId, agora);
        var arquivos = await db.ArquivosImportados.Where(a => a.RegistroAusenciaId == registro.Id && !a.Excluido).ToListAsync(ct);
        foreach (var arquivo in arquivos)
        {
            arquivo.Excluido = true;
            arquivo.ExcluidoEm = agora;
            arquivo.ExcluidoPorId = UsuarioId;
            arquivo.Vigente = false;
        }

        await db.SaveChangesAsync(ct);
        AuditarDetalhes(new { arquivosRemovidos = arquivos.Count });
        await SincronizarRegistroAsync(registro, ct);
        return NoContent();
    }

    /// <summary>4-G: as pendências do colaborador nos meses do registro acompanham a mudança.</summary>
    private Task SincronizarRegistroAsync(RegistroAusencia registro, CancellationToken ct) =>
        this.SincronizarPeriodosAsync(
            db, registro.ContratoId, registro.ColaboradorId, [(registro.DataInicio, registro.DataFim)], UsuarioId, tempo.GetUtcNow(), ct);

    // ------------------------------------------------------------------ leitura do formulário

    /// <summary>Os únicos campos de arquivo aceitos (docs/04 seção 4, 11/12).</summary>
    public static readonly string[] CamposDeArquivo = ["arquivos", "arquivoDispensa", "arquivoPontoCobertura"];

    /// <summary>
    /// 400 para campo de arquivo com outro nome (o binder o ignoraria e o arquivo se perderia sem aviso) e para mais de
    /// um <c>arquivoDispensa</c> (o binder ficaria só com o primeiro).
    /// </summary>
    private List<(string, string)> ConferirCamposDeArquivo()
    {
        var erros = new List<(string, string)>();
        var arquivos = Request.HasFormContentType ? Request.Form.Files : null;
        if (arquivos is null)
        {
            return erros;
        }

        foreach (var nome in arquivos.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!CamposDeArquivo.Contains(nome, StringComparer.OrdinalIgnoreCase))
            {
                var campo = nome.Length <= 100 ? nome : nome[..100];
                erros.Add((campo, $"Campo de arquivo desconhecido. Use {string.Join(" ou ", CamposDeArquivo)}."));
            }
        }

        if (arquivos.Count(a => string.Equals(a.Name, "arquivoDispensa", StringComparison.OrdinalIgnoreCase)) > 1)
        {
            erros.Add(("arquivoDispensa", "Envie um único e-mail da chefia."));
        }

        if (arquivos.Count(a => string.Equals(a.Name, "arquivoPontoCobertura", StringComparison.OrdinalIgnoreCase)) > 1)
        {
            erros.Add(("arquivoPontoCobertura", "Envie um único arquivo de ponto da cobertura."));
        }

        return erros;
    }

    /// <summary>Lê e valida os campos (os 400 do contrato). null quando algum campo não pôde ser lido.</summary>
    private static DadosRegistroAusencia? LerDados(RegistroAusenciaForm form, Guid colaboradorId, List<(string, string)> erros)
    {
        var inicio = Data(form.DataInicio, "dataInicio", erros);
        var fim = Data(form.DataFim, "dataFim", erros);

        decimal? fracao = form.Fracao?.Trim() switch
        {
            "1" or "1.0" => 1m,
            "0.5" or ".5" => 0.5m,
            _ => null,
        };
        if (fracao is null)
        {
            erros.Add(("fracao", "Use 1 (dia inteiro) ou 0.5 (meio período)."));
        }

        TipoDocumentoAusencia? tipo = null;
        if (form.TipoDocumento is { } texto && !texto.Trim().All(char.IsAsciiDigit)
            && Enum.TryParse<TipoDocumentoAusencia>(texto.Trim(), ignoreCase: false, out var lido) && Enum.IsDefined(lido))
        {
            tipo = lido;
        }
        else
        {
            erros.Add(("tipoDocumento", "Use AtestadoMedico, Comparecimento, Acompanhamento, Declaracao ou Outro."));
        }

        if (form.HouveCobertura is null)
        {
            erros.Add(("houveCobertura", "Informe se houve cobertura (true ou false)."));
        }

        if (inicio is null || fim is null || fracao is null || tipo is null || form.HouveCobertura is null)
        {
            return null;
        }

        var dados = new DadosRegistroAusencia(inicio.Value, fim.Value, fracao.Value, tipo.Value,
            form.HouveCobertura.Value, form.SubstitutoId, form.Observacao, form.SubstitutoNome, form.SubstitutoFuncao);
        erros.AddRange(RegrasRegistroAusencia.Validar(dados, colaboradorId));
        if (dados.HouveCobertura && form.ArquivoDispensa is not null)
        {
            erros.Add(("arquivoDispensa", "O e-mail da chefia só vale quando não houve cobertura."));
        }

        if (!dados.HouveCobertura && form.ArquivoPontoCobertura is not null)
        {
            erros.Add(("arquivoPontoCobertura", "O ponto da cobertura só vale quando houve cobertura."));
        }

        return erros.Count > 0 ? null : dados;
    }

    private static DateOnly? Data(string? texto, string campo, List<(string, string)> erros)
    {
        if (DateOnly.TryParseExact(texto?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
        {
            return data;
        }

        erros.Add((campo, "Use o formato AAAA-MM-DD, por exemplo 2026-12-01."));
        return null;
    }

    // ------------------------------------------------------------------ regras com o banco

    /// <summary>422: colaborador desligado antes do fim do período; substituto inexistente, de outro contrato ou desligado.</summary>
    private async Task<ObjectResult?> ConferirPessoasAsync(Colaborador colaborador, DadosRegistroAusencia dados, CancellationToken ct)
    {
        if (colaborador.Demissao is { } demissao && demissao < dados.DataFim)
        {
            return Regra($"O colaborador foi desligado em {demissao:dd/MM/yyyy}, antes do fim do período.");
        }

        // Quem cobriu sem estar na lista (substitutoNome) não tem cadastro para conferir.
        if (dados.HouveCobertura && dados.SubstitutoId is not null)
        {
            var substituto = await db.Colaboradores.AsNoTracking().SingleOrDefaultAsync(c => c.Id == dados.SubstitutoId, ct);
            if (substituto is null || substituto.ContratoId != colaborador.ContratoId)
            {
                return Regra("O substituto informado não existe no contrato do colaborador.");
            }

            if (substituto.Demissao is { } demissaoSubstituto && demissaoSubstituto < dados.DataFim)
            {
                return Regra($"O substituto foi desligado em {demissaoSubstituto:dd/MM/yyyy}, antes do fim do período.");
            }
        }

        return null;
    }

    /// <summary>
    /// Trava a linha do colaborador até o commit: dois registros simultâneos do mesmo colaborador (clique duplo, duas
    /// abas) não passam juntos pela conferência de sobreposição.
    /// </summary>
    private Task TravarColaboradorAsync(Guid colaboradorId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM colaborador WHERE id = {colaboradorId} FOR UPDATE", ct);

    /// <summary>409 <c>SOBREPOSICAO</c> só quando a soma das frações de algum dia passa de 1 (<see cref="RegrasRegistroAusencia.Excede"/>).</summary>
    private async Task<ObjectResult?> SobrepostoAsync(Guid colaboradorId, DadosRegistroAusencia dados, Guid? ignorar, CancellationToken ct)
    {
        var existentes = await db.RegistrosAusencia.AsNoTracking()
            .Where(r => r.ColaboradorId == colaboradorId && !r.Excluido && r.Id != ignorar)
            .Where(r => r.DataInicio <= dados.DataFim && dados.DataInicio <= r.DataFim)
            .Select(r => new RegrasRegistroAusencia.PeriodoRegistrado(r.Id, r.DataInicio, r.DataFim, r.Fracao))
            .ToListAsync(ct);
        var outro = RegrasRegistroAusencia.Excede(dados.DataInicio, dados.DataFim, dados.Fracao, existentes);
        return outro is null
            ? null
            : Conflito(
                $"Já existe registro deste colaborador de {outro.Inicio:dd/MM/yyyy} a {outro.Fim:dd/MM/yyyy}; com este, o dia passaria de um dia inteiro de ausência.",
                CodigoSobreposicao,
                ("registroId", outro.Id));
    }

    private async Task<RegistroAusencia?> CarregarAsync(Guid registroId, CancellationToken ct)
    {
        var registro = await db.RegistrosAusencia.SingleOrDefaultAsync(r => r.Id == registroId && !r.Excluido, ct);
        return registro is not null && PodeAcessarContrato(registro.ContratoId) ? registro : null;
    }

    // ------------------------------------------------------------------ arquivos

    private enum PapelArquivo
    {
        Documento,
        Dispensa,
        PontoCobertura,
    }

    private sealed record ArquivoAnalisado(IFormFile Arquivo, string Extensao, string Sha256, PapelArquivo Papel);

    /// <summary>
    /// Confere extensão, tamanho e assinatura (os primeiros bytes) e calcula o SHA-256 de cada arquivo, sem copiá-lo
    /// para a memória. Mensagens citam a posição e a extensão, nunca o nome do arquivo. Erro = 400 ou 413.
    /// </summary>
    private async Task<(List<ArquivoAnalisado> Analisados, ActionResult? Erro)> AnalisarArquivosAsync(
        IReadOnlyList<IFormFile> documentos, IFormFile? dispensa, IFormFile? pontoCobertura, DadosRegistroAusencia dados, CancellationToken ct)
    {
        var todos = documentos.Select((a, i) => (Arquivo: a, Campo: $"arquivos[{i}]", Papel: PapelArquivo.Documento)).ToList();
        if (dispensa is not null && !dados.HouveCobertura)
        {
            todos.Add((dispensa, "arquivoDispensa", PapelArquivo.Dispensa));
        }

        // 4-C: mesmas extensões, limite e conferência de assinatura dos demais anexos.
        if (pontoCobertura is not null && dados.HouveCobertura)
        {
            todos.Add((pontoCobertura, "arquivoPontoCobertura", PapelArquivo.PontoCobertura));
        }

        var aceitas = RegrasUpload.Extensoes(TipoArquivo.Anexo);
        var analisados = new List<ArquivoAnalisado>();
        foreach (var (arquivo, campo, papel) in todos)
        {
            if (arquivo.Length == 0)
            {
                return ([], ErroDeValidacao([(campo, "O arquivo está vazio.")]));
            }

            var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
            if (!aceitas.Contains(extensao))
            {
                return ([], ErroDeValidacao([(campo, $"Extensão '{extensao}' não aceita aqui. Use: {string.Join(", ", aceitas)}.")]));
            }

            if (arquivo.Length > RegrasUpload.LimiteAnexoRegistro)
            {
                return ([], Problem(
                    statusCode: StatusCodes.Status413PayloadTooLarge,
                    title: "Arquivo grande demais",
                    detail: $"Cada arquivo pode ter até {RegrasUpload.LimiteAnexoRegistro / RegrasUpload.Megabyte} MB ({campo})."));
            }

            await using var leitura = arquivo.OpenReadStream();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var cabecalho = new byte[RegrasUpload.BytesCabecalho];
            var lidosCabecalho = await leitura.ReadAtLeastAsync(cabecalho, cabecalho.Length, throwOnEndOfStream: false, ct);
            hash.AppendData(cabecalho, 0, lidosCabecalho);
            var buffer = new byte[TamanhoBuffer];
            int lidos;
            while ((lidos = await leitura.ReadAsync(buffer, ct)) > 0)
            {
                hash.AppendData(buffer, 0, lidos);
            }

            if (!RegrasUpload.AssinaturaConfere(extensao, cabecalho.AsSpan(0, lidosCabecalho)))
            {
                return ([], ErroDeValidacao([(campo, $"O conteúdo não corresponde a um arquivo {extensao}.")]));
            }

            analisados.Add(new ArquivoAnalisado(arquivo, extensao, Convert.ToHexStringLower(hash.GetHashAndReset()), papel));
        }

        return (analisados, null);
    }

    /// <summary>Grava cada arquivo no armazenamento antes do registro no banco (se a gravação falhar, nada aparece).</summary>
    private async Task GravarArquivosAsync(RegistroAusencia registro, List<ArquivoAnalisado> analisados, CancellationToken ct)
    {
        foreach (var analisado in analisados)
        {
            var arquivo = new ArquivoImportado
            {
                CompetenciaId = null,
                RegistroAusenciaId = registro.Id,
                Tipo = TipoArquivo.Anexo,
                TipoAnexo = analisado.Papel switch
                {
                    PapelArquivo.Dispensa => TipoAnexo.EmailDispensa,
                    PapelArquivo.PontoCobertura => TipoAnexo.Outro,
                    _ => RegrasRegistroAusencia.TipoAnexoDoDocumento(registro.TipoDocumento),
                },
                PontoCobertura = analisado.Papel == PapelArquivo.PontoCobertura,
                NomeOriginal = NomeOriginalSeguro(analisado.Arquivo.FileName),
                TamanhoBytes = analisado.Arquivo.Length,
                Sha256 = analisado.Sha256,
                ColaboradorId = registro.ColaboradorId,
                Data = registro.DataInicio,
                EnviadoPorId = UsuarioId,
                EnviadoEm = tempo.GetUtcNow(),
                Vigente = true,
            };
            arquivo.CaminhoStorage = $"{registro.ContratoId}/registros-ausencia/{registro.Id}/{arquivo.Id}{analisado.Extensao}";

            await using (var conteudo = analisado.Arquivo.OpenReadStream())
            {
                await armazenamento.GravarAsync(arquivo.CaminhoStorage, conteudo, ct);
            }

            db.ArquivosImportados.Add(arquivo);
        }
    }

    /// <summary>Só o nome, sem pastas, e no máximo 255 caracteres (tamanho da coluna).</summary>
    private static string NomeOriginalSeguro(string nome)
    {
        var somenteNome = Path.GetFileName(nome);
        return somenteNome.Length <= 255 ? somenteNome : somenteNome[^255..];
    }

    // ------------------------------------------------------------------ DTO

    private async Task<List<RegistroAusenciaDto>> ParaDtosAsync(IReadOnlyList<RegistroAusencia> registros, CancellationToken ct)
    {
        var ids = registros.Select(r => r.Id).ToList();
        var pessoasIds = registros.Select(r => r.ColaboradorId)
            .Concat(registros.Where(r => r.SubstitutoId is not null).Select(r => r.SubstitutoId!.Value))
            .Distinct().ToList();
        var pessoas = await db.Colaboradores.AsNoTracking().Where(c => pessoasIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var cargoIds = pessoas.Values.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        var cargos = await db.Cargos.AsNoTracking().Where(c => cargoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var arquivos = (await db.ArquivosImportados.AsNoTracking()
                .Where(a => a.RegistroAusenciaId != null && ids.Contains(a.RegistroAusenciaId.Value) && !a.Excluido)
                .ToListAsync(ct))
            .OrderBy(a => a.EnviadoEm).ThenBy(a => a.Id)
            .ToLookup(a => a.RegistroAusenciaId!.Value);
        var usuarioIds = registros.Select(r => r.RegistradoPorId).Distinct().ToList();
        var usuarios = await db.Usuarios.AsNoTracking().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        var papel = Papeis.De(PerfilUsuario);
        var podeRegistrar = papel is Papel.Admin or Papel.Preposta;
        var podeConferir = papel is Papel.Admin or Papel.Fiscalizacao;

        return registros.Select(r =>
        {
            var colaborador = pessoas[r.ColaboradorId];
            var cargo = colaborador.CargoAtualId is { } cargoId && cargos.TryGetValue(cargoId, out var c) ? c.Nome : null;
            var doRegistro = arquivos[r.Id].ToList();
            var dispensa = doRegistro.FirstOrDefault(a => a.TipoAnexo == TipoAnexo.EmailDispensa);
            var ponto = doRegistro.LastOrDefault(a => a.PontoCobertura);
            var arquivoPonto = ponto is null ? null : new ArquivoRegistroDto(ponto.Id, ponto.NomeOriginal, ponto.TamanhoBytes);
            var cobertura = r.HouveCobertura && r.SubstitutoId is { } substitutoId && pessoas.TryGetValue(substitutoId, out var substituto)
                ? CoberturaRegistroDto.Com(new PessoaRefDto(substituto.Id, substituto.Nome)) with { ArquivoPonto = arquivoPonto }
                : r.HouveCobertura && r.SubstitutoNome is { } nomeExterno
                    ? CoberturaRegistroDto.Externo(new SubstitutoExternoDto(nomeExterno, r.SubstitutoFuncao)) with { ArquivoPonto = arquivoPonto }
                    : CoberturaRegistroDto.Sem(dispensa is null ? null : new DispensaRegistroDto(dispensa.Id));

            return new RegistroAusenciaDto(
                r.Id,
                new ColaboradorRegistroDto(colaborador.Id, colaborador.Nome, colaborador.Matriculas.FirstOrDefault(), cargo),
                r.DataInicio,
                r.DataFim,
                r.Fracao == 0.5m ? 0.5m : 1m, // sem os zeros da coluna (18,6)
                r.TipoDocumento,
                doRegistro.Where(a => a.TipoAnexo != TipoAnexo.EmailDispensa && !a.PontoCobertura)
                    .Select(a => new ArquivoRegistroDto(a.Id, a.NomeOriginal, a.TamanhoBytes)).ToList(),
                cobertura,
                r.Observacao,
                r.Status,
                RegrasRegistroAusencia.AcoesPermitidas(r.Status, podeRegistrar, podeConferir),
                usuarios.GetValueOrDefault(r.RegistradoPorId, "(usuário removido)"),
                r.RegistradoEm,
                r.Status == StatusRegistroAusencia.Devolvido ? r.MotivoDevolucao : null);
        }).ToList();
    }

    private ObjectResult Regra(string detalhe) =>
        Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Regra de negócio violada", detail: detalhe);
}
