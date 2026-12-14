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
/// SHA-256 e as contagens ficam). Auditoria só com contagens: nunca nome, matrícula, observação ou texto da tabela.
/// <para>
/// A importação e o <c>PUT /ponto/traducoes</c> travam a linha do contrato (<c>FOR UPDATE</c>): assim a importação
/// classifica com a tabela já gravada, e o recálculo do PUT enxerga os dias já importados.
/// </para>
/// </summary>
public sealed class PontoController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    /// <summary>Teto de itens do <c>PUT /ponto/traducoes</c> (folgado: a tabela real tem poucas dezenas).</summary>
    public const int MaximoTraducoes = 500;

    /// <summary>
    /// multipart <c>arquivo</c> (.xlsx até 20 MB) e <c>mes</c> (AAAA-MM). Reimportar o mês substitui, numa transação,
    /// os dias do mês dos colaboradores presentes no arquivo (com pelo menos um dia aceito); quem ficou fora não muda.
    /// Cada dia é gravado com a <c>situacao</c> (tabela de traduções do contrato e a <c>dataCorte</c> desta importação).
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
            return ErroMes();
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

        ImportacaoPonto importacao;
        ResultadoImportacaoPonto resultado;
        await using (var transacao = await db.Database.BeginTransactionAsync(ct))
        {
            await TravarContratoAsync(contratoId, ct);
            var traducoes = await db.TraducoesOcorrenciaPonto.AsNoTracking().Where(t => t.ContratoId == contratoId).ToListAsync(ct);
            resultado = ImportacaoPontoExcel.Aplicar(leitura.Linhas, colaboradores, m, ClassificacaoDiaPonto.Indice(traducoes));

            importacao = new ImportacaoPonto(
                contratoId,
                m,
                resultado.DataCorte,
                sha256,
                new ContagensImportacaoPonto(
                    resultado.Colaboradores.Count,
                    resultado.Dias.Count,
                    resultado.NaoVinculados.Count,
                    resultado.Rejeitadas.Count,
                    resultado.NaoReconhecidas.Sum(t => t.Quantidade)),
                UsuarioId,
                tempo.GetUtcNow());

            var presentes = resultado.Colaboradores.ToList();
            var inicio = m.PrimeiroDia;
            var fim = m.UltimoDia;
            await db.DiasPontoExcel
                .Where(d => d.ContratoId == contratoId && presentes.Contains(d.ColaboradorId) && d.Data >= inicio && d.Data <= fim)
                .ExecuteDeleteAsync(ct);

            db.ImportacoesPonto.Add(importacao);
            db.DiasPontoExcel.AddRange(resultado.Dias.Select(d =>
                new DiaPontoExcel(contratoId, importacao.Id, d.ColaboradorId, d.Dados, d.Situacao)));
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
            resultado.NaoReconhecidas.Select(t => new TextoQuantidadeDto(t.Texto, t.Quantidade)).ToList()));
    }

    /// <summary>
    /// A tabela de traduções do contrato (ordenada pelo texto normalizado) e os textos da <c>Carga</c> dos dias do mês
    /// que estão como <c>OcorrenciaNaoReconhecida</c>. Mês sem importação: <c>naoReconhecidas</c> vazia.
    /// Ordem: 400 (mes) → 422 (mais de um contrato).
    /// </summary>
    [HttpGet("api/v1/ponto/traducoes")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [ProducesResponseType<TraducoesPontoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TraducoesPontoDto>> ObterTraducoes([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var traducoes = await db.TraducoesOcorrenciaPonto.AsNoTracking().Where(t => t.ContratoId == contratoId).ToListAsync(ct);
        var inicio = m.PrimeiroDia;
        var fim = m.UltimoDia;
        var textos = await db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ContratoId == contratoId && d.Data >= inicio && d.Data <= fim
                && d.Situacao == SituacaoDiaPonto.OcorrenciaNaoReconhecida)
            .OrderBy(d => d.Data) // o texto mostrado é o primeiro visto: ordem estável
            .ThenBy(d => d.ColaboradorId)
            .Select(d => d.CargaTexto)
            .ToListAsync(ct);

        return Ok(new TraducoesPontoDto(
            ParaDto(traducoes),
            ImportacaoPontoExcel.ContarTextos(textos).Select(t => new TextoQuantidadeDto(t.Texto, t.Quantidade)).ToList()));
    }

    /// <summary>
    /// Substitui a lista inteira (corpo: lista simples de <c>{ texto, tipo }</c>; lista vazia apaga tudo) e recalcula a
    /// <c>situacao</c> dos dias já importados do contrato que têm <c>Carga</c> em texto (os outros não dependem da
    /// tabela). Devolve a lista gravada. Log só com contagens. Ordem: 400 (item nulo, texto vazio ou longo, tipo
    /// ausente ou inválido, texto repetido depois de normalizar, mais de <see cref="MaximoTraducoes"/> itens) → 422
    /// (mais de um contrato) → 409 (outro PUT ao mesmo tempo).
    /// </summary>
    [HttpPut("api/v1/ponto/traducoes")]
    [Authorize(Policy = Politicas.PapelAdmin)]
    [Auditar("TraducaoOcorrenciaPonto")]
    [ProducesResponseType<IReadOnlyList<TraducaoPontoDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<IReadOnlyList<TraducaoPontoDto>>> SubstituirTraducoes(
        [FromBody] List<TraducaoPontoEntradaDto?>? corpo, CancellationToken ct)
    {
        var erros = ValidarTraducoes(corpo);
        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var novas = corpo!.Select(t => new TraducaoOcorrenciaPonto(contratoId, t!.Texto!, t.Tipo!.Value)).ToList();
        int reclassificados;
        await using (var transacao = await db.Database.BeginTransactionAsync(ct))
        {
            await TravarContratoAsync(contratoId, ct);
            await db.TraducoesOcorrenciaPonto.Where(t => t.ContratoId == contratoId).ExecuteDeleteAsync(ct);
            db.TraducoesOcorrenciaPonto.AddRange(novas);
            reclassificados = await ReclassificarDiasAsync(contratoId, ClassificacaoDiaPonto.Indice(novas), ct);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.TraducaoOcorrenciaPonto))
            {
                return Conflito("Outra alteração da tabela de traduções foi gravada ao mesmo tempo. Nada foi gravado; tente de novo.");
            }

            await transacao.CommitAsync(ct);
        }

        AuditarDetalhes(new { traducoes = novas.Count, diasReclassificados = reclassificados });
        return Ok(ParaDto(novas));
    }

    /// <summary>
    /// Reclassifica (sem gravar) os dias do contrato com <c>Carga</c> em texto, cada um com a <c>dataCorte</c> da
    /// importação que o gravou. Devolve quantos mudaram.
    /// </summary>
    private async Task<int> ReclassificarDiasAsync(
        Guid contratoId, IReadOnlyDictionary<string, TipoTraducaoPonto> indice, CancellationToken ct)
    {
        var cortes = await db.ImportacoesPonto.AsNoTracking()
            .Where(i => i.ContratoId == contratoId)
            .Select(i => new { i.Id, i.DataCorte })
            .ToDictionaryAsync(i => i.Id, i => i.DataCorte, ct);
        var dias = await db.DiasPontoExcel.Where(d => d.ContratoId == contratoId && d.CargaTexto != null).ToListAsync(ct);

        var alterados = 0;
        foreach (var dia in dias)
        {
            var situacao = ClassificacaoDiaPonto.Classificar(dia.ParaDados(), cortes[dia.ImportacaoId], indice);
            if (situacao != dia.Situacao)
            {
                dia.DefinirSituacao(situacao);
                alterados++;
            }
        }

        return alterados;
    }

    /// <summary>As mensagens citam só a posição do item, nunca o texto.</summary>
    private static List<(string Campo, string Mensagem)> ValidarTraducoes(List<TraducaoPontoEntradaDto?>? corpo)
    {
        if (corpo is null)
        {
            return [("traducoes", "Envie a lista completa de traduções (pode ser vazia).")];
        }

        if (corpo.Count > MaximoTraducoes)
        {
            return [("traducoes", $"A tabela aceita até {MaximoTraducoes} traduções.")];
        }

        var erros = new List<(string Campo, string Mensagem)>();
        var chaves = new Dictionary<string, int>();
        for (var i = 0; i < corpo.Count; i++)
        {
            var item = corpo[i];
            if (item is null)
            {
                erros.Add(($"[{i}]", "Item vazio."));
                continue;
            }

            var texto = TextoNormalizado.LimparEspacos(item.Texto);
            if (texto.Length == 0)
            {
                erros.Add(($"[{i}].texto", "Informe o texto."));
            }
            else if (texto.Length > TraducaoOcorrenciaPonto.TamanhoMaximoTexto)
            {
                erros.Add(($"[{i}].texto", $"O texto passa de {TraducaoOcorrenciaPonto.TamanhoMaximoTexto} caracteres."));
            }
            else if (!chaves.TryAdd(ClassificacaoDiaPonto.ChaveTexto(texto), i))
            {
                erros.Add(($"[{i}].texto",
                    $"Texto repetido: é igual ao do item {chaves[ClassificacaoDiaPonto.ChaveTexto(texto)]} (sem acento, maiúsculas e espaços)."));
            }

            if (item.Tipo is not { } tipo || !Enum.IsDefined(tipo))
            {
                erros.Add(($"[{i}].tipo", "Informe o tipo: Folga, Falta, Atestado, Abono, Feriado, Outro ou Ignorar."));
            }
        }

        return erros;
    }

    private static List<TraducaoPontoDto> ParaDto(IEnumerable<TraducaoOcorrenciaPonto> traducoes) => traducoes
        .OrderBy(t => t.Chave, StringComparer.Ordinal)
        .Select(t => new TraducaoPontoDto(t.Texto, t.Tipo))
        .ToList();

    private Task TravarContratoAsync(Guid contratoId, CancellationToken ct) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM contrato WHERE id = {contratoId} FOR UPDATE", ct);

    private ActionResult ErroMes() => ErroDeValidacao([("mes", "Informe o mês no formato AAAA-MM, por exemplo 2026-12.")]);
}
