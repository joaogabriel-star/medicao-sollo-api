using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Competencias;

/// <summary>
/// docs/04 4-G, Etapa 5: o fechamento do mês no fluxo novo. Regra pura.
/// <list type="bullet">
/// <item>Quem fecha: o Admin (G). No fluxo novo a competência fica em <c>Rascunho</c> (ninguém "envia"), então além das
/// origens da docs/02 (<c>EmConferencia</c>, <c>Respondida</c>) o mês fecha a partir de <c>Rascunho</c>. A tabela da
/// <see cref="MaquinaEstadosCompetencia"/> (fluxo antigo) não muda.</item>
/// <item>Condições (dados): ponto importado, conferência sem dias pendentes e a medição do mês gerada. Com bloqueio, só
/// forçando, com motivo de <see cref="MotivoMinimo"/> a <see cref="MotivoMaximo"/> caracteres.</item>
/// </list>
/// </summary>
public static class FechamentoMes
{
    public const string AcaoFechar = "fechar";

    public const string BloqueioSemPonto = "SEM_PONTO";
    public const string BloqueioConferenciaPendente = "CONFERENCIA_PENDENTE";
    public const string BloqueioMedicaoNaoGerada = "MEDICAO_NAO_GERADA";

    public const int MotivoMinimo = 10;
    public const int MotivoMaximo = 1000;

    public static bool StatusPermite(StatusCompetencia status) =>
        status is StatusCompetencia.Rascunho or StatusCompetencia.EmConferencia or StatusCompetencia.Respondida;

    public static bool PapelPermite(Perfil perfil) => Papeis.De(perfil) == Papel.Admin;

    /// <summary>
    /// <c>acoesPermitidas</c> do painel: <c>"fechar"</c> para o Admin enquanto o status permite. Os bloqueios de dados
    /// vêm à parte (o Admin pode forçar), em <see cref="Bloqueios"/>.
    /// </summary>
    public static IReadOnlyList<string> AcoesPermitidas(StatusCompetencia status, Perfil perfil) =>
        StatusPermite(status) && PapelPermite(perfil) ? [AcaoFechar] : [];

    /// <summary>Os bloqueios de dados, na ordem do contrato: sem ponto, conferência pendente, medição não gerada.</summary>
    public static IReadOnlyList<string> Bloqueios(bool semPonto, int diasPendentes, bool medicaoGerada)
    {
        var bloqueios = new List<string>();
        if (semPonto)
        {
            bloqueios.Add(BloqueioSemPonto);
        }

        if (diasPendentes > 0)
        {
            bloqueios.Add(BloqueioConferenciaPendente);
        }

        if (!medicaoGerada)
        {
            bloqueios.Add(BloqueioMedicaoNaoGerada);
        }

        return bloqueios;
    }
}
