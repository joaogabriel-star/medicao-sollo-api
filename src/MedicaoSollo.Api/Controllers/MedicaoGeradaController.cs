using System.Globalization;
using System.Security.Cryptography;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Medicao;
using MedicaoSollo.Infrastructure.Pacote;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/04 4-F (M4): a planilha de medição gerada pelo sistema a partir da conferência confirmada (4-E), dos valores por
/// cargo (4-B) e dos parâmetros do mês. Todas as rotas valem para o contrato único do usuário (422 com mais de um).
/// O cálculo está em <see cref="CalculoMedicaoMes"/>; a leitura do banco, em <see cref="ConsultaMedicao"/>.
/// Nenhum log leva nome, matrícula ou valor de pessoa (só contagens, o mês e o hash).
/// </summary>
public sealed class MedicaoGeradaController(
    MedicaoSolloDbContext db,
    IArmazenamentoArquivos armazenamento,
    TimeProvider tempo,
    ILogger<MedicaoGeradaController> logger) : ApiControllerBase
{
    /// <summary>Teto do PDF final, o mesmo do pacote do dia 28 (docs/04 4-F).</summary>
    public const long LimitePdf = PacoteDia28Controller.LimitePdf;

    /// <summary>Folga por registro na estimativa do PDF (rosto e páginas separadoras), antes de começar a enviar.</summary>
    public const long FolgaPorRegistro = 64 * 1024;

    public const string CodigoSemPonto = "SEM_PONTO";
    public const string CodigoConferenciaPendente = "CONFERENCIA_PENDENTE";
    public const string TituloPdf = "Medição";

    // ------------------------------------------------------------------ parâmetros do mês

    /// <summary>Texto do <see cref="ObsoleteAttribute"/> das duas rotas de parâmetros do mês.</summary>
    public const string ParametrosObsoletos =
        "Obsoleto desde a 4-H (16/12): a medição usa o VA por dia do cargo (PUT /cargos/{id}/valores) e o VT do cadastro "
        + "do colaborador (PUT /colaboradores/{id}). A rota continua respondendo nesta versão, sem efeito na medição.";

    /// <summary>
    /// Os parâmetros gravados, ou o padrão (VA null, nenhum VT). OBSOLETO (4-H): continua respondendo, sem uso na medição;
    /// a resposta leva o cabeçalho <c>Deprecation: true</c>.
    /// </summary>
    [HttpGet("api/v1/medicao/parametros")]
    [Obsolete(ParametrosObsoletos)]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [ProducesResponseType<ParametrosMedicaoDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ParametrosMedicaoDto>> Parametros([FromQuery] string? mes, CancellationToken ct)
    {
        Response.Headers["Deprecation"] = "true";
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var (va, vts, _) = await ConsultaMedicao.ParametrosDoMesAsync(db, contratoId, m, ct);
        return Ok(new ParametrosMedicaoDto(va, vts.Select(v => new VtColaboradorDto(v.ColaboradorId, v.VtGo)).ToList()));
    }

    /// <summary>
    /// Substitui os parâmetros do mês (A F P: a preposta informa VA e VT, decisão de 15/12). <c>va</c> null = sem VA.
    /// Ordem: 400 (mês, <c>va</c> negativo, item sem colaborador, VT ausente ou negativo, colaborador repetido) → 422
    /// (mais de um contrato; colaborador fora do contrato) → 409 (gravação simultânea). 204. Log só com o mês, o VA e a
    /// QUANTIDADE de VTs (nunca o valor de cada pessoa). OBSOLETO (4-H): grava como antes, mas a medição não usa mais.
    /// </summary>
    [HttpPut("api/v1/medicao/parametros")]
    [Obsolete(ParametrosObsoletos)]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("ParametrosMedicaoMes")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DefinirParametros([FromQuery] string? mes, [FromBody] ParametrosMedicaoRequest? corpo, CancellationToken ct)
    {
        Response.Headers["Deprecation"] = "true";
        var erros = new List<(string, string)>();
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            erros.Add(("mes", MensagemMes));
        }

        var va = corpo?.Va;
        if (va < 0)
        {
            erros.Add(("va", "O VA não pode ser negativo."));
        }

        var itens = corpo?.VtPorColaborador ?? [];
        var vistos = new HashSet<Guid>();
        for (var i = 0; i < itens.Count; i++)
        {
            var item = itens[i];
            if (item?.ColaboradorId is not { } id)
            {
                erros.Add(($"vtPorColaborador[{i}].colaboradorId", "Informe o colaborador."));
            }
            else if (!vistos.Add(id))
            {
                erros.Add(($"vtPorColaborador[{i}].colaboradorId", "Colaborador repetido na lista."));
            }

            if (item?.VtGo is not { } vt)
            {
                erros.Add(($"vtPorColaborador[{i}].vtGo", "Informe o VT do mês."));
            }
            else if (vt < 0)
            {
                erros.Add(($"vtPorColaborador[{i}].vtGo", "O VT não pode ser negativo."));
            }
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var ids = vistos.ToList();
        var doContrato = await db.Colaboradores.AsNoTracking()
            .Where(c => ids.Contains(c.Id) && c.ContratoId == contratoId)
            .Select(c => c.Id)
            .ToListAsync(ct);
        if (doContrato.Count != ids.Count)
        {
            return Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Regra de negócio violada",
                detail: $"{ids.Count - doContrato.Count} colaborador(es) da lista de VT não existe(m) neste contrato.");
        }

        var dia1 = m.PrimeiroDia;
        var parametros = await db.ParametrosMedicaoMes.SingleOrDefaultAsync(p => p.ContratoId == contratoId && p.Mes == dia1, ct);
        var novo = parametros is null;
        if (parametros is null)
        {
            parametros = new ParametrosMedicaoMes(contratoId, m);
            db.ParametrosMedicaoMes.Add(parametros);
        }

        parametros.Definir(
            va,
            itens.Select(i => new VtColaboradorMes { ColaboradorId = i.ColaboradorId!.Value, VtGo = i.VtGo!.Value }),
            UsuarioId,
            tempo.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.ParametrosMedicaoMes))
        {
            return Conflito("Outra pessoa gravou os parâmetros deste mês ao mesmo tempo. Recarregue e tente de novo.");
        }

        AuditarEntidadeCriada(parametros.Id);
        AuditarDetalhes(new { mes = m.ToString(), va, vts = itens.Count, novo });
        return NoContent();
    }

    // ------------------------------------------------------------------ prévia

    /// <summary>A medição do mês calculada agora (nada é gravado). Auditada como leitura de colaborador (só contagens).</summary>
    [HttpGet("api/v1/medicao/previa")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    [ProducesResponseType<MedicaoPreviaDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<MedicaoPreviaDto>> Previa([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var medicao = await ConsultaMedicao.CarregarAsync(db, contratoId, m, ct);
        AuditarDetalhes(new { mes = m.ToString(), linhas = medicao.Postos, avisos = medicao.Avisos.Count, pendentes = medicao.Pendentes });
        return Ok(new MedicaoPreviaDto(
            m.ToString(),
            medicao.Pendentes,
            medicao.Avisos.Select(a => new AvisoMedicaoDto(a.Codigo, a.Mensagem, a.ColaboradorId)).ToList(),
            medicao.Linhas.Select(l => new PostoPreviaDto(
                new ColaboradorPostoDto(l.Colaborador.Id, l.Colaborador.Nome, l.Colaborador.Matricula, l.Colaborador.Cargo),
                l.DiasFaturados, l.FaltaDias, l.FaltaHoras, l.FaltaMinutos, l.CoberturaDias, l.Valores?.TotalPosto)).ToList(),
            new TotaisPreviaDto(
                medicao.DiasFaturados, medicao.FaltaDias, medicao.FaltaHoras, medicao.FaltaMinutos, medicao.CoberturaDias,
                medicao.TotalPostosOuNulo, medicao.GlosaTotalOuNulo),
            m.DiasNoMes,
            medicao.SemPonto,
            PodeGerar(medicao)));
    }

    // ------------------------------------------------------------------ Excel

    /// <summary>
    /// O Excel no layout D18. Ordem: 400 (mês) → 422 (mais de um contrato) → 403 (<c>forcar=true</c> sem ser Admin, só
    /// quando há bloqueio) → 400 <c>motivo</c> (forçando: 10 a 1.000 caracteres) → 409 <c>SEM_PONTO</c> (nenhum dia do
    /// ponto no mês) ou <c>CONFERENCIA_PENDENTE</c> (+ <c>pendentes</c>). O Admin gera mesmo assim com
    /// <c>?forcar=true&amp;motivo=</c>: a geração fica registrada como forçada, com o motivo. Cada geração grava quem,
    /// quando e o SHA-256 do arquivo entregue (<see cref="GeracaoMedicao"/>); o log leva só contagens, o hash e o
    /// TAMANHO do motivo.
    /// </summary>
    [HttpGet("api/v1/medicao/planilha.xlsx")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("GeracaoMedicao", RegistrarLeitura = true)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, PacoteDia28Controller.TipoXlsx)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Planilha(
        [FromQuery] string? mes, [FromQuery] bool? forcar, [FromQuery] string? motivo, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var medicao = await ConsultaMedicao.CarregarAsync(db, contratoId, m, ct);
        var bloqueada = !PodeGerar(medicao);
        var forcada = bloqueada && forcar == true;
        if (forcada && Papeis.De(PerfilUsuario) != Papel.Admin)
        {
            return Proibido("Só o Admin pode gerar a planilha com a conferência incompleta.");
        }

        var motivoLimpo = motivo?.Trim() ?? string.Empty;
        if (forcada && motivoLimpo.Length is < GeracaoMedicao.MotivoMinimo or > GeracaoMedicao.MotivoMaximo)
        {
            return ErroDeValidacao([("motivo",
                $"Informe o motivo de gerar com a conferência incompleta, com {GeracaoMedicao.MotivoMinimo} a {GeracaoMedicao.MotivoMaximo} caracteres.")]);
        }

        if (bloqueada && !forcada)
        {
            return medicao.SemPonto
                ? Conflito($"Não há ponto importado em {m.Mes:D2}/{m.Ano:D4}: as faltas não foram apuradas. "
                           + "O Admin pode gerar mesmo assim (forcar=true, com motivo); a geração fica registrada como forçada.", CodigoSemPonto)
                : Conflito($"Há {medicao.Pendentes} dia(s) sem decisão na conferência de {m.Mes:D2}/{m.Ano:D4}. "
                           + "Decida todos antes de gerar; o Admin pode gerar mesmo assim (forcar=true, com motivo), e a geração fica registrada como forçada.",
                    CodigoConferenciaPendente, ("pendentes", medicao.Pendentes));
        }

        var conteudo = PlanilhaMedicaoExcel.Gerar(medicao);
        var hash = Convert.ToHexStringLower(SHA256.HashData(conteudo));
        var geracao = new GeracaoMedicao(
            contratoId, m, hash, medicao.Postos, medicao.TotalPostos, medicao.Pendentes, forcada, UsuarioId, tempo.GetUtcNow(),
            forcada ? motivoLimpo : null, medicao.GlosaTotalOuNulo, medicao.ValoresUsados);
        db.GeracoesMedicao.Add(geracao);
        await db.SaveChangesAsync(ct);

        AuditarEntidadeCriada(geracao.Id);
        if (forcada)
        {
            HttpContext.Items[FiltroAuditoria.ChaveAcao] = "Medição: geração da planilha (forçada, motivo registrado na geração)";
        }

        AuditarDetalhes(new
        {
            mes = m.ToString(), linhas = medicao.Postos, pendentes = medicao.Pendentes, semPonto = medicao.SemPonto, forcada,
            motivoTamanho = forcada ? motivoLimpo.Length : 0, sha256 = hash,
        });
        SemCache();
        return File(conteudo, PacoteDia28Controller.TipoXlsx, $"medicao-{m}.xlsx");
    }

    // ------------------------------------------------------------------ PDF final

    /// <summary>
    /// O PDF final dos atestados: só registros <c>Confirmado</c>, com o e-mail de dispensa e o ponto de quem cobriu.
    /// 413 antes de começar se a soma dos documentos (mais uma folga por registro) passa de 300 MB. Para manter a conexão
    /// viva na Railway, o PDF vai para a resposta enquanto é gerado (a cada documento). Se o teto estourar depois de a
    /// resposta começar, a conexão é abortada (o download falha em vez de entregar um PDF cortado).
    /// </summary>
    [HttpGet("api/v1/medicao/atestados.pdf")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("GeracaoMedicao", RegistrarLeitura = true)]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Atestados([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var itens = await CargaPacote.CarregarAsync(db, [contratoId], m, medicaoFinal: true, ct);
        AuditarDetalhes(new { mes = m.ToString(), totalRegistros = itens.Count, arquivo = "atestados.pdf" });
        return await EnviarPdfAsync(m, itens, $"medicao-{m}-atestados.pdf", "dos atestados confirmados", pontosCobertura: false, ct);
    }

    /// <summary>
    /// docs/04 4-H: o PDF único com os pontos anexados às coberturas do mês (PDF e imagens), por colaborador ausente
    /// (<see cref="CargaPacote.CarregarPontosCoberturaAsync"/>), cada um precedido de um rosto (quem faltou, quem cobriu).
    /// Mesmo teto (300 MB, 413 antes de começar) e mesmo envio em fluxo do PDF final: os bytes saem a cada documento, para
    /// a Railway não fechar a conexão. Log só com o mês e a contagem.
    /// </summary>
    [HttpGet("api/v1/medicao/pontos-cobertura.pdf")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("GeracaoMedicao", RegistrarLeitura = true)]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> PontosCobertura([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var itens = await CargaPacote.CarregarPontosCoberturaAsync(db, [contratoId], m, ct);
        AuditarDetalhes(new { mes = m.ToString(), totalRegistros = itens.Count, arquivo = "pontos-cobertura.pdf" });
        return await EnviarPdfAsync(m, itens, $"medicao-{m}-pontos-cobertura.pdf", "dos pontos das coberturas", pontosCobertura: true, ct);
    }

    /// <summary>
    /// Gera e envia o PDF enquanto é montado (a cada documento), com o teto de <see cref="LimitePdf"/>: 413 antes de
    /// começar pela estimativa, ou se o teto estourar antes do primeiro byte; depois disso, a conexão é abortada (o
    /// download falha em vez de entregar um PDF cortado).
    /// </summary>
    private async Task<IActionResult> EnviarPdfAsync(
        MesCompetencia m, IReadOnlyList<ItemPacote> itens, string nomeArquivo, string descricao, bool pontosCobertura, CancellationToken ct)
    {
        if (Estimativa(itens) > LimitePdf)
        {
            return GrandeDemais(m, descricao);
        }

        await using var repasse = new FluxoRepasse();
        async Task RepassarAsync(CancellationToken c)
        {
            if (!Response.HasStarted)
            {
                Response.StatusCode = StatusCodes.Status200OK;
                Response.ContentType = "application/pdf";
                var disposicao = new ContentDispositionHeaderValue("attachment");
                disposicao.SetHttpFileName(nomeArquivo);
                Response.Headers.ContentDisposition = disposicao.ToString();
                SemCache();
            }

            await repasse.RepassarAsync(Response.Body, c);
        }

        try
        {
            await PdfAtestadosPacote.GerarAsync(repasse, m, itens, AbrirAsync, LimitePdf, ct, TituloPdf, RepassarAsync, pontosCobertura);
        }
        catch (PacoteGrandeDemaisException)
        {
            if (!Response.HasStarted && repasse.Repassados == 0)
            {
                return GrandeDemais(m, descricao);
            }

            logger.LogWarning("PDF {Descricao} da medição de {Mes} passou de {Limite} MB depois de começar a ser enviado; conexão abortada.",
                descricao, m.ToString(), LimitePdf / RegrasUpload.Megabyte);
            HttpContext.Abort();
        }

        return new EmptyResult();
    }

    /// <summary>Soma dos documentos e complementos, mais uma folga por registro (rosto e separadores).</summary>
    public static long Estimativa(IReadOnlyList<ItemPacote> itens) =>
        itens.Sum(i => i.Documentos.Sum(d => d.TamanhoBytes) + i.ComplementosOuVazio.Sum(d => d.TamanhoBytes) + FolgaPorRegistro);

    private async Task<Stream?> AbrirAsync(DocumentoPacote documento, CancellationToken ct)
    {
        var fluxo = await armazenamento.AbrirLeituraAsync(documento.CaminhoStorage, ct);
        if (fluxo is null)
        {
            // Só o id: o nome original do arquivo pode ter nome de pessoa.
            logger.LogWarning("PDF final da medição: o arquivo {ArquivoId} não está no armazenamento.", documento.ArquivoId);
        }

        return fluxo;
    }

    private static bool PodeGerar(MedicaoMes medicao) => !medicao.SemPonto && medicao.Pendentes == 0;

    private const string MensagemMes = "Use o formato AAAA-MM, por exemplo 2026-11.";

    private ActionResult ErroMes() => ErroDeValidacao([("mes", MensagemMes)]);

    private void SemCache() => Response.Headers.CacheControl = "no-store";

    private ObjectResult GrandeDemais(MesCompetencia mes, string descricao) =>
        Problem(
            statusCode: StatusCodes.Status413PayloadTooLarge,
            title: "PDF grande demais",
            detail: $"O PDF {descricao} de {mes.Mes:D2}/{mes.Ano:D4} passaria de {LimitePdf / RegrasUpload.Megabyte} MB. "
                    + "Nada foi gerado. Reduza o tamanho dos documentos escaneados (por exemplo, digitalizando em resolução menor) "
                    + "ou procure o administrador.");
}
