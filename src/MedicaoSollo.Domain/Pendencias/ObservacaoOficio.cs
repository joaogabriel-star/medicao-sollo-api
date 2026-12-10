using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Pendencias;

/// <summary>
/// 3c-B (docs/02 3.5-A, 09/12): anotação da fiscalização numa linha da planilha, que vai ao ofício. É uma pendência
/// <c>Manual</c>, natureza <c>Esclarecimento</c>, seção 2, título "Linha {n} da planilha", presa à linha pelo NÚMERO
/// (<see cref="Pendencia.LinhaPlanilha"/>): o vínculo da planilha é recriado a cada processamento e muda de id, o número
/// da linha não. Sem chave de identidade, como toda manual: o reprocessamento nunca a toca.
/// Antecipação estreita do POST de pendência manual (etapa 4).
/// </summary>
public static class ObservacaoOficio
{
    public const int MaximoCaracteres = 2000;
    public const int Secao = 2;

    public static string Titulo(int linhaPlanilha) => $"Linha {linhaPlanilha} da planilha";

    /// <summary>A pendência é a observação de uma linha da planilha (manual, sem chave, com o número da linha).</summary>
    public static bool Eh(Pendencia p) => p.Regra == RegraId.Manual && p.ChaveIdentidade is null && p.LinhaPlanilha is not null;

    /// <summary>Nova observação, já <c>Aberta</c>.</summary>
    public static Pendencia Nova(Guid competenciaId, int linhaPlanilha, Guid? colaboradorId, string texto, DateTimeOffset agora) => new()
    {
        CompetenciaId = competenciaId,
        Regra = RegraId.Manual,
        Severidade = Severidade.Pendencia,
        Status = StatusPendencia.Aberta,
        ColaboradorId = colaboradorId,
        Titulo = Titulo(linhaPlanilha),
        Texto = texto,
        SecaoOficio = Secao,
        LinhaPlanilha = linhaPlanilha,
        Natureza = NaturezaPendencia.Esclarecimento,
        CriadaEm = agora,
        AtualizadaEm = agora,
    };

    /// <summary>
    /// "Nomes pendentes" (<c>linhasPlanilhaPendentes</c>): linhas <c>Sugerido</c> ou <c>SemSugestao</c> SEM observação.
    /// A linha anotada para o ofício já foi tratada pela fiscalização.
    /// </summary>
    public static int NomesPendentes(IEnumerable<(StatusVinculo Status, int Linha)> linhas, IReadOnlySet<int> linhasAnotadas) =>
        linhas.Count(l => (l.Status is StatusVinculo.Sugerido or StatusVinculo.SemSugestao) && !linhasAnotadas.Contains(l.Linha));
}
