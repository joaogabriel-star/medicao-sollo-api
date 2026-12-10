using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Tudo o que as regras precisam, já calculado em memória pelo processamento (passos 4 a 6 da seção 3.6).</summary>
/// <param name="Dispensas">Por colaborador, as datas com tratamento Dispensa (Q5).</param>
/// <param name="Ocorrencias">Ocorrências do mês, já com o anexo ligado (R02, R04, R08).</param>
/// <param name="Anexos">Páginas anexas por id (R02, R04, R08).</param>
/// <param name="Desligamentos">Demissões da planilha dentro do mês (R15).</param>
/// <param name="ComTrct">Colaboradores com página CONFIRMADA como TRCT (R15).</param>
/// <param name="CargosCadastro">Cargo atual do cadastro por colaborador (R07, para o substituto sem linha na medição).</param>
/// <param name="Avulsos">"Outros documentos" com colaborador e data (R08, coordenação 09/12).</param>
/// <param name="ToleranciaJornadaContinuaMinutos">Q34: a R12 só sai acima de limite + isto. 0 = só o limite (o processamento passa o do contrato).</param>
/// <param name="PrimeiroDiaUtil">Do calendário da competência (R14 v0.8: demitido sem dia útil trabalhado). Null = 1º dia de semana.</param>
public sealed record EntradaRegras(
    MesCompetencia Mes,
    IReadOnlyList<LinhaConferida> Linhas,
    IReadOnlyList<AchadoCobertura> AchadosCobertura,
    IReadOnlyDictionary<Guid, IReadOnlySet<DateOnly>> Dispensas,
    IReadOnlyList<CartaoSemLinha> CartoesSemLinha,
    IReadOnlyList<Ocorrencia>? Ocorrencias = null,
    IReadOnlyDictionary<Guid, AnexoResumo>? Anexos = null,
    IReadOnlyList<Desligamento>? Desligamentos = null,
    IReadOnlySet<Guid>? ComTrct = null,
    IReadOnlyList<CartaoRegras>? Cartoes = null,
    IReadOnlyList<LancamentoPlanilha>? Lancamentos = null,
    IReadOnlyList<Cargo>? Cargos = null,
    IReadOnlyList<Cobertura>? Coberturas = null,
    IReadOnlyDictionary<Guid, Escolaridade>? Escolaridades = null,
    IReadOnlyDictionary<Guid, Guid>? CargosCadastro = null,
    int LimiteJornadaContinuaMinutos = RegrasCartao.LimitePadraoMinutos,
    DateOnly? PrimeiroDiaUtil = null,
    IReadOnlyList<AnexoAvulso>? Avulsos = null,
    int ToleranciaJornadaContinuaMinutos = 0);

/// <summary>
/// Passo 7 da seção 3.6: roda as regras e devolve as pendências e avisos automáticos, um por chave
/// (<see cref="ChavePendencia"/>). Duas regras que achassem a mesma chave ficariam com o primeiro achado.
/// Regras (etapa 3a, passo 5): R01, R02, R04 a R09, R11 a R16, R19 e R21; v0.8: R12 ampliada e R30. Sem pendência própria: R03 (só glosa),
/// R10 (cai na R01 e na R08), R17 (isenta a R01), R18 (removida) e R20 (critério em aberto, Q16).
/// </summary>
public static class GeradorPendencias
{
    public static IReadOnlyList<PendenciaGerada> Gerar(EntradaRegras e)
    {
        var cartoes = e.Cartoes ?? Array.Empty<CartaoRegras>();
        var indice = new IndiceCartoes(cartoes); // evidências (v0.8)
        var geradas = new List<PendenciaGerada>();
        var demissaoPorLinha = (e.Lancamentos ?? Array.Empty<LancamentoPlanilha>())
            .Where(l => l.ColaboradorId is not null)
            .GroupBy(l => (l.LinhaPlanilha, l.ColaboradorId!.Value))
            .ToDictionary(g => g.Key, g => g.First().Demissao);
        foreach (var linha in e.Linhas.OrderBy(l => l.Linha.LinhaPlanilha))
        {
            geradas.AddRange(RegraR01.Gerar(linha, e.Mes.DiasNoMes, e.Dispensas.GetValueOrDefault(linha.Linha.ColaboradorId), indice));
            geradas.AddRange(RegraR09.Gerar(linha));
            geradas.AddRange(RegraR14.SemCartao(
                linha, demissaoPorLinha.GetValueOrDefault((linha.Linha.LinhaPlanilha, linha.Linha.ColaboradorId)), e.Mes, e.PrimeiroDiaUtil));
            geradas.AddRange(RegraR19.Gerar(linha));
        }

        geradas.AddRange(RegrasCobertura.Gerar(e.AchadosCobertura, indice));
        geradas.AddRange(RegraR14.SemLinha(e.CartoesSemLinha));

        var medidos = e.Linhas.Select(l => l.Linha.ColaboradorId).ToHashSet();
        geradas.AddRange(RegrasDocumento.Gerar(
            e.Ocorrencias ?? Array.Empty<Ocorrencia>(), e.Anexos ?? new Dictionary<Guid, AnexoResumo>(), medidos, indice, e.Avulsos));
        geradas.AddRange(RegrasDocumento.R15(e.Desligamentos ?? Array.Empty<Desligamento>(), e.ComTrct ?? new HashSet<Guid>()));

        var cargos = e.Cargos ?? Array.Empty<Cargo>();
        geradas.AddRange(RegrasCartao.Gerar(cartoes, medidos, e.LimiteJornadaContinuaMinutos, e.ToleranciaJornadaContinuaMinutos));
        geradas.AddRange(RegraR16.Gerar(e.Linhas, e.Lancamentos ?? Array.Empty<LancamentoPlanilha>(), cartoes, cargos));
        geradas.AddRange(RegraR07.Gerar(
            e.Coberturas ?? Array.Empty<Cobertura>(), e.Linhas, cargos, e.Escolaridades ?? new Dictionary<Guid, Escolaridade>(),
            e.CargosCadastro, indice));

        return geradas.DistinctBy(g => g.Chave).ToList();
    }
}
