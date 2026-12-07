using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

/// <summary>
/// Motivo da observação do ponto → <see cref="TipoOcorrencia"/> (docs/01 seção 5.1, valores reais de agosto).
/// Compara sem acentos, sem hífens e sem os conectivos "DE", "DA", "DO": "Atestado de óbito" = "ATESTADO OBITO".
/// Motivo fora da lista devolve null; quem chama gera aviso e guarda o texto bruto.
/// </summary>
public static class OcorrenciasPonto
{
    public const string FolgaEscala = "FOLGA ESCALA";

    private static readonly HashSet<string> Conectivos = ["DE", "DA", "DO", "DAS", "DOS"];

    private static readonly Dictionary<string, TipoOcorrencia> PorMotivo = new(StringComparer.Ordinal)
    {
        ["ATESTADO MEDICO"] = TipoOcorrencia.AtestadoMedico,
        ["ATESTADO COMPARECIMENTO"] = TipoOcorrencia.AtestadoComparecimento,
        ["ATESTADO ACOMPANHAMENTO"] = TipoOcorrencia.AtestadoAcompanhamento,
        ["DECLARACAO COMPARECIMENTO"] = TipoOcorrencia.DeclaracaoComparecimento,
        ["ATESTADO OBITO"] = TipoOcorrencia.AtestadoObito,
        ["FALTA JUSTIFICADA"] = TipoOcorrencia.FaltaJustificada,
        ["FALTA INJUSTIFICADA"] = TipoOcorrencia.FaltaInjustificada,
        ["AFASTAMENTO INSS"] = TipoOcorrencia.AfastamentoInss,
        ["LICENCA MATERNIDADE"] = TipoOcorrencia.LicencaMaternidade,
        ["LICENCA CASAMENTO"] = TipoOcorrencia.LicencaCasamento,
        ["FERIAS"] = TipoOcorrencia.Ferias,
        ["SUSPENSAO"] = TipoOcorrencia.Suspensao,
        ["ABONO"] = TipoOcorrencia.Abono,
        ["ABONO SEM COMPENSACAO"] = TipoOcorrencia.AbonoSemCompensacao,
        ["COMPENSACAO"] = TipoOcorrencia.Compensacao,
        ["TRABALHO EXTERNO"] = TipoOcorrencia.TrabalhoExterno,
        ["DESLIGAMENTO"] = TipoOcorrencia.Desligamento,
        ["RESSALVA JUDICIAL"] = TipoOcorrencia.RessalvaJudicial,

        // Formas curtas vistas no PDF de agosto (ferramenta de inspeção, 03/12).
        ["DECLARACAO COMP"] = TipoOcorrencia.DeclaracaoComparecimento,
        // Comparecimento ao Departamento Pessoal: meio período, sem documento exigido (coordenação, 07/12; Conferidor).
        ["COMPARECIMENTO DP"] = TipoOcorrencia.ComparecimentoDp,
        ["INSS"] = TipoOcorrencia.AfastamentoInss,
        ["FALTA"] = TipoOcorrencia.FaltaInjustificada, // confirmado pela coordenação em 03/12
    };

    /// <summary>Abreviações do Tirvu, palavra a palavra (o ponto final já virou espaço na chave).</summary>
    private static readonly Dictionary<string, string> Abreviacoes = new(StringComparer.Ordinal)
    {
        ["ATEST"] = "ATESTADO",
        ["ACOMP"] = "ACOMPANHAMENTO",
        ["TRAB"] = "TRABALHO",
        ["LIC"] = "LICENCA",
    };

    public static bool EhFolgaEscala(string? motivo) => Chave(motivo) == FolgaEscala;

    public static TipoOcorrencia? Reconhecer(string? motivo) =>
        PorMotivo.TryGetValue(Chave(motivo), out var tipo) ? tipo : null;

    internal static string Chave(string? motivo)
    {
        var normalizado = TextoPdf.Norm((motivo ?? string.Empty).Replace('-', ' ').Replace('.', ' '));
        return string.Join(' ', normalizado.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !Conectivos.Contains(p))
            .Select(p => Abreviacoes.GetValueOrDefault(p, p)));
    }
}
