using System.Globalization;
using ClosedXML.Excel;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.Cadastro;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>
/// Uma linha do Excel do ponto (docs/04 4-D e 4-D bis, Q37), já convertida. <see cref="Data"/> null com
/// <see cref="DataIlegivel"/> = a célula <c>Competência</c> tem algo que não é data (ou está vazia numa linha com dados).
/// <see cref="HoraIlegivel"/> = alguma coluna de hora (fora a <c>Carga</c>, que pode ser texto) não é hora (o <c>*</c>
/// nunca a torna ilegível: só liga <see cref="BatidaEditada"/>).
/// </summary>
public sealed record LinhaPontoExcel(
    int Linha,
    string? Matricula,
    string? Nome,
    DateOnly? Data,
    bool DataIlegivel,
    string? Jornada,
    string? Origem,
    int? Entrada1,
    int? Saida1,
    int? Entrada2,
    int? Saida2,
    int? CargaMinutos,
    string? CargaTexto,
    int? NormaisMinutos,
    int? SaldoMinutos,
    int? TotalExtraMinutos,
    string? Observacao,
    bool HoraIlegivel,
    int? Entrada3 = null,
    int? Saida3 = null,
    bool BatidaEditada = false)
{
    public DadosDiaPontoExcel Dados(DateOnly data) => new(
        data, Jornada, Origem, Entrada1, Saida1, Entrada2, Saida2, CargaMinutos, CargaTexto, NormaisMinutos, SaldoMinutos,
        TotalExtraMinutos, Observacao, Entrada3, Saida3, BatidaEditada);
}

/// <summary><see cref="ColunasFaltando"/> preenchida = layout não reconhecido (a rota responde 400).</summary>
public sealed record ResultadoLeituraPonto(IReadOnlyList<LinhaPontoExcel> Linhas, IReadOnlyList<string> ColunasFaltando);

/// <summary>
/// docs/04 4-D e 4-D bis: lê a PRIMEIRA aba do Excel do ponto por NOME de coluna (sem acento, maiúsculas e espaços),
/// em qualquer ordem e com colunas extras (o arquivo real tem 27: as 25 da Q37 mais <c>Entrada3</c> e <c>Saída3</c>,
/// opcionais). O cabeçalho é a primeira linha, entre as 20 primeiras, com as quatro obrigatórias (<c>Colaborador</c>,
/// <c>Matrícula</c>, <c>Competência</c>, <c>Carga</c>). Linhas em branco e cabeçalhos repetidos (<c>Colaborador</c> =
/// "Colaborador") são pulados. Texto vazio e o texto <c>''</c> valem como célula vazia. Datas: texto <c>dd/mm/aaaa</c>
/// ou data do Excel. Horas: texto <c>hh:mm</c> (com sinal <c>-</c>), <c>hh:mm*</c> (batida editada: vale a hora e liga
/// <see cref="LinhaPontoExcel.BatidaEditada"/>), <c>*</c> sozinho (vazio, também editada), número (fração do dia) ou
/// célula de hora. Nada do conteúdo vai para mensagens.
/// </summary>
public static class LeitorPontoExcel
{
    private const int LinhasProcuraCabecalho = 20;
    private const char MarcaEditada = '*';
    private const double MinutosPorDia = 1440;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Títulos normalizados das colunas obrigatórias, com o nome para as mensagens.</summary>
    public static readonly (string Chave, string Nome)[] Obrigatorias =
    [
        ("COLABORADOR", "Colaborador"),
        ("MATRICULA", "Matrícula"),
        ("COMPETENCIA", "Competência"),
        ("CARGA", "Carga"),
    ];

    private static readonly string[] Opcionais =
    [
        "JORNADA", "ORIGEM", "ENTRADA1", "SAIDA1", "ENTRADA2", "SAIDA2", "ENTRADA3", "SAIDA3", "NORMAIS", "SALDO",
        "TOTALEXTRA", "OBSERVACOES",
    ];

