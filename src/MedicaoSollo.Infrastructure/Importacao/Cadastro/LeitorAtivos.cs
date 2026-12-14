using System.Globalization;
using ClosedXML.Excel;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Importacao.Cadastro;

/// <summary>
/// Uma linha da aba ATIVOS, só com as cinco colunas que o sistema usa (docs/04 4-B, Q41). Não existe campo para o
/// salário: a coluna <c>SALARIO</c> nunca é lida (nem a célula é aberta).
/// </summary>
/// <param name="Linha">Número da linha no Excel.</param>
/// <param name="Cpf">Só os dígitos (célula numérica volta com os zeros à esquerda); null se vazia.</param>
/// <param name="AdmissaoIlegivel">A célula de admissão tem algo, mas não é uma data.</param>
public sealed record LinhaAtivos(
    int Linha, string? Matricula, string? Nome, string? Cargo, DateOnly? Admissao, bool AdmissaoIlegivel, string? Cpf);

/// <summary>Leitura da aba ATIVOS. <c>Erro</c> preenchido = layout não reconhecido (a rota responde 422).</summary>
public sealed record ResultadoLeituraAtivos(IReadOnlyList<LinhaAtivos> Linhas, string? Erro);

/// <summary>
/// Lê a aba <c>ATIVOS</c> (sem diferenciar maiúsculas) por NOME de coluna: <c>MAT</c>, <c>NOME</c>, <c>CARGO</c>,
/// <c>ADMISSÃO</c> e <c>CPF</c> (sem acento, maiúsculas e espaços), em qualquer ordem e com colunas extras. O cabeçalho
/// é a primeira linha, entre as 20 primeiras, que tem os cinco títulos. Linha sem nada nas cinco colunas é pulada.
/// Mensagens citam só títulos de coluna e números de linha, nunca o conteúdo.
/// </summary>
public static class LeitorAtivos
{
    public const string NomeAba = "ATIVOS";
    private const int LinhasProcuraCabecalho = 20;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Os títulos lidos, já normalizados. A ordem é a das mensagens.</summary>
    public static readonly string[] Colunas = ["MAT", "NOME", "CARGO", "ADMISSAO", "CPF"];

    public static ResultadoLeituraAtivos Ler(Stream xlsx)
    {
        using var livro = new XLWorkbook(xlsx);
        var aba = livro.Worksheets.FirstOrDefault(a => string.Equals(a.Name.Trim(), NomeAba, StringComparison.OrdinalIgnoreCase));
        if (aba is null)
        {
            return new ResultadoLeituraAtivos([], $"Não encontrei a aba '{NomeAba}' na planilha.");
        }

        var ultima = aba.LastRowUsed()?.RowNumber() ?? 0;
        Dictionary<string, int>? mapa = null;
        var linhaCabecalho = 0;
        var melhor = new Dictionary<string, int>();
        for (var l = 1; l <= Math.Min(ultima, LinhasProcuraCabecalho); l++)
        {
            var titulos = Titulos(aba, l);
            if (Colunas.All(titulos.ContainsKey))
            {
                mapa = titulos;
                linhaCabecalho = l;
                break;
            }

            if (titulos.Keys.Count(Colunas.Contains) > melhor.Keys.Count(Colunas.Contains))
            {
                melhor = titulos;
            }
        }

        if (mapa is null)
        {
            var faltam = Colunas.Where(c => !melhor.ContainsKey(c)).Select(c => c == "ADMISSAO" ? "ADMISSÃO" : c);
            return new ResultadoLeituraAtivos([],
                $"A aba '{NomeAba}' não tem o cabeçalho esperado. Faltam as colunas: {string.Join(", ", faltam)}.");
        }

        var linhas = new List<LinhaAtivos>();
        for (var l = linhaCabecalho + 1; l <= ultima; l++)
        {
            var matricula = Texto(aba.Cell(l, mapa["MAT"]));
            var nome = Texto(aba.Cell(l, mapa["NOME"]));
            var cargo = Texto(aba.Cell(l, mapa["CARGO"]));
            var celulaAdmissao = aba.Cell(l, mapa["ADMISSAO"]);
            var cpf = CpfDaCelula(aba.Cell(l, mapa["CPF"]));
            var (admissao, ilegivel) = Data(celulaAdmissao);

            if (matricula is null && nome is null && cargo is null && cpf is null && admissao is null && !ilegivel)
            {
                continue;
            }

            linhas.Add(new LinhaAtivos(l, matricula, nome, cargo, admissao, ilegivel, cpf));
        }

        return new ResultadoLeituraAtivos(linhas, null);
    }

    /// <summary>"Admissão " → "ADMISSAO". A primeira coluna com o título vale.</summary>
    internal static string NormalizarTitulo(string titulo) => TextoNormalizado.Normalizar(titulo).Replace(" ", string.Empty);

    private static Dictionary<string, int> Titulos(IXLWorksheet aba, int linha)
    {
        var mapa = new Dictionary<string, int>();
        foreach (var celula in aba.Row(linha).CellsUsed())
        {
            var titulo = Texto(celula);
            if (titulo is not null)
            {
                mapa.TryAdd(NormalizarTitulo(titulo), celula.Address.ColumnNumber);
            }
        }

        return mapa;
    }

    private static XLCellValue Valor(IXLCell celula) => celula.HasFormula ? celula.CachedValue : celula.Value;

    private static string? Texto(IXLCell celula)
    {
        var valor = Valor(celula);
        var texto = valor.Type switch
        {
            XLDataType.Text => TextoNormalizado.LimparEspacos(valor.GetText()),
            XLDataType.Number => valor.GetNumber().ToString("0.##########", CultureInfo.InvariantCulture),
            _ => string.Empty,
        };
        return texto.Length == 0 ? null : texto;
    }

    /// <summary>CPF como texto ("000.000.000-00") ou número (perde os zeros à esquerda: completa até 11).</summary>
    private static string? CpfDaCelula(IXLCell celula)
    {
        var valor = Valor(celula);
        string texto;
        if (valor.Type == XLDataType.Number)
        {
            var numero = valor.GetNumber();
            texto = numero >= 0 && numero < 1e11 && Math.Floor(numero) == numero
                ? ((long)numero).ToString("D11", CultureInfo.InvariantCulture)
                : "?";
        }
        else
        {
            texto = Texto(celula) ?? string.Empty;
        }

        return texto.Length == 0 ? null : texto;
    }

    /// <summary>Data do Excel ou texto dd/mm/aaaa. Vazia = (null, false); preenchida e ilegível = (null, true).</summary>
    private static (DateOnly? Data, bool Ilegivel) Data(IXLCell celula)
    {
        var valor = Valor(celula);
        switch (valor.Type)
        {
            case XLDataType.DateTime:
                return (DateOnly.FromDateTime(valor.GetDateTime()), false);
            case XLDataType.Number:
                var numero = valor.GetNumber();
                return numero is > 1 and < 2958466
                    ? (DateOnly.FromDateTime(DateTime.FromOADate(numero)), false)
                    : (null, true);
            case XLDataType.Text:
                var texto = valor.GetText().Trim();
                if (texto.Length == 0)
                {
                    return (null, false);
                }

                return DateOnly.TryParseExact(texto, ["dd/MM/yyyy", "d/M/yyyy"], PtBr, DateTimeStyles.None, out var data)
                    ? (data, false)
                    : (null, true);
            case XLDataType.Blank:
                return (null, false);
            default:
                return (null, true);
        }
    }
}
