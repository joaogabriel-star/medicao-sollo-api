using System.Globalization;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Os valores do cargo na competência (Q29 resolvida, Mayra 08/12: vale "a partir do dia"; docs/01 seção 7). Com duas
/// vigências no mês, E e F são a MÉDIA PONDERADA PELOS DIAS CORRIDOS de cada vigência, <c>E = (E₁ × d₁ + E₂ × d₂) / d</c>,
/// e as fórmulas não mudam. O VA usa o valor/dia vigente em CADA dia de VA (<see cref="VaDiaMedio"/>). Sem cálculo
/// arredondado aqui: a <see cref="CalculadoraMedicao"/> arredonda no fim de cada conta.
/// </summary>
public sealed class TabelaCargoMes
{
    private readonly Dictionary<DateOnly, ValorCargo> _porDia;

    internal TabelaCargoMes(Dictionary<DateOnly, ValorCargo> porDia)
    {
        _porDia = porDia;
        var dias = porDia.Count;
        ValorPosto = porDia.Values.Sum(v => v.ValorPosto) / dias;
        Remuneracao = porDia.Values.Sum(v => v.Remuneracao) / dias;
        VaDiaCorrido = porDia.Values.Sum(v => v.VaDia) / dias;
        Vigentes = porDia.OrderBy(p => p.Key).Select(p => p.Value).DistinctBy(v => v.Id).ToList();
    }

    /// <summary>E: média ponderada pelos dias corridos (igual ao valor quando há uma vigência só).</summary>
    public decimal ValorPosto { get; }

    /// <summary>F: média ponderada pelos dias corridos.</summary>
    public decimal Remuneracao { get; }

    /// <summary>VA/dia médio pelos dias corridos: só quando não se sabe quais dias tiveram VA (linha sem cartão).</summary>
    public decimal VaDiaCorrido { get; }

    /// <summary>Vigências do mês, em ordem. Mais de uma = cálculo proporcional (aviso CARGO_VIGENCIA_NO_MES).</summary>
    public IReadOnlyList<ValorCargo> Vigentes { get; }

    public bool Proporcional => Vigentes.Count > 1;

    /// <summary>
    /// VA/dia médio nos dias de VA informados (cada dia com o valor vigente nele), para que VA/dia × dias de VA dê a
    /// soma dia a dia. Sem dias (ou dias fora do mês), o médio por dias corridos.
    /// </summary>
    public decimal VaDiaMedio(IReadOnlyCollection<DateOnly>? diasComVa)
    {
        var valores = (diasComVa ?? Array.Empty<DateOnly>()).Where(_porDia.ContainsKey).Select(d => _porDia[d].VaDia).ToList();
        return valores.Count == 0 ? VaDiaCorrido : valores.Sum() / valores.Count;
    }

    /// <summary>R19 (b): a linha é aceita se bater com QUALQUER valor vigente no mês ou com a média ponderada.</summary>
    public IEnumerable<decimal> Aceitos(Func<ValorCargo, decimal> campo, decimal media) =>
        Vigentes.Select(campo).Append(media).Distinct();
}

public static class ValoresCargoNoMes
{
    /// <summary>
    /// Valores do cargo dia a dia no mês. Nulo se o dia 1 não tem valor vigente (CARGO_SEM_VALOR_VIGENTE). Um dia sem
    /// vigência depois do dia 1 (cadastro com buraco) fica com o último valor conhecido.
    /// </summary>
    public static TabelaCargoMes? NoMes(Cargo cargo, MesCompetencia mes)
    {
        if (cargo.ValorVigenteEm(mes.PrimeiroDia) is not { } atual)
        {
            return null;
        }

        var porDia = new Dictionary<DateOnly, ValorCargo>();
        for (var d = mes.PrimeiroDia; d <= mes.UltimoDia; d = d.AddDays(1))
        {
            atual = cargo.ValorVigenteEm(d) ?? atual;
            porDia[d] = atual;
        }

        return new TabelaCargoMes(porDia);
    }

    /// <summary>Uma vigência só no mês inteiro (testes e chamadas que já têm o valor).</summary>
    public static TabelaCargoMes Fixa(ValorCargo valor, MesCompetencia mes)
    {
        var porDia = new Dictionary<DateOnly, ValorCargo>();
        for (var d = mes.PrimeiroDia; d <= mes.UltimoDia; d = d.AddDays(1))
        {
            porDia[d] = valor;
        }

        return new TabelaCargoMes(porDia);
    }

    /// <summary>CARGO_SEM_VALOR_VIGENTE: a linha fica fora do cálculo e da R19 (b).</summary>
    public static AvisoPlanilha SemValorVigente(int linhaPlanilha, MesCompetencia mes) =>
        new(CodigosAvisoPlanilha.CargoSemValorVigente, linhaPlanilha, "CARGO",
            $"Linha {linhaPlanilha}: o cargo não tem valor vigente em 01/{mes.Mes:00}/{mes.Ano:0000}. A linha fica fora do cálculo.");

    /// <summary>
    /// CARGO_VIGENCIA_NO_MES (docs/02, só informa): um aviso por cargo (dos <paramref name="cargosUsados"/>) com
    /// vigência que começa depois do dia 1 e dentro do mês.
    /// </summary>
    public static IReadOnlyList<AvisoPlanilha> VigenciasNoMes(IEnumerable<Cargo> cargosUsados, MesCompetencia mes) =>
        cargosUsados
            .DistinctBy(c => c.Id)
            .Select(c => (Cargo: c, Inicio: c.Valores
                .Select(v => v.VigenciaInicio)
                .Where(i => i > mes.PrimeiroDia && i <= mes.UltimoDia)
                .Order()
                .FirstOrDefault()))
            .Where(x => x.Inicio != default)
            .OrderBy(x => x.Cargo.Nome, StringComparer.Ordinal)
            .Select(x => new AvisoPlanilha(CodigosAvisoPlanilha.CargoVigenciaNoMes, null, "CARGO",
                $"O cargo '{x.Cargo.Nome}' tem nova vigência a partir de {x.Inicio.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}. " +
                "O cálculo foi proporcional aos dias de cada vigência."))
            .ToList();
}
