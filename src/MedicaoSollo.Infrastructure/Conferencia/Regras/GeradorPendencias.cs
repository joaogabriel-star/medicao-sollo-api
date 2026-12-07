using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Tudo o que as regras precisam, já calculado em memória pelo processamento (passos 4 a 6 da seção 3.6).</summary>
/// <param name="Dispensas">Por colaborador, as datas com tratamento Dispensa (Q5).</param>
/// <param name="Ocorrencias">Ocorrências do mês, já com o anexo ligado (R02, R04, R08).</param>
/// <param name="Anexos">Páginas anexas por id (R02, R04, R08).</param>
/// <param name="Desligamentos">Demissões da planilha dentro do mês (R15).</param>
/// <param name="ComTrct">Colaboradores com página CONFIRMADA como TRCT (R15).</param>
public sealed record EntradaRegras(
    MesCompetencia Mes,
    IReadOnlyList<LinhaConferida> Linhas,
    IReadOnlyList<AchadoCobertura> AchadosCobertura,
    IReadOnlyDictionary<Guid, IReadOnlySet<DateOnly>> Dispensas,
    IReadOnlyList<CartaoSemLinha> CartoesSemLinha,
    IReadOnlyList<Ocorrencia>? Ocorrencias = null,
    IReadOnlyDictionary<Guid, AnexoResumo>? Anexos = null,
    IReadOnlyList<Desligamento>? Desligamentos = null,
    IReadOnlySet<Guid>? ComTrct = null);

/// <summary>
/// Passo 7 da seção 3.6: roda as regras e devolve as pendências e avisos automáticos, um por chave
/// (<see cref="ChavePendencia"/>). Duas regras que achassem a mesma chave ficariam com o primeiro achado.
/// Regras até aqui (etapa 3a, passo 5): R01, R02, R04, R05, R06, R08, R09, R14, R15, R19 e R21.
/// </summary>
public static class GeradorPendencias
{
    public static IReadOnlyList<PendenciaGerada> Gerar(EntradaRegras e)
    {
        var geradas = new List<PendenciaGerada>();
        foreach (var linha in e.Linhas.OrderBy(l => l.Linha.LinhaPlanilha))
        {
            geradas.AddRange(RegraR01.Gerar(linha, e.Mes.DiasNoMes, e.Dispensas.GetValueOrDefault(linha.Linha.ColaboradorId)));
            geradas.AddRange(RegraR09.Gerar(linha));
            geradas.AddRange(RegraR14.SemCartao(linha));
            geradas.AddRange(RegraR19.Gerar(linha));
        }

        geradas.AddRange(RegrasCobertura.Gerar(e.AchadosCobertura));
        geradas.AddRange(RegraR14.SemLinha(e.CartoesSemLinha));

        var medidos = e.Linhas.Select(l => l.Linha.ColaboradorId).ToHashSet();
        geradas.AddRange(RegrasDocumento.Gerar(
            e.Ocorrencias ?? Array.Empty<Ocorrencia>(), e.Anexos ?? new Dictionary<Guid, AnexoResumo>(), medidos));
        geradas.AddRange(RegrasDocumento.R15(e.Desligamentos ?? Array.Empty<Desligamento>(), e.ComTrct ?? new HashSet<Guid>()));

        return geradas.DistinctBy(g => g.Chave).ToList();
    }
}
