using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>Linha da medição com o que o filtro e a ordenação precisam e o DTO não mostra.</summary>
/// <param name="RegrasDePe">Regras com pendência ou aviso Aberta, Respondida ou Mantida do colaborador (filtro ?regra=).</param>
/// <param name="LinhaPlanilha">Número da linha no Excel da Sollo (?sort=linha).</param>
public sealed record LinhaComContexto(
    LinhaMedicaoDto Dto, string NomeNormalizado, IReadOnlyList<string> Matriculas, IReadOnlySet<RegraId> RegrasDePe,
    int LinhaPlanilha);

/// <summary>Filtros de GET /competencias/{id}/medicao (docs/02 seção 3.7).</summary>
public sealed record FiltroMedicao(string? Q, Guid? CargoId, bool ComPendencia, bool ComGlosa, RegraId? Regra);

/// <summary>
/// GET /competencias/{id}/medicao. São algumas centenas de linhas por mês: monta tudo em memória (o semáforo e as
/// contagens não são colunas) e filtra, ordena e pagina depois. Traz dados de colaborador: o GET precisa de
/// <c>[Auditar("Colaborador", RegistrarLeitura = true)]</c>.
/// </summary>
public static class ConsultasLinhasMedicao
{
    /// <summary>Chaves aceitas em ?sort= (com "-" na frente para decrescente).</summary>
    public static readonly IReadOnlyList<string> ChavesOrdenacao =
        ["nome", "semaforo", "glosa", "totalPosto", "valorPosto", "faltaDias", "coberturaDias", "pendenciasAbertas", "cargo", "linha"];

    /// <summary>Chaves que revelam o resultado da conferência: proibidas para quem não vê os valores (regra 9).</summary>
    public static readonly IReadOnlySet<string> ChavesComValores = new HashSet<string> { "glosa", "totalPosto" };

    /// <param name="colaboradorId">Só a linha desse colaborador (visão do colaborador, T06); null = todas.</param>
    public static async Task<List<LinhaComContexto>> LinhasAsync(
        this MedicaoSolloDbContext db, Guid competenciaId, bool valoresVisiveis, Guid? colaboradorId, CancellationToken ct)
    {
        var consulta = db.LinhasMedicao.AsNoTracking().Where(l => l.CompetenciaId == competenciaId);
        if (colaboradorId is not null)
        {
            consulta = consulta.Where(l => l.ColaboradorId == colaboradorId);
        }

        var linhas = await consulta.ToListAsync(ct);
        if (linhas.Count == 0)
        {
            return new List<LinhaComContexto>();
        }

        var colaboradorIds = linhas.Select(l => l.ColaboradorId).Distinct().ToList();
        var cargoIds = linhas.Select(l => l.CargoId).Distinct().ToList();
        var linhaIds = linhas.Select(l => l.Id).ToList();

        var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => colaboradorIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var cargos = await db.Cargos.AsNoTracking().Where(c => cargoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);

        var pendencias = await db.Pendencias.AsNoTracking()
            .Where(p => p.CompetenciaId == competenciaId && p.ColaboradorId != null && colaboradorIds.Contains(p.ColaboradorId.Value)
                && (p.Status == StatusPendencia.Aberta || p.Status == StatusPendencia.Respondida || p.Status == StatusPendencia.Mantida))
            .Select(p => new { ColaboradorId = p.ColaboradorId!.Value, p.Regra, p.Severidade, p.Status })
            .ToListAsync(ct);
        var porColaborador = pendencias.ToLookup(p => p.ColaboradorId);

        var ajustadas = (await db.AjustesManuais.AsNoTracking()
                .Where(a => linhaIds.Contains(a.LinhaMedicaoId) && !a.Revertido && a.ReverteAjusteId == null)
                .Select(a => a.LinhaMedicaoId)
                .Distinct()
                .ToListAsync(ct))
            .ToHashSet();

        return linhas.Select(l =>
        {
            var colaborador = colaboradores[l.ColaboradorId];
            var doColaborador = porColaborador[l.ColaboradorId].ToList();
            var abertas = doColaborador.Where(p => p.Status is StatusPendencia.Aberta or StatusPendencia.Respondida).ToList();
            var semaforo = abertas.Any(p => p.Severidade == Severidade.Pendencia) ? Semaforo.Vermelho
                : abertas.Count > 0 ? Semaforo.Amarelo
                : Semaforo.Verde;

            var dto = new LinhaMedicaoDto(
                l.Id,
                colaborador.ParaRef(),
                new CargoResumoDto(l.CargoId, cargos.GetValueOrDefault(l.CargoId, string.Empty)),
                l.ValorPosto,
                l.Remuneracao,
                l.DiasFaturados,
                l.FaltaDias,
                l.FaltaHoras,
                l.FaltaMinutos,
                l.CoberturaDias,
                valoresVisiveis ? l.TotalPosto : null,
                valoresVisiveis ? l.Glosa : null,
                l.OptanteVt,
                l.VtValor,
                l.VaDia,
                l.VaDias,
                l.VaTotal,
                l.SalarioBruto,
                new ProvisoesDto(l.ProvisaoDecimoTerceiro, l.ProvisaoFerias, l.ProvisaoFgtsRescisao, l.ProvisaoGrupoA, l.ProvisaoTotal),
                abertas.Count,
                semaforo,
                ajustadas.Contains(l.Id));

            return new LinhaComContexto(
                dto, colaborador.NomeNormalizado, colaborador.Matriculas.ToList(), doColaborador.Select(p => p.Regra).ToHashSet(),
                l.LinhaPlanilha);
        }).ToList();
    }

