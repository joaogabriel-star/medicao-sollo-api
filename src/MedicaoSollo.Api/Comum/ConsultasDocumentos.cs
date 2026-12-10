using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using AnexoAvulso = MedicaoSollo.Infrastructure.Conferencia.AnexoAvulso;
using SituacaoDocumentos = MedicaoSollo.Infrastructure.Conferencia.SituacaoDocumentos;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// Etapa 3c, passo 4 (docs/02 3.5-A, v0.8): atestados com contexto. A situação de cada dia é calculada na leitura
/// (<see cref="SituacaoDocumentos"/>), a partir das ocorrências do último processamento e do estado ATUAL das páginas
/// anexas: uma confirmação feita na T03 aparece sem reprocessar. Traz dados de colaborador: o GET é auditado.
/// </summary>
public static class ConsultasDocumentos
{
    /// <summary>"Outros documentos" da competência com colaborador e data (comprovam o dia, se de tipo compatível).</summary>
    public static Task<List<AnexoAvulso>> AnexosAvulsosAsync(this MedicaoSolloDbContext db, Guid competenciaId, CancellationToken ct) =>
        db.ArquivosImportados.AsNoTracking()
            .Where(a => a.CompetenciaId == competenciaId && a.Tipo == TipoArquivo.Anexo && !a.Excluido
                        && a.ColaboradorId != null && a.Data != null)
            .Select(a => new AnexoAvulso(a.Id, a.ColaboradorId!.Value, a.Data!.Value, a.TipoAnexo))
            .ToListAsync(ct);

    /// <summary><c>PaginaAnexaDto.datas</c> de todas as páginas da competência.</summary>
    public static async Task<IReadOnlyDictionary<Guid, IReadOnlyList<DateOnly>>> DatasDasPaginasAsync(
        this MedicaoSolloDbContext db, Guid competenciaId, IReadOnlyCollection<PaginaAnexa> paginas, CancellationToken ct)
    {
        if (!paginas.Any(p => p.Status == StatusVinculo.Confirmado))
        {
            return new Dictionary<Guid, IReadOnlyList<DateOnly>>();
        }

        var ocorrencias = await db.Ocorrencias.AsNoTracking()
            .Where(o => o.CompetenciaId == competenciaId && o.PaginaAnexaId != null)
            .ToListAsync(ct);
        return SituacaoDocumentos.DatasComprovadas(ocorrencias, paginas);
    }

    /// <summary>
    /// <c>DocumentosColaboradorDto[]</c>: um item por colaborador com dia que exige documento ou com página anexa
    /// sugerida ou confirmada (dono efetivo). Ordem: quem tem dia <c>SemDocumento</c> ou <c>Sugerido</c> primeiro, depois
    /// nome. <paramref name="situacao"/>: só os colaboradores com pelo menos um dia nessa situação.
    /// </summary>
    public static async Task<List<DocumentosColaboradorDto>> DocumentosPorColaboradorAsync(
        this MedicaoSolloDbContext db, Guid competenciaId, SituacaoDocumento? situacao, CancellationToken ct)
    {
        var ocorrencias = await db.Ocorrencias.AsNoTracking()
            .Where(o => o.CompetenciaId == competenciaId && (o.DocumentoExigido != null || o.PaginaAnexaId != null))
            .ToListAsync(ct);
        var paginas = await db.PaginasAnexas.AsNoTracking()
            .Where(p => p.CompetenciaId == competenciaId)
            .OrderBy(p => p.PaginaInicial)
            .ToListAsync(ct);
        var avulsos = await db.AnexosAvulsosAsync(competenciaId, ct);

        var dias = SituacaoDocumentos.Calcular(ocorrencias, paginas, avulsos);
        var datas = SituacaoDocumentos.DatasComprovadas(ocorrencias, paginas);
        var diasPorColaborador = dias.ToLookup(d => d.ColaboradorId);
        var paginasPorDono = paginas
            .Where(p => p.Status is StatusVinculo.Confirmado or StatusVinculo.Sugerido)
            .Where(p => Dono(p) is not null)
            .ToLookup(p => Dono(p)!.Value);

        var colaboradorIds = diasPorColaborador.Select(g => g.Key).Concat(paginasPorDono.Select(g => g.Key)).Distinct().ToList();
        var pessoas = await db.ColaboradoresRefAsync(
            colaboradorIds.Select(id => (Guid?)id).Concat(paginas.SelectMany(p => new[] { p.ColaboradorId, p.ColaboradorSugeridoId })), ct);
        var cartoes = (await db.CartoesPonto.AsNoTracking()
                .Where(c => c.CompetenciaId == competenciaId && c.ColaboradorId != null)
                .Select(c => new { ColaboradorId = c.ColaboradorId!.Value, c.ArquivoId, c.PaginaPdf })
                .ToListAsync(ct))
            .GroupBy(c => c.ColaboradorId)
            .ToDictionary(g => g.Key, g => g.MinBy(c => c.PaginaPdf)!);

        var itens = new List<DocumentosColaboradorDto>();
        foreach (var id in colaboradorIds)
        {
            if (pessoas.Ref(id) is not { } colaborador)
            {
                continue;
            }

            var seus = diasPorColaborador[id].ToList();
            var suasPaginas = paginasPorDono[id].ToList();
            itens.Add(new DocumentosColaboradorDto(
                colaborador,
                SituacaoDocumentos.Resumo(seus, suasPaginas.Count),
                cartoes.TryGetValue(id, out var c) ? new CartaoPaginaDto(c.ArquivoId, c.PaginaPdf) : null,
                seus.Select(d => new DiaDocumentoDto(d.Data, d.Tipo, d.Fracao, d.Situacao, d.PaginaAnexaIds, d.AnexoIds)).ToList(),
                suasPaginas.Select(p => p.ParaDto(pessoas, datas)).ToList(),
                new ContagensDocumentosDto(
                    seus.Count(d => d.Situacao == SituacaoDocumento.Comprovado),
                    seus.Count(d => d.Situacao == SituacaoDocumento.Sugerido),
                    seus.Count(d => d.Situacao == SituacaoDocumento.SemDocumento))));
        }

        return itens
            .Where(i => situacao is null || i.Dias.Any(d => d.Situacao == situacao))
            .OrderBy(i => i.Contagens.SemDocumento + i.Contagens.Sugeridos > 0 ? 0 : 1)
            .ThenBy(i => i.Colaborador.Nome, StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), ignoreCase: true))
            .ThenBy(i => i.Colaborador.Id)
            .ToList();
    }

    /// <summary>Dono efetivo: o confirmado, ou o sugerido enquanto ninguém decidiu.</summary>
    private static Guid? Dono(PaginaAnexa p) =>
        p.Status == StatusVinculo.Confirmado ? p.ColaboradorId : p.ColaboradorSugeridoId;
}
