using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>
/// Recalcula a <c>situacao</c> dos dias já importados quando a tabela de traduções muda (o <c>PUT /ponto/traducoes</c>
/// e o seed que completa a lista). Usado pelos dois para a regra ser a mesma.
/// </summary>
public static class ReclassificacaoPonto
{
    /// <summary>
    /// Reclassifica (sem gravar: quem chama faz o <c>SaveChanges</c>) os dias do contrato com <c>Carga</c> em texto ou
    /// com <c>Observações</c> (os únicos que dependem da tabela, 4-D bis regra 3), cada um com a <c>dataCorte</c> da
    /// importação que o gravou. Devolve quantos mudaram.
    /// </summary>
    public static async Task<int> ReclassificarAsync(
        MedicaoSolloDbContext db, Guid contratoId, IReadOnlyDictionary<string, TipoTraducaoPonto> indice, CancellationToken ct)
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
            // 4-E: o tipo da ocorrência acompanha a situação (a mesma situação pode mudar de tipo).
            var classificacao = ClassificacaoDiaPonto.ClassificarComTipo(dia.ParaDados(), cortes[dia.ImportacaoId], indice);
            if (classificacao.Situacao != dia.Situacao || classificacao.OcorrenciaTipo != dia.OcorrenciaTipo)
            {
                dia.DefinirClassificacao(classificacao);
                alterados++;
            }
        }

        return alterados;
    }
}
