using System.Globalization;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Inconsistências do registro do dia (R30). Mais de uma pode valer no mesmo dia.</summary>
[Flags]
public enum InconsistenciaBatidas
{
    Nenhuma = 0,

    /// <summary>Número ímpar de batidas: falta uma entrada ou uma saída.</summary>
    NumeroImpar = 1,

    /// <summary>Uma batida com horário anterior ao da batida de antes (saída antes da entrada).</summary>
    ForaDeOrdem = 2,

    /// <summary>Duas batidas no mesmo minuto.</summary>
    RepetidaNoMesmoMinuto = 4,
}

/// <summary>Trecho de trabalho contínuo (entrada → saída seguinte) acima do limite.</summary>
public sealed record TrechoContinuo(TimeOnly Entrada, TimeOnly Saida)
{
    public int Minutos => (int)(Saida - Entrada).TotalMinutes;
}

/// <summary>
/// Leitura das batidas de um dia, na ordem da grade do cartão (v0.8, coordenação 08/12):
/// <list type="bullet">
/// <item><b>R30</b>: número ímpar, fora de ordem ou repetida no mesmo minuto;</item>
/// <item><b>R12</b>: as batidas formam pares (entrada, saída) na ordem; cada par com mais de
/// <c>limiteJornadaContinuaMinutos</c> é um trecho contínuo sem intervalo. Exatamente no limite não é R12. A repetida no
/// mesmo minuto conta uma vez só. Com uma batida FORA DE ORDEM o dia não entra na R12 (vira só R30), porque não dá para
/// saber qual batida é entrada e qual é saída. Com número ímpar, a última batida sem par fica de fora.</item>
/// </list>
/// A carga horária do dia não importa: vale para qualquer jornada. Jornada que atravessa a meia-noite não existe no
/// contrato; se aparecer, sai como "fora de ordem" (R30), nunca como R12.
/// </summary>
public static class AnaliseBatidas
{
    public static InconsistenciaBatidas Inconsistencias(IReadOnlyList<BatidaLida> batidas)
    {
        var horas = Minutos(batidas);
        var resultado = InconsistenciaBatidas.Nenhuma;
        if (horas.Count % 2 == 1)
        {
            resultado |= InconsistenciaBatidas.NumeroImpar;
        }

        for (var i = 1; i < horas.Count; i++)
        {
            if (horas[i] < horas[i - 1])
            {
                resultado |= InconsistenciaBatidas.ForaDeOrdem;
            }
        }

        if (horas.Count != horas.Distinct().Count())
        {
            resultado |= InconsistenciaBatidas.RepetidaNoMesmoMinuto;
        }

        return resultado;
    }

    /// <summary>Trechos acima do limite. Vazio quando o dia tem batida fora de ordem.</summary>
    public static IReadOnlyList<TrechoContinuo> TrechosAcimaDoLimite(IReadOnlyList<BatidaLida> batidas, int limiteMinutos)
    {
        if (Inconsistencias(batidas).HasFlag(InconsistenciaBatidas.ForaDeOrdem))
        {
            return [];
        }

        var horas = Minutos(batidas).Distinct().ToList(); // já em ordem: a repetida conta uma vez
        var trechos = new List<TrechoContinuo>();
        for (var i = 0; i + 1 < horas.Count; i += 2)
        {
            if (horas[i + 1] - horas[i] > limiteMinutos)
            {
                trechos.Add(new TrechoContinuo(Hora(horas[i]), Hora(horas[i + 1])));
            }
        }

        return trechos;
    }

    /// <summary>"07:00, 14:00".</summary>
    public static string Listar(IReadOnlyList<BatidaLida> batidas) => string.Join(", ", batidas.Select(b => Formatar(b.Hora)));

    /// <summary>"07:00".</summary>
    public static string Formatar(TimeOnly hora) => hora.ToString("HH:mm", CultureInfo.InvariantCulture);

    /// <summary>"7h", "7h30".</summary>
    public static string Duracao(int minutos) => minutos % 60 == 0 ? $"{minutos / 60}h" : $"{minutos / 60}h{minutos % 60:00}";

    /// <summary>Minutos desde a meia-noite, ignorando os segundos (o cartão registra hora e minuto).</summary>
    private static List<int> Minutos(IReadOnlyList<BatidaLida> batidas) =>
        batidas.Select(b => b.Hora.Hour * 60 + b.Hora.Minute).ToList();

    private static TimeOnly Hora(int minutos) => new(minutos / 60, minutos % 60);
}
