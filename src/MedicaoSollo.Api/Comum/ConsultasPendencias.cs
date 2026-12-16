using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// Monta PendenciaDto (docs/02 seção 3.8) com as consultas auxiliares em lote: colaboradores, usuários (ciente e
/// autores) e arquivos das interações. Traz dados de colaborador: o GET que usar isto precisa de
/// <c>[Auditar("Colaborador", RegistrarLeitura = true)]</c> (regra 8 do CLAUDE.md).
/// </summary>
public static class ConsultasPendencias
{
    /// <param name="valoresVisiveis">
    /// Resultado de <c>Competencia.ValoresVisiveisPara</c>. Falso: <c>pontosImr</c> e <c>glosaSugerida</c> vão null
    /// (Sollo antes de Fechada com <c>restringirValoresSollo</c>, regra 9 do CLAUDE.md).
    /// </param>
    /// <returns>Na ordem do docs/02: colaborador (nome; sem colaborador no fim), primeira data, regra.</returns>
    public static async Task<List<PendenciaDto>> ParaDtoAsync(
        this MedicaoSolloDbContext db, IReadOnlyList<Pendencia> pendencias, bool valoresVisiveis, CancellationToken ct)
    {
        var colaboradorIds = pendencias.Where(p => p.ColaboradorId is not null).Select(p => p.ColaboradorId!.Value).Distinct().ToList();
        var colaboradores = colaboradorIds.Count == 0
            ? new Dictionary<Guid, ColaboradorPendenciaDto>()
            : await db.Colaboradores.AsNoTracking()
                .Where(c => colaboradorIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, c => new ColaboradorPendenciaDto(c.Id, c.Nome, Cpf.Mascarar(c.Cpf)), ct);

        var interacoes = pendencias.SelectMany(p => p.Interacoes).ToList();
        var anexoIds = interacoes.SelectMany(i => i.AnexoIds).Distinct().ToList();
        var anexos = anexoIds.Count == 0
            ? new List<ArquivoImportado>()
            : await db.ArquivosImportados.AsNoTracking().Where(a => anexoIds.Contains(a.Id)).ToListAsync(ct);
        var colaboradoresAnexos = await db.ColaboradoresRefAsync(anexos.Select(a => a.ColaboradorId), ct);

        var usuarioIds = pendencias.Where(p => p.CienteFiscalPorId is not null).Select(p => p.CienteFiscalPorId!.Value)
            .Concat(interacoes.Select(i => i.AutorId))
            .Concat(anexos.Select(a => a.EnviadoPorId))
            .Distinct()
            .ToList();
        var nomes = usuarioIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Usuarios.AsNoTracking().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        string Nome(Guid usuarioId) => nomes.GetValueOrDefault(usuarioId, "(usuário removido)");

        var anexosDto = anexos.ToDictionary(a => a.Id, a => a.ParaDto(Nome(a.EnviadoPorId), colaboradoresAnexos.Ref(a.ColaboradorId)));

        return pendencias
            .Select(p =>
            {
                var colaborador = p.ColaboradorId is { } id ? colaboradores.GetValueOrDefault(id) : null;
                return new PendenciaDto(
                    p.Id,
                    p.Regra,
                    p.Severidade,
                    p.Status,
                    colaborador,
                    p.Datas.Order().ToList(),
                    p.Titulo,
                    p.Texto,
                    p.SecaoOficio,
                    valoresVisiveis ? p.PontosImr : null,
                    p.IndicadorImr,
                    valoresVisiveis ? p.GlosaSugerida : null,
                    p.Advertencia,
                    p.Natureza,
                    p.Evidencias.Select(e => new EvidenciaPendenciaDto(e.ArquivoId, e.Pagina, e.Descricao)).ToList(),
                    p.CienteFiscalPorId is { } por && p.CienteFiscalEm is { } em ? new CienteFiscalDto(Nome(por), em) : null,
                    p.Interacoes
                        .OrderBy(i => i.Em)
                        .Select(i => new InteracaoPendenciaDto(
                            i.Id, Nome(i.AutorId), i.Perfil, i.Texto,
                            i.AnexoIds.Where(anexosDto.ContainsKey).Select(a => anexosDto[a]).ToList(),
                            i.Em,
                            i.Tipo,
                            i.RecebidaEm,
                            i.Origem))
                        .ToList(),
                    p.CriadaEm,
                    p.AtualizadaEm);
            })
            .OrderBy(d => d.Colaborador is null)
            .ThenBy(d => d.Colaborador?.Nome, StringComparer.CurrentCulture)
            .ThenBy(d => d.Datas.Count == 0 ? DateOnly.MaxValue : d.Datas[0])
            .ThenBy(d => d.Regra)
            .ThenBy(d => d.Id)
            .ToList();
    }
}