    public static ResultadoLeituraPonto Ler(Stream xlsx)
    {
        using var livro = new XLWorkbook(xlsx);
        var aba = livro.Worksheet(1);
        var ultima = aba.LastRowUsed()?.RowNumber() ?? 0;

        Dictionary<string, int>? mapa = null;
        var linhaCabecalho = 0;
        var melhor = new Dictionary<string, int>();
        for (var l = 1; l <= Math.Min(ultima, LinhasProcuraCabecalho); l++)
        {
            var titulos = Titulos(aba, l);
            if (Obrigatorias.All(o => titulos.ContainsKey(o.Chave)))
            {
                mapa = titulos;
                linhaCabecalho = l;
                break;
            }

            if (Obrigatorias.Count(o => titulos.ContainsKey(o.Chave)) > Obrigatorias.Count(o => melhor.ContainsKey(o.Chave)))
            {
                melhor = titulos;
            }
        }

        if (mapa is null)
        {
            return new ResultadoLeituraPonto([], Obrigatorias.Where(o => !melhor.ContainsKey(o.Chave)).Select(o => o.Nome).ToList());
        }

        IXLCell? Celula(int linha, string chave) => mapa.TryGetValue(chave, out var coluna) ? aba.Cell(linha, coluna) : null;

        var linhas = new List<LinhaPontoExcel>();
        for (var l = linhaCabecalho + 1; l <= ultima; l++)
        {
            var nome = Texto(Celula(l, "COLABORADOR"));
            if (nome is not null && TextoNormalizado.Normalizar(nome) == "COLABORADOR")
            {
                continue; // cabeçalho repetido (o arquivo com todos pode repetir a cada pessoa)
            }

            if (Obrigatorias.Select(o => o.Chave).Concat(Opcionais).All(chave => Vazia(Celula(l, chave))))
            {
                continue; // linha em branco
            }

            var ilegivel = false;
            var editada = false;
            int? Hora(string chave)
            {
                var (minutos, ruim, comMarca) = LerHora(Celula(l, chave));
                ilegivel |= ruim;
                editada |= comMarca;
                return minutos;
            }

            var (data, dataIlegivel) = LerData(Celula(l, "COMPETENCIA"));
            var (cargaMinutos, cargaTexto, cargaEditada) = LerCarga(Celula(l, "CARGA"));
            editada |= cargaEditada;

            // Todas as horas lidas ANTES de montar a linha: ilegivel e editada precisam estar completos.
            var (e1, s1, e2, s2, e3, s3) = (Hora("ENTRADA1"), Hora("SAIDA1"), Hora("ENTRADA2"), Hora("SAIDA2"), Hora("ENTRADA3"), Hora("SAIDA3"));
            var (normais, saldo, totalExtra) = (Hora("NORMAIS"), Hora("SALDO"), Hora("TOTALEXTRA"));
            linhas.Add(new LinhaPontoExcel(
                l,
                Texto(Celula(l, "MATRICULA")),
                nome,
                data,
                dataIlegivel || data is null,
                Bruto(Celula(l, "JORNADA")),
                Bruto(Celula(l, "ORIGEM")),
                e1,
                s1,
                e2,
                s2,
                cargaMinutos,
                cargaTexto,
                normais,
                saldo,
                totalExtra,
                Bruto(Celula(l, "OBSERVACOES")),
                ilegivel,
                e3,
                s3,
                editada));
        }

        return new ResultadoLeituraPonto(linhas, []);
    }

    /// <summary>
    /// "08:00" → 480; "-01:30" → −90; "1:05" → 65; "25:00" → 1500; aceita segundos ("08:00:00"). Outra coisa → false.
    /// </summary>
    public static bool TentarHora(string? texto, out int minutos)
    {
        minutos = 0;
        var t = texto?.Trim();
        if (string.IsNullOrEmpty(t))
        {
            return false;
        }

        var negativo = t[0] == '-';
        if (negativo)
        {
            t = t[1..].Trim();
        }

        var partes = t.Split(':');
        if (partes.Length is < 2 or > 3
            || partes[0].Length is < 1 or > 3 || !partes[0].All(char.IsAsciiDigit)
            || partes[1].Length != 2 || !partes[1].All(char.IsAsciiDigit)
            || (partes.Length == 3 && (partes[2].Length != 2 || !partes[2].All(char.IsAsciiDigit))))
        {
            return false;
        }

        var h = int.Parse(partes[0], CultureInfo.InvariantCulture);
        var m = int.Parse(partes[1], CultureInfo.InvariantCulture);
        if (m > 59)
        {
            return false;
        }

        minutos = (negativo ? -1 : 1) * (h * 60 + m);
        return true;
    }

    /// <summary>Fração do dia → minutos, arredondando ao minuto mais próximo.</summary>
    public static int MinutosDaFracao(double fracao) => (int)Math.Round(fracao * MinutosPorDia, MidpointRounding.AwayFromZero);

    private static Dictionary<string, int> Titulos(IXLWorksheet aba, int linha)
    {
        var mapa = new Dictionary<string, int>();
        foreach (var celula in aba.Row(linha).CellsUsed())
        {
            var titulo = Texto(celula);
            if (titulo is not null)
            {
                mapa.TryAdd(LeitorAtivos.NormalizarTitulo(titulo), celula.Address.ColumnNumber);
            }
        }

        return mapa;
    }

    private static XLCellValue Valor(IXLCell celula) => celula.HasFormula ? celula.CachedValue : celula.Value;

    /// <summary>
    /// Texto da célula sem espaços nas pontas; o texto <c>''</c> (vazio do arquivo real, 4-D bis) vira "". Também
    /// <c>'</c> sozinho: o apóstrofo inicial é o "prefixo de texto" do Excel, e a célula <c>''</c> pode chegar com um
    /// só (o ClosedXML o trata assim ao gravar). Qualquer célula só de apóstrofos é vazia.
    /// </summary>
    private static string TextoDe(XLCellValue valor)
    {
        var texto = valor.GetText().Trim();
        return texto.All(c => c == '\'') ? string.Empty : texto;
    }

