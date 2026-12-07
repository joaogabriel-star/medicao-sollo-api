using System.Text.RegularExpressions;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

/// <summary>
/// Categoria do motivo da observação do ponto, como no Conferidor (docs/03 seção 5): decide se o dia é ausência,
/// se tira o VA e se exige documento. A categoria vale mesmo quando não há <see cref="TipoOcorrencia"/> equivalente.
/// </summary>
public enum CategoriaMotivo
{
    Folga,
    Feriado,
    Desligamento,
    Trabalhado,

    /// <summary>Ausência justificada por documento (atestados, abono, doação de sangue, convocação).</summary>
    Ausencia,

    /// <summary>Meio período (comparecimento): só é ausência sem nenhuma batida no dia (Q27.2).</summary>
    Parcial,

    Falta,
    Compensacao,
    Licenca,
    Ferias,

    /// <summary>Fora da tabela e das palavras-chave: tratado como ausência e gera PONTO_OCORRENCIA_DESCONHECIDA.</summary>
    Desconhecido,
}

/// <summary>
/// Resultado da leitura de um motivo. <see cref="Tipo"/> é nulo para folga, feriado, desconhecido e para as licenças
/// sem tipo próprio na lista do docs/02 (paternidade, licença genérica, afastamento sem INSS).
/// <see cref="PorPalavraChave"/> = reconhecido só pelas palavras-chave (HEUR do Conferidor), não pela tabela.
/// </summary>
public sealed record ClassificacaoMotivo(
    CategoriaMotivo Categoria, TipoOcorrencia? Tipo, TipoAnexo? Documento, bool PorPalavraChave)
{
    public bool EhMeioPeriodo => Categoria == CategoriaMotivo.Parcial;

    /// <summary>Sem a fração de VA (Conferidor CAT_SEM_VA): falta, licença, férias e desligamento, quando sem batida.</summary>
    public bool TiraVa => Categoria is CategoriaMotivo.Falta or CategoriaMotivo.Licenca or CategoriaMotivo.Ferias or CategoriaMotivo.Desligamento;
}

/// <summary>
/// Motivo da observação do ponto → categoria, <see cref="TipoOcorrencia"/> e documento exigido (etapa 3a, passo 2).
/// Base: tabela CODIGOS_PADRAO e palavras-chave HEUR do Conferidor (docs/03), mais os valores reais de agosto (03/12).
/// Ordem: (1) motivo exato; (2) código da tabela pelo começo do texto, o mais longo vence; (3) palavras-chave;
/// (4) desconhecido. Compara sem acentos, sem hífens e sem os conectivos "DE", "DA", "DO":
/// "Atestado de óbito" = "ATESTADO OBITO". O texto do motivo nunca sai daqui (nem em aviso, nem em log).
/// </summary>
public static partial class OcorrenciasPonto
{
    public const string FolgaEscala = "FOLGA ESCALA";

    // Os dois primeiros campos precisam vir antes de Codigos: inicializadores estáticos rodam na ordem do texto,
    // e Codigos já chama Chave().
    private static readonly HashSet<string> Conectivos = ["DE", "DA", "DO", "DAS", "DOS"];

    /// <summary>Abreviações do Tirvu, palavra a palavra (o ponto final já virou espaço na chave).</summary>
    private static readonly Dictionary<string, string> Abreviacoes = new(StringComparer.Ordinal)
    {
        ["ATEST"] = "ATESTADO",
        ["ACOMP"] = "ACOMPANHAMENTO",
        ["TRAB"] = "TRABALHO",
        ["LIC"] = "LICENCA",
    };

