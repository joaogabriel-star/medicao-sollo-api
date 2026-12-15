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
    /// A tabela de traduções do contrato (ordenada pelo texto normalizado) e os textos da <c>Carga</c> e das
    /// <c>Observações</c> que ela não traduz (4-D bis, regra 3): do mês, ou de todos os meses importados sem <c>mes</c>
    /// (docs/04 4-D, formato de 14/12). Mês sem importação: <c>naoReconhecidas</c> vazia. Ordem: 400 (mes inválido) → 422 (mais de um
    /// contrato).
    /// </summary>
    [HttpGet("api/v1/ponto/traducoes")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [ProducesResponseType<TraducoesPontoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<TraducoesPontoDto>> ObterTraducoes([FromQuery] string? mes, CancellationToken ct)
    {
        var inicio = DateOnly.MinValue;
        var fim = DateOnly.MaxValue;
        if (mes is not null)
        {
            if (!MesCompetencia.TryParse(mes, out var m))
            {
                return ErroMes();
            }

            inicio = m.PrimeiroDia;
            fim = m.UltimoDia;
        }

        if (ExigirContratoUnico(out var contratoId) is { } problema)
        {
            return problema;
        }

        var traducoes = await db.TraducoesOcorrenciaPonto.AsNoTracking().Where(t => t.ContratoId == contratoId).ToListAsync(ct);
        var dias = await db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ContratoId == contratoId && d.Data >= inicio && d.Data <= fim
                && (d.CargaTexto != null || d.Observacao != null))
            .OrderBy(d => d.Data) // o texto mostrado é o primeiro visto: ordem estável
            .ThenBy(d => d.ColaboradorId)
            .Select(d => new { d.CargaTexto, d.Observacao })
            .ToListAsync(ct);
        var indice = ClassificacaoDiaPonto.Indice(traducoes);
        var textos = dias.SelectMany(d => ClassificacaoDiaPonto.TextosSemTraducao(d.CargaTexto, d.Observacao, indice));

        return Ok(new TraducoesPontoDto(
            ParaDto(traducoes),
            ImportacaoPontoExcel.ContarTextos(textos).Select(t => new TextoQuantidadeDto(t.Texto, t.Quantidade)).ToList()));
    }

    /// <summary>
    /// Substitui a lista inteira (corpo: array puro de <c>{ texto, tipo }</c>; vazio apaga tudo) e recalcula a
    /// <c>situacao</c> dos dias já importados do contrato que têm <c>Carga</c> em texto ou <c>Observações</c> (os outros não dependem da
    /// tabela). 204 (docs/04 4-D, formato de 14/12). Log só com contagens. Ordem: 400 (item nulo, texto vazio ou longo,
    /// tipo ausente ou inválido, texto repetido depois de normalizar, mais de <see cref="MaximoTraducoes"/> itens) → 422
    /// (mais de um contrato) → 409 (outro PUT ao mesmo tempo).
    /// </summary>
    [HttpPut("api/v1/ponto/traducoes")]
    [Authorize(Policy = Politicas.PapelAdmin)]
    [Auditar("TraducaoOcorrenciaPonto")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult> SubstituirTraducoes(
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
        return NoContent();
    }

    /// <summary>
    /// Histórico das importações do mês (dos contratos do usuário), da mais recente para a mais antiga: quem, quando e as
    /// contagens. Sem arquivo e sem dado de colaborador (por isso sem auditoria de leitura). 400 sem <c>mes</c>.
    /// </summary>
    [HttpGet("api/v1/ponto/importacoes")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [ProducesResponseType<IReadOnlyList<ImportacaoPontoDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ImportacaoPontoDto>>> ListarImportacoes([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        var contratoIds = ContratoIdsUsuario.ToList();
        var primeiroDia = m.PrimeiroDia;
        var importacoes = await db.ImportacoesPonto.AsNoTracking()
            .Where(i => contratoIds.Contains(i.ContratoId) && i.Mes == primeiroDia)
            .Join(db.Usuarios, i => i.ImportadoPorId, u => u.Id, (i, u) => new { Importacao = i, Usuario = u.Nome })
            .OrderByDescending(x => x.Importacao.ImportadoEm)
            .ThenByDescending(x => x.Importacao.Id)
            .ToListAsync(ct);

        return Ok(importacoes.Select(x => new ImportacaoPontoDto(
            x.Importacao.Id,
            m.ToString(),
            x.Importacao.DataCorte,
            x.Usuario,
            x.Importacao.ImportadoEm,
            x.Importacao.Colaboradores,
            x.Importacao.Dias,
            x.Importacao.NaoVinculados,
            x.Importacao.Rejeitadas,
            x.Importacao.NaoReconhecidas)).ToList());
    }

    /// <summary>
    /// Um item por colaborador com dia gravado no mês (dos contratos do usuário), por nome sem acento; mês sem
    /// importação = lista vazia. Lê dado de colaborador: auditado, só com <c>{ mes, colaboradores, dias }</c>. 400 sem
    /// <c>mes</c>.
    /// </summary>
    [HttpGet("api/v1/ponto/resumo")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    [ProducesResponseType<IReadOnlyList<ResumoPontoColaboradorDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ResumoPontoColaboradorDto>>> Resumo([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        var contratoIds = ContratoIdsUsuario.ToList();
        var inicio = m.PrimeiroDia;
        var fim = m.UltimoDia;
        var dias = await db.DiasPontoExcel.AsNoTracking()
            .Where(d => contratoIds.Contains(d.ContratoId) && d.Data >= inicio && d.Data <= fim)
            .Select(d => new { d.ColaboradorId, d.Situacao, d.SaldoMinutos })
            .ToListAsync(ct);
        var ids = dias.Select(d => d.ColaboradorId).Distinct().ToList();
        var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => ids.Contains(c.Id)).ToListAsync(ct);
        var porColaborador = dias.ToLookup(d => d.ColaboradorId);

        var itens = colaboradores
            .Select(c =>
            {
                var contagem = ConsultaPontoExcel.Contar(porColaborador[c.Id].Select(d => (d.Situacao, d.SaldoMinutos)));
                return new ResumoPontoColaboradorDto(
                    c.Id, c.Nome, c.Matriculas.FirstOrDefault(),
                    contagem.Trabalhados, contagem.Folgas, contagem.Ocorrencias, contagem.SemBatida,
                    contagem.BatidasIncompletas, contagem.NaoReconhecidas, contagem.SaldoMinutos);
            })
            .OrderBy(i => TextoNormalizado.Normalizar(i.Nome), StringComparer.Ordinal)
            .ThenBy(i => i.ColaboradorId)
            .ToList();

        AuditarDetalhes(new { mes = m.ToString(), colaboradores = itens.Count, dias = dias.Count });
        return Ok(itens);
    }

    /// <summary>
    /// Os dias gravados do colaborador no mês, por data. Ordem: 400 (mes, colaboradorId) → 404 (colaborador inexistente ou
    /// de outro contrato). Colaborador sem dia no mês = lista vazia. Auditado com o id do colaborador e só
    /// <c>{ mes, colaboradores, dias }</c> (a observação nunca vai para o log).
    /// </summary>
    [HttpGet("api/v1/ponto")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    [ProducesResponseType<IReadOnlyList<DiaPontoExcelDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<DiaPontoExcelDto>>> Dias(
        [FromQuery] string? mes, [FromQuery] Guid? colaboradorId, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        if (colaboradorId is not { } id || id == Guid.Empty)
        {
            return ErroDeValidacao([("colaboradorId", "Informe o colaborador.")]);
        }

        var contratoIds = ContratoIdsUsuario.ToList();
        if (!await db.Colaboradores.AnyAsync(c => c.Id == id && contratoIds.Contains(c.ContratoId), ct))
        {
            return NaoEncontrado("Colaborador");
        }

        var inicio = m.PrimeiroDia;
        var fim = m.UltimoDia;
        var dias = await db.DiasPontoExcel.AsNoTracking()
            .Where(d => d.ColaboradorId == id && d.Data >= inicio && d.Data <= fim)
            .OrderBy(d => d.Data)
            .ToListAsync(ct);

        AuditarEntidadeCriada(id); // não é criação: só leva o id do colaborador lido para o LogAcesso
        AuditarDetalhes(new { mes = m.ToString(), colaboradores = 1, dias = dias.Count });
        return Ok(dias.Select(d => new DiaPontoExcelDto(
            d.Data,
            ConsultaPontoExcel.DiaSemana(d.Data),
            d.Jornada,
            d.Origem,
            ConsultaPontoExcel.Hora(d.Entrada1),
            ConsultaPontoExcel.Hora(d.Saida1),
            ConsultaPontoExcel.Hora(d.Entrada2),
            ConsultaPontoExcel.Hora(d.Saida2),
            d.CargaMinutos,
            d.CargaTexto,
            d.NormaisMinutos ?? 0,
            d.SaldoMinutos ?? 0,
            d.TotalExtraMinutos ?? 0,
            d.Observacao,
            d.Situacao,
            d.BatidaEditada)).ToList());
    }

    /// <summary>
    /// Reclassifica (sem gravar) os dias do contrato com <c>Carga</c> em texto ou com <c>Observações</c> (os únicos que
    /// dependem da tabela, 4-D bis regra 3), cada um com a <c>dataCorte</c> da importação que o gravou. Devolve quantos mudaram.
    /// </summary>
    private async Task<int> ReclassificarDiasAsync(
        Guid contratoId, IReadOnlyDictionary<string, TipoTraducaoPonto> indice, CancellationToken ct)
    {
        var cortes = await db.ImportacoesPonto.AsNoTracking()
            .Where(i => i.ContratoId == contratoId)
            .Select(i => new { i.Id, i.DataCorte })
            .ToDictionaryAsync(i => i.Id, i => i.DataCorte, ct);
        var dias = await db.DiasPontoExcel
            .Where(d => d.ContratoId == contratoId && (d.CargaTexto != null || d.Observacao != null))
            .ToListAsync(ct);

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