    private static bool Vazia(IXLCell? celula)
    {
        if (celula is null)
        {
            return true;
        }

        var valor = Valor(celula);
        return valor.Type == XLDataType.Blank || (valor.Type == XLDataType.Text && TextoDe(valor).Length == 0);
    }

    /// <summary>Texto com espaços colapsados; número sem casas inúteis (matrícula 123 → "123").</summary>
    private static string? Texto(IXLCell? celula)
    {
        if (celula is null)
        {
            return null;
        }

        var valor = Valor(celula);
        var texto = valor.Type switch
        {
            XLDataType.Text => TextoNormalizado.LimparEspacos(TextoDe(valor)),
            XLDataType.Number => valor.GetNumber().ToString("0.##########", CultureInfo.InvariantCulture),
            _ => string.Empty,
        };
        return texto.Length == 0 ? null : texto;
    }

    /// <summary>Texto bruto (só sem espaços nas pontas), para <c>Observações</c>, <c>Jornada</c> e <c>Origem</c>.</summary>
    private static string? Bruto(IXLCell? celula)
    {
        if (celula is null)
        {
            return null;
        }

        var valor = Valor(celula);
        var texto = valor.Type switch
        {
            XLDataType.Text => TextoDe(valor),
            XLDataType.Number => valor.GetNumber().ToString("0.##########", CultureInfo.InvariantCulture),
            _ => string.Empty,
        };
        return texto.Length == 0 ? null : texto;
    }

    /// <summary>
    /// Texto de hora com a marca de batida editada (4-D bis, regra 2): "08:00*" → ("08:00", true); "*" → ("", true);
    /// sem marca → (texto, false).
    /// </summary>
    public static (string Texto, bool Editada) SepararMarcaEditada(string texto)
    {
        var t = texto.Trim();
        return t.EndsWith(MarcaEditada) ? (t[..^1].Trim(), true) : (t, false);
    }

    /// <summary>
    /// Hora ou duração. Vazia = (null, false); preenchida e ilegível = (null, true). <c>Editada</c> = a célula trazia
    /// o <c>*</c> (nunca a torna ilegível).
    /// </summary>
    private static (int? Minutos, bool Ilegivel, bool Editada) LerHora(IXLCell? celula)
    {
        if (celula is null)
        {
            return (null, false, false);
        }

        var valor = Valor(celula);
        switch (valor.Type)
        {
            case XLDataType.Blank:
                return (null, false, false);
            case XLDataType.Text:
                var (texto, editada) = SepararMarcaEditada(TextoDe(valor));
                if (texto.Length == 0)
                {
                    return (null, false, editada);
                }

                return TentarHora(texto, out var minutos) ? (minutos, false, editada) : (null, true, editada);
            case XLDataType.Number:
                var numero = valor.GetNumber();
                return double.IsFinite(numero) ? (MinutosDaFracao(numero), false, false) : (null, true, false);
            case XLDataType.TimeSpan:
                return ((int)Math.Round(valor.GetTimeSpan().TotalMinutes, MidpointRounding.AwayFromZero), false, false);
            case XLDataType.DateTime:
                // Célula de hora que o Excel guardou como data: só a fração conta (até 48 h).
                var oa = valor.GetDateTime().ToOADate();
                return oa < 2 ? (MinutosDaFracao(oa), false, false) : (MinutosDaFracao(oa - Math.Floor(oa)), false, false);
            default:
                return (null, true, false);
        }
    }

    /// <summary>
    /// <c>Carga</c>: hora (minutos) ou texto bruto ("Folga Escala", ocorrência). Nunca as duas. Hora com <c>*</c> vale
    /// a hora e marca editada; texto que não é hora fica como veio (com o <c>*</c>, se tiver).
    /// </summary>
    private static (int? Minutos, string? Texto, bool Editada) LerCarga(IXLCell? celula)
    {
        if (celula is null)
        {
            return (null, null, false);
        }

        var valor = Valor(celula);
        if (valor.Type == XLDataType.Text)
        {
            var bruto = TextoDe(valor);
            var (texto, editada) = SepararMarcaEditada(bruto);
            if (texto.Length == 0)
            {
                return (null, null, editada);
            }

            return TentarHora(texto, out var minutos) ? (minutos, null, editada) : (null, bruto, false);
        }

        var (lidos, ilegivel, _) = LerHora(celula);
        return ilegivel ? (null, Bruto(celula), false) : (lidos, null, false);
    }

    /// <summary>Data do Excel ou texto dd/mm/aaaa. Vazia = (null, false); preenchida e ilegível = (null, true).</summary>
    private static (DateOnly? Data, bool Ilegivel) LerData(IXLCell? celula)
    {
        if (celula is null)
        {
            return (null, false);
        }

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
                var texto = TextoDe(valor);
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