    /// <summary>Categoria e documento de cada tipo (a mesma linha vale para a tabela e as palavras-chave).</summary>
    private static readonly Dictionary<TipoOcorrencia, (CategoriaMotivo Categoria, TipoAnexo? Documento)> PorTipo = new()
    {
        [TipoOcorrencia.AtestadoMedico] = (CategoriaMotivo.Ausencia, TipoAnexo.AtestadoMedico),
        [TipoOcorrencia.AtestadoComparecimento] = (CategoriaMotivo.Parcial, TipoAnexo.AtestadoComparecimento),
        [TipoOcorrencia.AtestadoAcompanhamento] = (CategoriaMotivo.Ausencia, TipoAnexo.AtestadoAcompanhamento),
        [TipoOcorrencia.DeclaracaoComparecimento] = (CategoriaMotivo.Parcial, TipoAnexo.DeclaracaoComparecimento),
        [TipoOcorrencia.AtestadoObito] = (CategoriaMotivo.Ausencia, TipoAnexo.AtestadoObito),
        [TipoOcorrencia.FaltaJustificada] = (CategoriaMotivo.Falta, null),
        [TipoOcorrencia.FaltaInjustificada] = (CategoriaMotivo.Falta, null),
        [TipoOcorrencia.AfastamentoInss] = (CategoriaMotivo.Licenca, null),
        [TipoOcorrencia.LicencaMaternidade] = (CategoriaMotivo.Licenca, null),
        [TipoOcorrencia.LicencaCasamento] = (CategoriaMotivo.Licenca, null),
        [TipoOcorrencia.Ferias] = (CategoriaMotivo.Ferias, null),
        [TipoOcorrencia.Suspensao] = (CategoriaMotivo.Falta, null),
        [TipoOcorrencia.Abono] = (CategoriaMotivo.Ausencia, TipoAnexo.EmailDispensa),
        [TipoOcorrencia.AbonoSemCompensacao] = (CategoriaMotivo.Ausencia, TipoAnexo.EmailDispensa),
        [TipoOcorrencia.Compensacao] = (CategoriaMotivo.Compensacao, TipoAnexo.AcordoCompensacao), // R04 (D25)
        [TipoOcorrencia.TrabalhoExterno] = (CategoriaMotivo.Trabalhado, null),
        [TipoOcorrencia.Desligamento] = (CategoriaMotivo.Desligamento, null), // o TRCT é da R15, pela demissão
        [TipoOcorrencia.RessalvaJudicial] = (CategoriaMotivo.Ausencia, null),
        [TipoOcorrencia.ComparecimentoDp] = (CategoriaMotivo.Parcial, null),
        [TipoOcorrencia.DoacaoSangue] = (CategoriaMotivo.Ausencia, TipoAnexo.Outro),
        [TipoOcorrencia.ConvocacaoOficial] = (CategoriaMotivo.Ausencia, TipoAnexo.Outro),
    };

