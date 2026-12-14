using System.Security.Cryptography;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/04 4-D (M3-a): Excel do ponto de todos os colaboradores do mês. O arquivo é lido em memória e descartado (só o
/// SHA-256 e as contagens ficam). Auditoria só com <c>{ mes, colaboradores, dias }</c>: nunca nome, matrícula ou
/// observação.
/// </summary>
public sealed class PontoController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    /// <summary>
    /// multipart <c>arquivo</c> (.xlsx até 20 MB) e <c>mes</c> (AAAA-MM). Reimportar o mês substitui, numa transação,
    /// os dias do mês dos colaboradores presentes no arquivo (com pelo menos um dia aceito); quem ficou fora não muda.
    /// Ordem: 400 (mes, arquivo, colunas obrigatórias, arquivo ilegível) → 413 → 422 (mais de um contrato) → 409
    /// (outra importação gravou os mesmos dias ao mesmo tempo).
    /// </summary>
    [HttpPost("api/v1/ponto/importar")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("ImportacaoPonto")]
    [RequestSizeLimit(RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [RequestFormLimits(MultipartBodyLengthLimit = RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [ProducesResponseType<ImportacaoPontoResultadoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ImportacaoPontoResultadoDto>> Importar(
        [FromForm] string? mes, IFormFile? arquivo, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroDeValidacao([("mes", "Informe o mês no formato AAAA-MM, por exemplo 2026-12.")]);
        }

        var (conteudoLido, problema) = await LerPlanilhaEnviadaAsync(arquivo, ct);
        if (problema is not null)
        {
            return problema;
        }

        using var conteudo = conteudoLido!;
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(conteudo.GetBuffer().AsSpan(0, (int)conteudo.Length)));

        ResultadoLeituraPonto leitura;
        try
        {
            leitura = LeitorPontoExcel.Ler(conteudo);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            return ErroDeValidacao([("arquivo", "Não foi possível ler a planilha. Confira se o arquivo abre no Excel.")]);
        }

        if (leitura.ColunasFaltando.Count > 0)
        {
            return ErroDeValidacao([("arquivo",
                $"A primeira aba não tem o cabeçalho esperado. Faltam as colunas: {string.Join(", ", leitura.ColunasFaltando)}.")]);
        }

        var contratoId = ContratoIdsUsuario.Single();
        var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => c.ContratoId == contratoId).ToListAsync(ct);
        var resultado = ImportacaoPontoExcel.Aplicar(leitura.Linhas, colaboradores, m);
        var naoReconhecidas = resultado.TextosCarga;

        var importacao = new ImportacaoPonto(
            contratoId,
            m,
            resultado.DataCorte,
            sha256,
            new ContagensImportacaoPonto(
                resultado.Colaboradores.Count,
                resultado.Dias.Count,
                resultado.NaoVinculados.Count,
                resultado.Rejeitadas.Count,
                naoReconhecidas.Sum(t => t.Quantidade)),
            UsuarioId,
            tempo.GetUtcNow());

        await using (var transacao = await db.Database.BeginTransactionAsync(ct))
        {
            var presentes = resultado.Colaboradores.ToList();
            var inicio = m.PrimeiroDia;
            var fim = m.UltimoDia;
            await db.DiasPontoExcel
                .Where(d => d.ContratoId == contratoId && presentes.Contains(d.ColaboradorId) && d.Data >= inicio && d.Data <= fim)
                .ExecuteDeleteAsync(ct);

            db.ImportacoesPonto.Add(importacao);
            db.DiasPontoExcel.AddRange(resultado.Dias.Select(d => new DiaPontoExcel(contratoId, importacao.Id, d.ColaboradorId, d.Dados)));
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.DiaPontoExcel))
            {
                return Conflito("Outra importação do ponto gravou os mesmos dias ao mesmo tempo. Nada foi gravado; importe de novo.");
            }

            await transacao.CommitAsync(ct);
        }

        AuditarEntidadeCriada(importacao.Id);
        AuditarDetalhes(new { mes = m.ToString(), colaboradores = importacao.Colaboradores, dias = importacao.Dias });

        return Ok(new ImportacaoPontoResultadoDto(
            importacao.Id,
            m.ToString(),
            importacao.DataCorte,
            importacao.Colaboradores,
            importacao.Dias,
            resultado.NaoVinculados.Select(n => new NaoVinculadoPontoDto(n.Matricula, n.Nome)).ToList(),
            resultado.Rejeitadas.Select(r => new LinhaRejeitadaDto(r.Linha, r.Motivo)).ToList(),
            naoReconhecidas.Select(t => new TextoQuantidadeDto(t.Texto, t.Quantidade)).ToList()));
    }
}
