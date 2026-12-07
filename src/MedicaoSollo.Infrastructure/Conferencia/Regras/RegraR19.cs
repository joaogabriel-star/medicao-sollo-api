using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R19 (A, fora do ofício, uma por colaborador e parte), com os dois valores lado a lado em
/// <see cref="DadosPendencia.Divergencias"/> e no texto:
/// <list type="bullet">
/// <item>(a) "calculo": coluna da Sollo diferente do recálculo com os números da própria linha;</item>
/// <item>(b) "tabela": valor do posto, remuneração ou VA/dia fora do <c>ValorCargo</c> vigente. Prevalece a tabela,
/// sem nunca aumentar o faturado (já aplicado pelo <see cref="MontadorLinhaMedicao"/>).</item>
/// </list>
/// </summary>
public static class RegraR19
{
    public const string TituloCalculo = "Cálculo da planilha divergente";
    public const string TituloTabela = "Valor fora da tabela do cargo";

    public static IEnumerable<PendenciaGerada> Gerar(LinhaConferida linha)
    {
        var n = linha.Linha.LinhaPlanilha;
        if (linha.Calculo.Count > 0)
        {
            var itens = linha.Calculo.Select(d => (d.Campo, Sollo: d.Sollo, Sistema: d.Sistema)).ToList();
            yield return Aviso(linha, "calculo", TituloCalculo,
                $"Linha {n} da planilha, cálculo diferente do recalculado com os números da própria linha: " +
                $"{Lista(itens, "recalculado")}.", itens);
        }

        if (linha.ValoresCargo.Count > 0)
        {
            var itens = linha.ValoresCargo.Select(d => (d.Campo, Sollo: d.Sollo, Sistema: d.Tabela)).ToList();
            yield return Aviso(linha, "tabela", TituloTabela,
                $"Linha {n} da planilha, valor fora da tabela do cargo: {Lista(itens, "tabela")}.", itens);
        }
    }

    public static string Rotulo(CampoPlanilha campo) => campo switch
    {
        CampoPlanilha.ValorPosto => "valor do posto",
        CampoPlanilha.Remuneracao => "remuneração",
        CampoPlanilha.ValorVaDia => "VA/dia",
        CampoPlanilha.TotalPosto => "total do posto",
        CampoPlanilha.TotalVa => "total do VA",
        CampoPlanilha.SalarioBruto => "salário bruto",
        CampoPlanilha.DecimoTerceiro => "13º salário",
        CampoPlanilha.Ferias => "férias",
        CampoPlanilha.AdicionalFgts => "FGTS rescisão",
        CampoPlanilha.GrupoA => "Grupo A",
        CampoPlanilha.TotalProvisionado => "total provisionado",
        _ => campo.ToString(),
    };

    private static string Lista(List<(CampoPlanilha Campo, decimal Sollo, decimal Sistema)> itens, string nomeSistema) =>
        string.Join("; ", itens.Select(i =>
            $"{Rotulo(i.Campo)}: planilha {TextoPendencia.Reais(i.Sollo)}, {nomeSistema} {TextoPendencia.Reais(i.Sistema)}"));

    private static PendenciaGerada Aviso(
        LinhaConferida linha, string variante, string titulo, string texto, List<(CampoPlanilha Campo, decimal Sollo, decimal Sistema)> itens) =>
        new(RegraId.R19, variante, Severidade.Aviso, linha.Linha.ColaboradorId, [], titulo, texto,
            LinhaPlanilha: linha.Linha.LinhaPlanilha,
            Dados: new DadosPendencia
            {
                Divergencias = itens.Select(i => new DivergenciaValor
                {
                    Campo = i.Campo.ToString(), ValorSollo = i.Sollo, ValorSistema = i.Sistema,
                }).ToList(),
            });
}