    /// <summary>Aplica os filtros. ?q= busca no nome (sem acento, maiúsculas) ou na matrícula exata.</summary>
    public static IEnumerable<LinhaComContexto> Filtrar(IEnumerable<LinhaComContexto> linhas, FiltroMedicao filtro)
    {
        if (!string.IsNullOrWhiteSpace(filtro.Q))
        {
            var termoNome = TextoNormalizado.Normalizar(filtro.Q);
            var termoMatricula = TextoNormalizado.LimparEspacos(filtro.Q);
            linhas = linhas.Where(l => l.NomeNormalizado.Contains(termoNome) || l.Matriculas.Contains(termoMatricula));
        }

        if (filtro.CargoId is { } cargoId)
        {
            linhas = linhas.Where(l => l.Dto.Cargo.Id == cargoId);
        }

        if (filtro.ComPendencia)
        {
            linhas = linhas.Where(l => l.Dto.PendenciasAbertas > 0);
        }

        if (filtro.ComGlosa)
        {
            linhas = linhas.Where(l => l.Dto.Glosa > 0m);
        }

        if (filtro.Regra is { } regra)
        {
            linhas = linhas.Where(l => l.RegrasDePe.Contains(regra));
        }

        return linhas;
    }

    /// <summary>
    /// Ordena por ?sort= (chave de <see cref="ChavesOrdenacao"/>, "-" = decrescente). Sem sort: "-semaforo".
    /// Empate sempre pelo nome e depois pelo id, para a paginação ser estável. Chave desconhecida → null.
    /// </summary>
    public static List<LinhaComContexto>? Ordenar(IEnumerable<LinhaComContexto> linhas, string? sort)
    {
        var texto = string.IsNullOrWhiteSpace(sort) ? "-semaforo" : sort.Trim();
        var decrescente = texto.StartsWith('-');
        var chave = decrescente ? texto[1..] : texto;

        Func<LinhaComContexto, IComparable?>? seletor = chave switch
        {
            "nome" => l => l.NomeNormalizado,
            "semaforo" => l => l.Dto.Semaforo,
            "glosa" => l => l.Dto.Glosa,
            "totalPosto" => l => l.Dto.TotalPosto,
            "valorPosto" => l => l.Dto.ValorPosto,
            "faltaDias" => l => l.Dto.FaltaDias,
            "coberturaDias" => l => l.Dto.CoberturaDias,
            "pendenciasAbertas" => l => l.Dto.PendenciasAbertas,
            "cargo" => l => l.Dto.Cargo.Nome,
            "linha" => l => l.LinhaPlanilha,
            _ => null,
        };

        if (seletor is null)
        {
            return null;
        }

        var ordenadas = decrescente ? linhas.OrderByDescending(seletor) : linhas.OrderBy(seletor);
        return ordenadas.ThenBy(l => l.NomeNormalizado, StringComparer.Ordinal).ThenBy(l => l.Dto.Id).ToList();
    }
}
