using System.Globalization;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Qual valor do cargo vale na competência (decisão de 07/12): o vigente no dia 1 do mês. A regra definitiva para uma
/// vigência que começa no meio do mês fica com a Mayra (Q29); enquanto isso, sai CARGO_VIGENCIA_NO_MES, um por cargo.
/// Mensagens sem nome de pessoa (o nome do cargo não é dado pessoal).
/// </summary>
public static class ValoresCargoNoMes
{
    public static ValorCargo? Vigente(Cargo cargo, MesCompetencia mes) => cargo.ValorVigenteEm(mes.PrimeiroDia);

    /// <summary>CARGO_SEM_VALOR_VIGENTE: a linha fica fora do cálculo e da R19 (b). Mensagem provisória até os docs.</summary>
    public static AvisoPlanilha SemValorVigente(int linhaPlanilha, MesCompetencia mes) =>
        new(CodigosAvisoPlanilha.CargoSemValorVigente, linhaPlanilha, "CARGO",
            $"Linha {linhaPlanilha}: o cargo não tem valor vigente em 01/{mes.Mes:00}/{mes.Ano:0000}. A linha fica fora do cálculo.");

    /// <summary>
    /// CARGO_VIGENCIA_NO_MES: um aviso por cargo (dos <paramref name="cargosUsados"/>) com vigência que começa depois do
    /// dia 1 e dentro do mês. Mensagem provisória até os docs.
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
                $"O cargo {x.Cargo.Nome} tem valor novo a partir de {x.Inicio.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}, " +
                $"dentro da competência. Foi usado o valor vigente em 01/{mes.Mes:00}/{mes.Ano:0000} (Q29)."))
            .ToList();
}