    /// <summary>(1) Motivos exatos (docs/01 seção 5.1 e formas vistas no PDF de agosto).</summary>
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
        ["DECLARACAO COMP"] = TipoOcorrencia.DeclaracaoComparecimento,
        ["COMPARECIMENTO DP"] = TipoOcorrencia.ComparecimentoDp, // coordenação, 07/12; Conferidor
        ["INSS"] = TipoOcorrencia.AfastamentoInss,
        ["FALTA"] = TipoOcorrencia.FaltaInjustificada, // coordenação, 03/12
        ["DOACAO SANGUE"] = TipoOcorrencia.DoacaoSangue,
    };

    /// <summary>
    /// (2) CODIGOS_PADRAO do Conferidor: o motivo COMEÇA com o código; vence o código mais longo.
    /// Os códigos passam pela mesma <see cref="Chave"/> do motivo ("ATEST ACOMP" → "ATESTADO ACOMPANHAMENTO").
    /// </summary>
    private static readonly (string Codigo, CategoriaMotivo Categoria, TipoOcorrencia? Tipo)[] Codigos =
        new (string, CategoriaMotivo, TipoOcorrencia?)[]
        {
            ("FOLGA ESCALA", CategoriaMotivo.Folga, null),
            ("FERIADO", CategoriaMotivo.Feriado, null), ("NOSSA SENHORA", CategoriaMotivo.Feriado, null),
            ("DIA DO SERVIDOR", CategoriaMotivo.Feriado, null), ("PONTO FACUL", CategoriaMotivo.Feriado, null),
            ("TIRADENTES", CategoriaMotivo.Feriado, null), ("CARNAVAL", CategoriaMotivo.Feriado, null),
            ("CORPUS", CategoriaMotivo.Feriado, null), ("NATAL", CategoriaMotivo.Feriado, null),
            ("CONFRATERNIZACAO", CategoriaMotivo.Feriado, null), ("FINADOS", CategoriaMotivo.Feriado, null),
            ("PROCLAMACAO", CategoriaMotivo.Feriado, null), ("INDEPENDENCIA", CategoriaMotivo.Feriado, null),
            ("SEXTA FEIRA SANTA", CategoriaMotivo.Feriado, null), ("PAIXAO", CategoriaMotivo.Feriado, null),
            ("DIA DO TRABALHO", CategoriaMotivo.Feriado, null), ("ANIVERSARIO DE BRASILIA", CategoriaMotivo.Feriado, null),
            ("CONSCIENCIA NEGRA", CategoriaMotivo.Feriado, null),
            ("DESLIGAMENTO", CategoriaMotivo.Desligamento, TipoOcorrencia.Desligamento),
            ("TRAB EXTERNO", CategoriaMotivo.Trabalhado, TipoOcorrencia.TrabalhoExterno),
            ("ATESTADO MEDICO", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoMedico),
            ("ATESTADO DE OBITO", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoObito),
            ("ATEST ACOMP", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoAcompanhamento),
            ("AT COMP", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoAcompanhamento),
            ("ATESTADO COMPARECIMENTO", CategoriaMotivo.Parcial, TipoOcorrencia.AtestadoComparecimento),
            ("DECLARACAO COMP", CategoriaMotivo.Parcial, TipoOcorrencia.DeclaracaoComparecimento),
            ("DEC COMPAR", CategoriaMotivo.Parcial, TipoOcorrencia.DeclaracaoComparecimento),
            ("COMPARECIMENTO DP", CategoriaMotivo.Parcial, TipoOcorrencia.ComparecimentoDp),
            ("ATESTADO", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoMedico),
            ("DOACAO", CategoriaMotivo.Ausencia, TipoOcorrencia.DoacaoSangue),
            ("FOLGA TSE", CategoriaMotivo.Ausencia, TipoOcorrencia.ConvocacaoOficial),
            ("ABONO", CategoriaMotivo.Ausencia, TipoOcorrencia.Abono),
            ("FALTA", CategoriaMotivo.Falta, TipoOcorrencia.FaltaInjustificada),
            ("COMPENSACAO", CategoriaMotivo.Compensacao, TipoOcorrencia.Compensacao),
            ("L MATERNID", CategoriaMotivo.Licenca, TipoOcorrencia.LicencaMaternidade),
            ("LICENCA", CategoriaMotivo.Licenca, null),
            ("FERIAS", CategoriaMotivo.Ferias, TipoOcorrencia.Ferias),
            ("AFASTAMENTO", CategoriaMotivo.Licenca, null),
            ("INSS", CategoriaMotivo.Licenca, TipoOcorrencia.AfastamentoInss),
        }
        .Select(c => (Chave(c.Item1), c.Item2, c.Item3))
        .ToArray();

    /// <summary>
    /// (3) HEUR do Conferidor, na mesma ordem, aplicadas à <see cref="Chave"/> (sem "DE/DA/DO", abreviações expandidas).
    /// Diferenças: "PRE NATAL" não é feriado (consulta de pré-natal); licenças foram separadas pelo tipo do docs/02.
    /// </summary>
    private static readonly (Regex Padrao, CategoriaMotivo Categoria, TipoOcorrencia? Tipo)[] PalavrasChave =
    [
        (RegexFeriado(), CategoriaMotivo.Feriado, null),
        (RegexFolga(), CategoriaMotivo.Folga, null),
        (RegexDesligamento(), CategoriaMotivo.Desligamento, TipoOcorrencia.Desligamento),
        (RegexCompensacao(), CategoriaMotivo.Compensacao, TipoOcorrencia.Compensacao),
        (RegexFerias(), CategoriaMotivo.Ferias, TipoOcorrencia.Ferias),
        (RegexMaternidade(), CategoriaMotivo.Licenca, TipoOcorrencia.LicencaMaternidade),
        (RegexCasamento(), CategoriaMotivo.Licenca, TipoOcorrencia.LicencaCasamento),
        (RegexInss(), CategoriaMotivo.Licenca, TipoOcorrencia.AfastamentoInss),
        (RegexObito(), CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoObito),
        (RegexLicenca(), CategoriaMotivo.Licenca, null),
        (RegexAcompanhamento(), CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoAcompanhamento),
        (RegexAtestado(), CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoMedico),
        (RegexComparecimento(), CategoriaMotivo.Parcial, TipoOcorrencia.DeclaracaoComparecimento),
        (RegexDoacao(), CategoriaMotivo.Ausencia, TipoOcorrencia.DoacaoSangue),
        (RegexConvocacao(), CategoriaMotivo.Ausencia, TipoOcorrencia.ConvocacaoOficial),
        (RegexAbono(), CategoriaMotivo.Ausencia, TipoOcorrencia.Abono),
        (RegexFalta(), CategoriaMotivo.Falta, TipoOcorrencia.FaltaInjustificada),
        (RegexTrabalhado(), CategoriaMotivo.Trabalhado, TipoOcorrencia.TrabalhoExterno),
    ];

    public static bool EhFolgaEscala(string? motivo) => Chave(motivo) == FolgaEscala;

    /// <summary>Só o tipo (null se não houver tipo equivalente). Use <see cref="Classificar"/> para a categoria.</summary>
    public static TipoOcorrencia? Reconhecer(string? motivo) => Classificar(motivo)?.Tipo;

    /// <summary>Null quando não há motivo (observação vazia ou só a cobertura).</summary>
    public static ClassificacaoMotivo? Classificar(string? motivo)
    {
        var chave = Chave(motivo);
        if (chave.Length == 0)
        {
            return null;
        }

        if (chave == FolgaEscala)
        {
            return new ClassificacaoMotivo(CategoriaMotivo.Folga, null, null, false);
        }

        if (PorMotivo.TryGetValue(chave, out var exato))
        {
            return DoTipo(exato, porPalavraChave: false);
        }

        var codigos = Codigos
            .Where(c => chave.StartsWith(c.Codigo, StringComparison.Ordinal))
            .OrderByDescending(c => c.Codigo.Length)
            .ToList();
        if (codigos.Count > 0)
        {
            var (_, categoria, tipo) = codigos[0];
            return tipo is { } t ? DoTipo(t, porPalavraChave: false) : new ClassificacaoMotivo(categoria, null, null, false);
        }

        foreach (var (padrao, categoriaHeur, tipoHeur) in PalavrasChave)
        {
            if (padrao.IsMatch(chave))
            {
                return tipoHeur is { } t ? DoTipo(t, porPalavraChave: true) : new ClassificacaoMotivo(categoriaHeur, null, null, true);
            }
        }

        return new ClassificacaoMotivo(CategoriaMotivo.Desconhecido, null, null, false);
    }

    /// <summary>Categoria e documento exigido de um tipo (a tabela final do passo 2).</summary>
    public static (CategoriaMotivo Categoria, TipoAnexo? Documento) DoTipo(TipoOcorrencia tipo) => PorTipo[tipo];

    private static ClassificacaoMotivo DoTipo(TipoOcorrencia tipo, bool porPalavraChave)
    {
        var (categoria, documento) = PorTipo[tipo];
        return new ClassificacaoMotivo(categoria, tipo, documento, porPalavraChave);
    }

    internal static string Chave(string? motivo)
    {
        var normalizado = TextoPdf.Norm((motivo ?? string.Empty).Replace('-', ' ').Replace('.', ' '));
        return string.Join(' ', normalizado.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !Conectivos.Contains(p))
            .Select(p => Abreviacoes.GetValueOrDefault(p, p)));
    }

    [GeneratedRegex(@"FERIADO|FACULT|SERVIDOR PUBLIC|(?<!PRE )NATAL|ANO NOVO|CARNAVAL|PAIXAO|TIRADENTES|CORPUS|INDEPENDENCIA|APARECIDA|FINADOS|PROCLAMA|CONSCIENCIA NEGRA|DIA TRABALHO")]
    private static partial Regex RegexFeriado();

    [GeneratedRegex(@"FOLGA ESCALA|\bDSR\b|DESCANSO|FOLGA$")]
    private static partial Regex RegexFolga();

    [GeneratedRegex(@"DESLIG|DEMIT|RESCIS")]
    private static partial Regex RegexDesligamento();

    [GeneratedRegex(@"COMPENS|BANCO HORAS|\bBH\b")]
    private static partial Regex RegexCompensacao();

    [GeneratedRegex(@"FERIAS")]
    private static partial Regex RegexFerias();

    [GeneratedRegex(@"MATERN")]
    private static partial Regex RegexMaternidade();

    [GeneratedRegex(@"CASAMENTO|\bGALA\b")]
    private static partial Regex RegexCasamento();

    [GeneratedRegex(@"INSS|AUXILIO")]
    private static partial Regex RegexInss();

    [GeneratedRegex(@"NOJO|LUTO|OBITO")]
    private static partial Regex RegexObito();

    [GeneratedRegex(@"PATERN|LICEN|AFAST")]
    private static partial Regex RegexLicenca();

    [GeneratedRegex(@"ACOMP")]
    private static partial Regex RegexAcompanhamento();

    [GeneratedRegex(@"ATEST|MEDIC|ODONTO|\bCID\b")]
    private static partial Regex RegexAtestado();

    [GeneratedRegex(@"DECLAR|COMPAREC|DEC COMP")]
    private static partial Regex RegexComparecimento();

    [GeneratedRegex(@"DOAC|SANGUE")]
    private static partial Regex RegexDoacao();

    [GeneratedRegex(@"\bTSE\b|ELEITOR|\bJURI\b|JUSTICA|TRIBUNAL|AUDIENCIA|INTIMA")]
    private static partial Regex RegexConvocacao();

    [GeneratedRegex(@"ABON|AUTORIZ|DISPENS")]
    private static partial Regex RegexAbono();

    [GeneratedRegex(@"FALTA")]
    private static partial Regex RegexFalta();

    [GeneratedRegex(@"EXTERNO|CURSO|TREINAM|CAPACIT|VIAGEM|SERVICO|EVENTO|HOME OFFICE|TELETRAB|REMOTO")]
    private static partial Regex RegexTrabalhado();
}
