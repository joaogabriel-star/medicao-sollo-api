using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Pacote;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/04 4-B (M2): o pacote do dia 28 para o DP da Sollo (Admin, Fiscalização e Preposta). Prévia em JSON, Excel
/// "Planilha Ausências" (Q36) e PDF único dos atestados. Os registros são os dos contratos do usuário; a regra de quais
/// entram está em <see cref="PacoteDia28"/>. Os arquivos vão direto na resposta (o front baixa como blob com o token),
/// com <c>Content-Disposition</c> e <c>Cache-Control: no-store</c>. Cada prévia e cada download gravam no log só
/// <c>{ mes, totalRegistros }</c>.
/// </summary>
[Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
public sealed class PacoteDia28Controller(
    MedicaoSolloDbContext db,
    IArmazenamentoArquivos armazenamento,
    ILogger<PacoteDia28Controller> logger) : ApiControllerBase
{
    /// <summary>Teto do PDF (docs/04 4-B), o mesmo do PDF único do ponto.</summary>
    public const long LimitePdf = 300 * RegrasUpload.Megabyte;

    public const string TipoXlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    [HttpGet("api/v1/pacote-dia-28")]
    [Auditar("PacoteDia28", RegistrarLeitura = true)]
    [ProducesResponseType<PacoteDia28Dto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PacoteDia28Dto>> Previa([FromQuery] string? mes, CancellationToken ct)
    {
        if (!LerMes(mes, out var m))
        {
            return ErroMes();
        }

        var itens = await CarregarAsync(m, ct);
        Auditar(m, itens);
        return Ok(new PacoteDia28Dto(
            m.ToString(),
            new PeriodoApuracaoDto(m.PrimeiroDia, m.UltimoDia),
            itens.Count,
            itens.Count(i => !i.TemDocumento),
            itens.Select(i => new ItemPacoteDia28Dto(
                i.RegistroId, i.ColaboradorId, i.NomeColaborador, i.Matricula, i.Cargo, i.TipoDocumento, i.DataInicio,
                i.DataFim, i.Dias, i.SubstitutoId, i.NomeSubstituto, i.HouveCobertura, i.TemDocumento,
                i.PontoCoberturaPendente)).ToList()));
    }

    [HttpGet("api/v1/pacote-dia-28/relatorio.xlsx")]
    [Auditar("PacoteDia28", RegistrarLeitura = true)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, TipoXlsx)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Relatorio([FromQuery] string? mes, CancellationToken ct)
    {
        if (!LerMes(mes, out var m))
        {
            return ErroMes();
        }

        var itens = await CarregarAsync(m, ct);
        var conteudo = RelatorioPacoteExcel.Gerar(m, itens);
        Auditar(m, itens);
        SemCache();
        return File(conteudo, TipoXlsx, $"pacote-dia-28-{m}-relatorio.xlsx");
    }

    /// <summary>
    /// O PDF é gravado num arquivo temporário que se apaga ao fechar (a resposta o fecha depois de enviar), um documento
    /// de entrada por vez. 413 antes de começar, se a soma dos documentos já passa do teto; ou no meio, se a saída passar.
    /// </summary>
    [HttpGet("api/v1/pacote-dia-28/atestados.pdf")]
    [Auditar("PacoteDia28", RegistrarLeitura = true)]
    [ProducesResponseType<FileStreamResult>(StatusCodes.Status200OK, "application/pdf")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Atestados([FromQuery] string? mes, CancellationToken ct)
    {
        if (!LerMes(mes, out var m))
        {
            return ErroMes();
        }

        var itens = await CarregarAsync(m, ct);
        Auditar(m, itens);
        var somaDocumentos = itens.SelectMany(i => i.Documentos).Sum(d => d.TamanhoBytes);
        if (somaDocumentos > LimitePdf)
        {
            return GrandeDemais(m);
        }

        var temporario = new FileStream(
            Path.Combine(Path.GetTempPath(), $"pacote-dia-28-{Guid.NewGuid():N}.pdf"),
            FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        try
        {
            await PdfAtestadosPacote.GerarAsync(temporario, m, itens, AbrirAsync, LimitePdf, ct);
        }
        catch (PacoteGrandeDemaisException)
        {
            await temporario.DisposeAsync();
            return GrandeDemais(m);
        }
        catch
        {
            await temporario.DisposeAsync();
            throw;
        }

        temporario.Position = 0;
        SemCache();
        return File(temporario, "application/pdf", $"pacote-dia-28-{m}-atestados.pdf");
    }

    private async Task<Stream?> AbrirAsync(DocumentoPacote documento, CancellationToken ct)
    {
        var fluxo = await armazenamento.AbrirLeituraAsync(documento.CaminhoStorage, ct);
        if (fluxo is null)
        {
            // Só o id: o nome original do arquivo pode ter nome de pessoa.
            logger.LogWarning("Pacote do dia 28: o arquivo {ArquivoId} não está no armazenamento.", documento.ArquivoId);
        }

        return fluxo;
    }

    /// <summary>Registros do mês nos contratos do usuário, com titulares, substitutos, cargos e documentos (sem a dispensa).</summary>
    private async Task<IReadOnlyList<ItemPacote>> CarregarAsync(MesCompetencia mes, CancellationToken ct)
    {
        var contratos = ContratoIdsUsuario.ToList();
        var inicio = mes.PrimeiroDia;
        var fim = mes.UltimoDia;
        var registros = await db.RegistrosAusencia.AsNoTracking()
            .Where(r => contratos.Contains(r.ContratoId) && !r.Excluido
                        && (r.Status == StatusRegistroAusencia.Registrado || r.Status == StatusRegistroAusencia.Confirmado)
                        && r.DataInicio <= fim && r.DataFim >= inicio)
            .ToListAsync(ct);

        var idsColaboradores = registros.Select(r => r.ColaboradorId)
            .Concat(registros.Where(r => r.SubstitutoId is not null).Select(r => r.SubstitutoId!.Value))
            .Distinct()
            .ToList();
        var colaboradores = await db.Colaboradores.AsNoTracking()
            .Where(c => idsColaboradores.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var idsCargos = colaboradores.Values.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        var cargos = await db.Cargos.AsNoTracking().Where(c => idsCargos.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        var idsRegistros = registros.Select(r => r.Id).ToList();
        var arquivos = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.RegistroAusenciaId != null && idsRegistros.Contains(a.RegistroAusenciaId.Value) && !a.Excluido
                        && a.TipoAnexo != TipoAnexo.EmailDispensa)
            .Select(a => new { RegistroId = a.RegistroAusenciaId!.Value, a.Id, a.CaminhoStorage, a.TamanhoBytes, a.PontoCobertura })
            .ToListAsync(ct);
        // 4-C: o ponto da cobertura não é documento da ausência (nem vai para o PDF); só marca o que falta.
        var documentos = arquivos.Where(a => !a.PontoCobertura).ToLookup(
            a => a.RegistroId,
            a => new DocumentoPacote(a.Id, a.CaminhoStorage, Path.GetExtension(a.CaminhoStorage), a.TamanhoBytes));
        var comPonto = arquivos.Where(a => a.PontoCobertura).Select(a => a.RegistroId).ToHashSet();

        return PacoteDia28.Montar(mes, registros, colaboradores, cargos, documentos, comPonto);
    }

    private static bool LerMes(string? mes, out MesCompetencia m) => MesCompetencia.TryParse(mes, out m);

    private ActionResult ErroMes() => ErroDeValidacao([("mes", "Informe o mês no formato AAAA-MM, por exemplo 2026-12.")]);

    private void Auditar(MesCompetencia mes, IReadOnlyList<ItemPacote> itens) =>
        AuditarDetalhes(new { mes = mes.ToString(), totalRegistros = itens.Count });

    private void SemCache() => Response.Headers.CacheControl = "no-store";

    private ObjectResult GrandeDemais(MesCompetencia mes) =>
        Problem(
            statusCode: StatusCodes.Status413PayloadTooLarge,
            title: "PDF grande demais",
            detail: $"O PDF dos atestados de {mes.Mes:D2}/{mes.Ano:D4} passaria de {LimitePdf / RegrasUpload.Megabyte} MB, "
                    + "o limite do pacote. Nada foi gerado. Reduza o tamanho dos documentos escaneados (por exemplo, "
                    + "digitalizando em resolução menor) ou procure o administrador.");
}
