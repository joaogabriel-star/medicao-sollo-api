using System.Security.Cryptography;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/02 seção 3.5: envio, lista, download por URL temporária e exclusão lógica de arquivos.
/// <list type="bullet">
/// <item>Planilha e ponto: uma versão vigente por competência. Um SHA-256 novo cria a versão N+1 e desativa a anterior.</item>
/// <item>O mesmo SHA-256 de novo não cria versão: devolve o registro existente (200) e o torna vigente outra vez,
/// mesmo que estivesse desativado ou excluído.</item>
/// <item>Excluir a versão vigente não reativa outra: a competência fica sem aquele arquivo até um novo envio.</item>
/// <item>Enviar e excluir: O F G sempre; a Sollo só com <c>solloOperaEnvio</c> (v0.7, revisão de 03/12). Ler e baixar: todos.</item>
/// </list>
/// </summary>
public sealed class ArquivosController(
    MedicaoSolloDbContext db,
    IArmazenamentoArquivos armazenamento,
    AssinadorUrlDownload assinador,
    IOptions<OpcoesArmazenamento> opcoes,
    TimeProvider tempo) : ApiControllerBase
{
    private const int TamanhoBuffer = 81920;

    /// <summary>Os mesmos status em que a T03 fica disponível (envio e reenvio de arquivos corrigidos).</summary>
    private static readonly StatusCompetencia[] StatusQueAceitamEnvio =
        [StatusCompetencia.Rascunho, StatusCompetencia.EmSaneamento, StatusCompetencia.Respondida];

    /// <summary>Planilha atual da Sollo (xlsx, até 20 MB). Substitui a versão anterior, que continua guardada.</summary>
    [HttpPost("api/v1/competencias/{id:guid}/arquivos/planilha")]
    [Authorize(Policy = Politicas.OperarEnvio)]
    [Auditar("Arquivo")]
    [RequestSizeLimit(RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [RequestFormLimits(MultipartBodyLengthLimit = RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<ArquivoDto>> EnviarPlanilha(Guid id, IFormFile? arquivo, CancellationToken ct) =>
        ReceberAsync(id, TipoArquivo.PlanilhaMedicao, arquivo, tipoAnexo: null, colaboradorId: null, data: null, ct);

    /// <summary>
    /// PDF único de ponto e atestados (até 300 MB), guardado sem alteração. O [RequestSizeLimit] sobe o MaxRequestBodySize
    /// do Kestrel só nesta rota (o padrão global, 30 MB, continua nas outras); o multipart grava o arquivo em disco
    /// temporário durante o envio, não na memória.
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/arquivos/ponto")]
    [Authorize(Policy = Politicas.OperarEnvio)]
    [Auditar("Arquivo")]
    [RequestSizeLimit(RegrasUpload.LimitePonto + RegrasUpload.FolgaMultipart)]
    [RequestFormLimits(MultipartBodyLengthLimit = RegrasUpload.LimitePonto + RegrasUpload.FolgaMultipart)]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<ArquivoDto>> EnviarPonto(Guid id, IFormFile? arquivo, CancellationToken ct) =>
        ReceberAsync(id, TipoArquivo.PontoPdf, arquivo, tipoAnexo: null, colaboradorId: null, data: null, ct);

    /// <summary>
    /// Um anexo por chamada (PDF ou imagem, até 10 MB): e-mails de dispensa e de compensação, TRCT, comprovantes.
    /// Campos: tipoAnexo (obrigatório), colaboradorId e data (AAAA-MM-DD), opcionais.
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/arquivos/anexos")]
    [Authorize(Policy = Politicas.OperarEnvio)]
    [Auditar("Arquivo")]
    [RequestSizeLimit(RegrasUpload.LimiteAnexo + RegrasUpload.FolgaMultipart)]
    [RequestFormLimits(MultipartBodyLengthLimit = RegrasUpload.LimiteAnexo + RegrasUpload.FolgaMultipart)]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ArquivoDto>> EnviarAnexo(
        Guid id,
        IFormFile? arquivo,
        [FromForm] TipoAnexo? tipoAnexo,
        [FromForm] Guid? colaboradorId,
        [FromForm] string? data,
        CancellationToken ct)
    {
        if (tipoAnexo is null)
        {
            return ErroDeValidacao([("tipoAnexo", "Informe o tipo do anexo (por exemplo, EmailDispensa).")]);
        }

        DateOnly? dataAnexo = null;
        if (!string.IsNullOrWhiteSpace(data))
        {
            if (!DateOnly.TryParseExact(data, "yyyy-MM-dd", out var lida))
            {
                return ErroDeValidacao([("data", "Use o formato AAAA-MM-DD, por exemplo 2026-08-15.")]);
            }

            dataAnexo = lida;
        }

        return await ReceberAsync(id, TipoArquivo.Anexo, arquivo, tipoAnexo, colaboradorId, dataAnexo, ct);
    }

    /// <summary>Arquivos da competência (todas as versões não excluídas). Filtro ?tipo=Anexo.</summary>
    [HttpGet("api/v1/competencias/{id:guid}/arquivos")]
    [Auditar("Arquivo", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<IReadOnlyList<ArquivoDto>>> Listar(Guid id, [FromQuery] TipoArquivo? tipo, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        var consulta = db.ArquivosImportados.AsNoTracking().Where(a => a.CompetenciaId == id && !a.Excluido);
        if (tipo is not null)
        {
            consulta = consulta.Where(a => a.Tipo == tipo);
        }

        var arquivos = await consulta.OrderBy(a => a.Tipo).ThenBy(a => a.EnviadoEm).ToListAsync(ct);
        var nomes = await NomesUsuariosAsync(arquivos.Select(a => a.EnviadoPorId), ct);
        var colaboradores = await db.ColaboradoresRefAsync(arquivos.Select(a => a.ColaboradorId), ct);

        return Ok(arquivos.Select(a => a.ParaDto(Nome(nomes, a.EnviadoPorId), colaboradores.Ref(a.ColaboradorId))).ToList());
    }

    /// <summary>
    /// URL temporária (5 min) para abrir o arquivo. É aqui que o acesso é autorizado e registrado no LogAcesso;
    /// a URL devolvida funciona sem cabeçalho Authorization, como a URL assinada de um bucket.
    /// Para abrir uma página do PDF, o front acrescenta "#page=N".
    /// </summary>
    /// <remarks>
    /// D35 (M1): arquivos de registro de ausência só para Admin, Fiscalização e Preposta; a preposta só baixa esses
    /// (os da competência continuam fechados para ela, 403). Leitura e Sollo não veem registros de ausência (403).
    /// </remarks>
    [HttpGet("api/v1/arquivos/{arquivoId:guid}/download")]
    [AcessoPreposta]
    [Auditar("Arquivo", RegistrarLeitura = true, ParametroId = "arquivoId")]
    public async Task<ActionResult<UrlDownloadDto>> Download(Guid arquivoId, CancellationToken ct)
    {
        var papel = Papeis.De(PerfilUsuario);
        var arquivo = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.Id == arquivoId && !a.Excluido)
            .Select(a => new { a.RegistroAusenciaId })
            .SingleOrDefaultAsync(ct);
        if (arquivo?.RegistroAusenciaId is { } idRegistro)
        {
            var registro = await db.RegistrosAusencia.AsNoTracking()
                .SingleOrDefaultAsync(r => r.Id == idRegistro && !r.Excluido, ct);
            if (registro is null || !PodeAcessarContrato(registro.ContratoId))
            {
                return NaoEncontrado("Arquivo");
            }

            if (papel is not (Papel.Admin or Papel.Fiscalizacao or Papel.Preposta))
            {
                return Proibido("Registros de ausência são vistos só por admin, fiscalização e preposta.");
            }

            return UrlTemporaria(arquivoId);
        }

        if (await CarregarAcessivelAsync(arquivoId, ct) is not { } acessivel)
        {
            return NaoEncontrado("Arquivo");
        }

        if (papel == Papel.Preposta)
        {
            return Proibido("A preposta baixa só os arquivos dos registros de ausência.");
        }

        return UrlTemporaria(acessivel.Arquivo.Id);
    }

    private ActionResult<UrlDownloadDto> UrlTemporaria(Guid arquivoId)
    {
        // Segundos inteiros: o token guarda a expiração em segundos Unix.
        var expiraEm = DateTimeOffset.FromUnixTimeSeconds(
            tempo.GetUtcNow().AddMinutes(opcoes.Value.ValidadeUrlMinutos).ToUnixTimeSeconds());
        var token = assinador.Gerar(arquivoId, UsuarioId, expiraEm);
        var url = $"{Request.Scheme}://{Request.Host}{Request.PathBase}/api/v1/arquivos/conteudo?t={Uri.EscapeDataString(token)}";

        HttpContext.Items[FiltroAuditoria.ChaveFinalidade] = "Download";
        return Ok(new UrlDownloadDto(url, expiraEm));
    }

    /// <summary>
    /// Conteúdo do arquivo pela URL temporária. Anônima de propósito: o navegador abre a URL num iframe ou
    /// numa aba nova, sem cabeçalho Authorization. Token inválido, adulterado ou vencido → 404.
    /// </summary>
    [HttpGet("api/v1/arquivos/conteudo")]
    [AllowAnonymous]
    [Auditar("Arquivo", Ignorar = true)]
    public async Task<IActionResult> Conteudo([FromQuery(Name = "t")] string? token, CancellationToken ct)
    {
        if (!assinador.TentarValidar(token, tempo.GetUtcNow(), out var arquivoId, out _))
        {
            return LinkInvalido();
        }

        var arquivo = await db.ArquivosImportados.AsNoTracking().SingleOrDefaultAsync(a => a.Id == arquivoId && !a.Excluido, ct);
        if (arquivo is null || await armazenamento.AbrirLeituraAsync(arquivo.CaminhoStorage, ct) is not { } conteudo)
        {
            return LinkInvalido();
        }

        var cabecalhos = Response.Headers;
        cabecalhos.CacheControl = "no-store";
        cabecalhos.XContentTypeOptions = "nosniff";
        cabecalhos["Referrer-Policy"] = "no-referrer"; // a URL com o token não vaza para outros sites
        var disposicao = new ContentDispositionHeaderValue("inline"); // inline: o "#page=N" funciona no visualizador
        disposicao.SetHttpFileName(arquivo.NomeOriginal);
        cabecalhos.ContentDisposition = disposicao.ToString();

        return File(conteudo, RegrasUpload.ContentType(Path.GetExtension(arquivo.CaminhoStorage)), enableRangeProcessing: true);
    }

    /// <summary>Exclusão lógica, só em Rascunho. Não reativa a versão anterior.</summary>
    [HttpDelete("api/v1/arquivos/{arquivoId:guid}")]
    [Authorize(Policy = Politicas.OperarEnvio)]
    [Auditar("Arquivo", ParametroId = "arquivoId")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Excluir(Guid arquivoId, CancellationToken ct)
    {
        if (await CarregarAcessivelAsync(arquivoId, ct) is not { } acessivel)
        {
            return NaoEncontrado("Arquivo");
        }

        if (await ExigirOperacaoEnvioAsync(db, acessivel.Competencia.ContratoId, ct) is { } proibido)
        {
            return proibido;
        }

        if (acessivel.Competencia.Status != StatusCompetencia.Rascunho)
        {
            return Conflito("Arquivos só podem ser excluídos com a competência em Rascunho.");
        }

        var arquivo = acessivel.Arquivo;
        arquivo.Excluido = true;
        arquivo.ExcluidoEm = tempo.GetUtcNow();
        arquivo.ExcluidoPorId = UsuarioId;
        arquivo.Vigente = false;
        await db.SaveChangesAsync(ct);

        return NoContent();
    }

    private async Task<ActionResult<ArquivoDto>> ReceberAsync(
        Guid competenciaId,
        TipoArquivo tipo,
        IFormFile? arquivo,
        TipoAnexo? tipoAnexo,
        Guid? colaboradorId,
        DateOnly? data,
        CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == competenciaId, ct);
        if (competencia is null || !PodeAcessarContrato(competencia.ContratoId))
        {
            return NaoEncontrado("Competência");
        }

        if (await ExigirOperacaoEnvioAsync(db, competencia.ContratoId, ct) is { } proibido)
        {
            return proibido;
        }

        if (!StatusQueAceitamEnvio.Contains(competencia.Status))
        {
            return Conflito($"A competência está em {competencia.Status}. Arquivos só podem ser enviados em Rascunho, EmSaneamento ou Respondida.");
        }

        if (arquivo is null || arquivo.Length == 0)
        {
            return ErroDeValidacao([("arquivo", "Envie um arquivo não vazio no campo 'arquivo'.")]);
        }

        // Mensagens citam só a extensão, nunca o nome do arquivo (que pode ter dados pessoais).
        var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        var aceitas = RegrasUpload.Extensoes(tipo);
        if (!aceitas.Contains(extensao))
        {
            return ErroDeValidacao([("arquivo", $"Extensão '{extensao}' não aceita aqui. Use: {string.Join(", ", aceitas)}.")]);
        }

        var limite = RegrasUpload.Limite(tipo);
        if (arquivo.Length > limite)
        {
            return Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Arquivo grande demais",
                detail: $"O limite para este tipo de arquivo é de {limite / RegrasUpload.Megabyte} MB.");
        }

        if (colaboradorId is not null &&
            !await db.Colaboradores.AnyAsync(c => c.Id == colaboradorId && c.ContratoId == competencia.ContratoId, ct))
        {
            return Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Regra de negócio violada",
                detail: "O colaborador informado não existe neste contrato.");
        }

        var (sha256, assinaturaConfere) = await AnalisarAsync(arquivo, extensao, ct);
        if (!assinaturaConfere)
        {
            return ErroDeValidacao([("arquivo", $"O conteúdo não corresponde a um arquivo {extensao}.")]);
        }

        var existente = await db.ArquivosImportados
            .Where(a => a.CompetenciaId == competenciaId && a.Tipo == tipo && a.Sha256 == sha256)
            .OrderByDescending(a => a.Versao)
            .FirstOrDefaultAsync(ct);

        if (existente is not null)
        {
            await TornarVigenteAsync(existente, ct);
            await db.SaveChangesAsync(ct);
            return Ok(await ParaDtoAsync(existente, ct));
        }

        var novo = new ArquivoImportado
        {
            CompetenciaId = competenciaId,
            Tipo = tipo,
            TipoAnexo = tipo == TipoArquivo.Anexo ? tipoAnexo : null,
            NomeOriginal = NomeOriginalSeguro(arquivo.FileName),
            TamanhoBytes = arquivo.Length,
            Sha256 = sha256,
            ColaboradorId = colaboradorId,
            Data = data,
            EnviadoPorId = UsuarioId,
            EnviadoEm = tempo.GetUtcNow(),
            Vigente = true,
        };
        novo.CaminhoStorage = $"{competencia.ContratoId}/{competencia.Id}/{novo.Id}{extensao}";

        if (RegrasUpload.TemVersaoUnica(tipo))
        {
            var ultimaVersao = await db.ArquivosImportados
                .Where(a => a.CompetenciaId == competenciaId && a.Tipo == tipo)
                .MaxAsync(a => (int?)a.Versao, ct);
            novo.Versao = (ultimaVersao ?? 0) + 1;
            await DesativarVigentesAsync(competenciaId, tipo, exceto: null, ct);
        }

        // Grava o arquivo antes do registro: se a gravação falhar, nada aparece no banco.
        await using (var conteudo = arquivo.OpenReadStream())
        {
            await armazenamento.GravarAsync(novo.CaminhoStorage, conteudo, ct);
        }

        db.ArquivosImportados.Add(novo);
        await db.SaveChangesAsync(ct);

        AuditarEntidadeCriada(novo.Id);
        return StatusCode(StatusCodes.Status201Created, await ParaDtoAsync(novo, ct));
    }

    /// <summary>Reenvio de um SHA-256 já conhecido: o registro volta a ser o vigente (e deixa de estar excluído).</summary>
    private async Task TornarVigenteAsync(ArquivoImportado arquivo, CancellationToken ct)
    {
        if (RegrasUpload.TemVersaoUnica(arquivo.Tipo) && !arquivo.Vigente)
        {
            await DesativarVigentesAsync(arquivo.CompetenciaId!.Value, arquivo.Tipo, exceto: arquivo.Id, ct);
        }

        arquivo.Vigente = true;
        arquivo.Excluido = false;
        arquivo.ExcluidoEm = null;
        arquivo.ExcluidoPorId = null;
    }

    private async Task DesativarVigentesAsync(Guid competenciaId, TipoArquivo tipo, Guid? exceto, CancellationToken ct)
    {
        var vigentes = await db.ArquivosImportados
            .Where(a => a.CompetenciaId == competenciaId && a.Tipo == tipo && a.Vigente && (exceto == null || a.Id != exceto))
            .ToListAsync(ct);

        foreach (var vigente in vigentes)
        {
            vigente.Vigente = false;
        }
    }

    /// <summary>Lê o arquivo uma vez: calcula o SHA-256 sem carregá-lo inteiro na memória e confere os primeiros bytes.</summary>
    private static async Task<(string Sha256, bool AssinaturaConfere)> AnalisarAsync(IFormFile arquivo, string extensao, CancellationToken ct)
    {
        await using var leitura = arquivo.OpenReadStream();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        var cabecalho = new byte[RegrasUpload.BytesCabecalho];
        var bytesCabecalho = await leitura.ReadAtLeastAsync(cabecalho, cabecalho.Length, throwOnEndOfStream: false, ct);
        hash.AppendData(cabecalho, 0, bytesCabecalho);

        var buffer = new byte[TamanhoBuffer];
        int lidos;
        while ((lidos = await leitura.ReadAsync(buffer, ct)) > 0)
        {
            hash.AppendData(buffer, 0, lidos);
        }

        var sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
        return (sha256, RegrasUpload.AssinaturaConfere(extensao, cabecalho.AsSpan(0, bytesCabecalho)));
    }

    private async Task<(ArquivoImportado Arquivo, Competencia Competencia)?> CarregarAcessivelAsync(Guid arquivoId, CancellationToken ct)
    {
        var arquivo = await db.ArquivosImportados.SingleOrDefaultAsync(a => a.Id == arquivoId && !a.Excluido, ct);
        if (arquivo?.CompetenciaId is not { } competenciaId)
        {
            return null; // arquivos fora de competência (comprovantes de qualificação) chegam depois
        }

        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == competenciaId, ct);
        return competencia is not null && PodeAcessarContrato(competencia.ContratoId) ? (arquivo, competencia) : null;
    }

    private async Task<ArquivoDto> ParaDtoAsync(ArquivoImportado arquivo, CancellationToken ct)
    {
        var nomes = await NomesUsuariosAsync([arquivo.EnviadoPorId], ct);
        var colaboradores = await db.ColaboradoresRefAsync([arquivo.ColaboradorId], ct);
        return arquivo.ParaDto(Nome(nomes, arquivo.EnviadoPorId), colaboradores.Ref(arquivo.ColaboradorId));
    }

    private async Task<Dictionary<Guid, string>> NomesUsuariosAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var distintos = ids.Distinct().ToList();
        return await db.Usuarios.AsNoTracking()
            .Where(u => distintos.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
    }

    private static string Nome(Dictionary<Guid, string> nomes, Guid usuarioId) =>
        nomes.GetValueOrDefault(usuarioId, "(usuário removido)");

    /// <summary>Só o nome, sem pastas, e no máximo 255 caracteres (tamanho da coluna).</summary>
    private static string NomeOriginalSeguro(string nome)
    {
        var somenteNome = Path.GetFileName(nome);
        return somenteNome.Length <= 255 ? somenteNome : somenteNome[^255..];
    }

    private ObjectResult LinkInvalido() =>
        Problem(statusCode: StatusCodes.Status404NotFound, title: "Link inválido ou vencido", detail: "Peça um novo link de download.");
}
