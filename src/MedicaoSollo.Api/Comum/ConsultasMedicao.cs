using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Conferencia.Imr;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// Leituras da medição e do IMR (docs/02 seções 3.7 e 3.10). Não aplicam a restrição de valores da Sollo:
/// quem chama confere <c>Competencia.ValoresVisiveisPara</c> antes (regra 9 do CLAUDE.md).
/// </summary>
public static class ConsultasMedicao
{
    /// <summary>
    /// Valor cheio = soma de E (ValorPosto); total faturável = soma de P (TotalPosto, C01); glosa = soma de E − P (C02).
    /// Cada linha já vem arredondada a 2 casas, então os totais fecham com a planilha. Competência sem linhas fica
    /// fora do dicionário (null no DTO = "ainda não processada").
    /// </summary>
    public static async Task<Dictionary<Guid, TotaisCompetenciaDto>> TotaisAsync(
        this MedicaoSolloDbContext db, IReadOnlyCollection<Guid> competenciaIds, CancellationToken ct)
    {
        if (competenciaIds.Count == 0)
        {
            return new Dictionary<Guid, TotaisCompetenciaDto>();
        }

        var grupos = await db.LinhasMedicao
            .AsNoTracking()
            .Where(l => competenciaIds.Contains(l.CompetenciaId))
            .GroupBy(l => l.CompetenciaId)
            .Select(g => new
            {
                CompetenciaId = g.Key,
                ValorCheio = g.Sum(l => l.ValorPosto),
                TotalFaturavel = g.Sum(l => l.TotalPosto),
                Glosa = g.Sum(l => l.Glosa),
            })
            .ToListAsync(ct);

        return grupos.ToDictionary(g => g.CompetenciaId, g => new TotaisCompetenciaDto(g.ValorCheio, g.TotalFaturavel, g.Glosa));
    }

    /// <summary>GET /medicao/totais: totais, por cargo (ordem alfabética) e por regra (ordem do enum).</summary>
    public static async Task<TotaisMedicaoDto> TotaisMedicaoAsync(this MedicaoSolloDbContext db, Guid competenciaId, CancellationToken ct)
    {
        var totais = await db.TotaisAsync([competenciaId], ct);

        var porCargo = await db.LinhasMedicao
            .AsNoTracking()
            .Where(l => l.CompetenciaId == competenciaId)
            .Join(db.Cargos, l => l.CargoId, c => c.Id, (l, c) => new { l, c.Nome })
            .GroupBy(x => new { x.l.CargoId, x.Nome })
            .Select(g => new
            {
                g.Key.CargoId,
                g.Key.Nome,
                Colaboradores = g.Count(),
                ValorCheio = g.Sum(x => x.l.ValorPosto),
                TotalFaturavel = g.Sum(x => x.l.TotalPosto),
                Glosa = g.Sum(x => x.l.Glosa),
            })
            .ToListAsync(ct);

        var porRegra = await db.Pendencias
            .AsNoTracking()
            .Where(p => p.CompetenciaId == competenciaId
                && (p.Status == StatusPendencia.Aberta || p.Status == StatusPendencia.Respondida || p.Status == StatusPendencia.Mantida))
            .GroupBy(p => p.Regra)
            .Select(g => new { Regra = g.Key, Pendencias = g.Count(), Glosa = g.Sum(p => p.GlosaSugerida ?? 0m) })
            .ToListAsync(ct);

        return new TotaisMedicaoDto(
            totais.GetValueOrDefault(competenciaId),
            porCargo
                .OrderBy(c => c.Nome, StringComparer.CurrentCulture)
                .Select(c => new TotaisCargoDto(new CargoResumoDto(c.CargoId, c.Nome), c.Colaboradores, c.ValorCheio, c.TotalFaturavel, c.Glosa))
                .ToList(),
            porRegra
                .OrderBy(r => r.Regra)
                .Select(r => new TotaisRegraDto(r.Regra, r.Pendencias, r.Glosa))
                .ToList());
    }

    /// <summary>
    /// GET /imr: os itens gravados (automáticos do processamento e manuais da etapa 4), na ordem do enum, e o C06
    /// com as faixas e a base do contrato (Q18-bis). Sem itens (não processada): lista vazia, 0 pontos, faixa 0.
    /// </summary>
    public static async Task<ImrDto> ImrAsync(this MedicaoSolloDbContext db, Competencia competencia, CancellationToken ct)
    {
        var contrato = await db.Contratos.AsNoTracking().SingleAsync(c => c.Id == competencia.ContratoId, ct);
        var itens = await db.ItensImr.AsNoTracking().Where(i => i.CompetenciaId == competencia.Id).ToListAsync(ct);
        var linhas = await db.LinhasMedicao.AsNoTracking().Where(l => l.CompetenciaId == competencia.Id).ToListAsync(ct);

        var calculados = itens
            .OrderBy(i => i.Indicador)
            .Select(i => new ItemImrCalculado(
                i.Indicador, i.PontosPorOcorrencia, i.Ocorrencias, i.Origem, i.PendenciaIds, i.Observacao, i.OcorrenciasPossiveis))
            .ToList();

        var parametros = contrato.Parametros;
        var resultado = CalculadoraImr.Calcular(
            calculados, parametros.ImrFaixas, CalculadoraImr.Base(linhas, parametros.ImrSobreFaturaPosGlosa));

        return new ImrDto(
            resultado.Itens
                .Select(i => new ItemImrDto(
                    i.Indicador, i.PontosPorOcorrencia, i.Ocorrencias, i.Subtotal, i.Origem, i.PendenciaIds, i.Observacao,
                    i.OcorrenciasPossiveis))
                .ToList(),
            resultado.PontosTotal,
            resultado.PontosPossiveis,
            resultado.Faixa,
            resultado.DescontoPercentual,
            resultado.ValorDesconto,
            resultado.BaseDesconto);
    }
}
