using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;

namespace MedicaoSollo.Infrastructure.Importacao.Vinculos;

/// <summary>
/// Quais linhas <c>Sugerido</c> a confirmação em lote confirma (docs/02 seção 3.5-A). Uma linha é confirmada quando:
/// <list type="number">
/// <item>tem <b>um único candidato</b> com similaridade ≥ ao mínimo (duas sugestões acima do mínimo = ambígua);</item>
/// <item>nenhuma outra linha sugerida disputa esse colaborador (ele não aparece entre os candidatos de outra linha);</item>
/// <item>o colaborador ainda não está confirmado em outra linha da planilha.</item>
/// </list>
/// As demais linhas sugeridas ficam como estão e entram na contagem de ignoradas.
/// </summary>
public static class SelecaoLote
{
    public const decimal MinimoPermitido = 0.70m;

    public static (IReadOnlyList<(LancamentoPlanilha Linha, Guid ColaboradorId)> Confirmar, int Ignorados) Selecionar(
        IEnumerable<LancamentoPlanilha> linhas, decimal minimoSimilaridade, ISet<Guid> colaboradoresJaConfirmados)
    {
        var sugeridas = linhas.Where(l => l.StatusVinculo == StatusVinculo.Sugerido).ToList();
        var candidatosPorLinha = sugeridas.ToDictionary(
            l => l.Id,
            l => l.Sugestoes.Where(s => s.Similaridade >= minimoSimilaridade).Select(s => s.ColaboradorId).Distinct().ToList());

        // Em quantas linhas cada colaborador aparece como candidato qualificado.
        var linhasPorColaborador = candidatosPorLinha.Values
            .SelectMany(c => c)
            .GroupBy(c => c)
            .ToDictionary(g => g.Key, g => g.Count());

        var confirmar = new List<(LancamentoPlanilha Linha, Guid ColaboradorId)>();
        foreach (var linha in sugeridas)
        {
            var candidatos = candidatosPorLinha[linha.Id];
            if (candidatos.Count == 1
                && linhasPorColaborador[candidatos[0]] == 1
                && !colaboradoresJaConfirmados.Contains(candidatos[0]))
            {
                confirmar.Add((linha, candidatos[0]));
            }
        }

        return (confirmar, sugeridas.Count - confirmar.Count);
    }
}
