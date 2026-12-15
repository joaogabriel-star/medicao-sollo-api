using System.Globalization;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Importacao.Planilha;

/// <summary>
/// Lê a planilha de medição atual da Sollo (docs/01 seção 5.1, D18; docs/02 seção 3.6, passo 2).
/// <list type="bullet">
/// <item>Acha a aba e a linha de cabeçalho pelos títulos ("NOME" e "FALTA (DIA)"), nas primeiras 40 linhas de cada aba.</item>
/// <item>Acha cada coluna pelo título (<see cref="ColunasPlanilha"/>): a Sollo pode inserir colunas.</item>
/// <item>Linha de colaborador = linha abaixo do cabeçalho com texto na coluna NOME (a de totais não tem).</item>
/// <item>Fórmulas: vale o valor que o Excel gravou no arquivo. Nada é recalculado aqui.</item>
/// </list>
/// Mensagens citam só linha, coluna e datas, nunca o conteúdo da célula.
/// </summary>
public static partial class LeitorPlanilha
{
    private const int LinhasProcuraCabecalho = 40;
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static ResultadoLeituraPlanilha Ler(Stream xlsx, MesCompetencia competencia)
    {
        using var livro = new XLWorkbook(xlsx);

        foreach (var aba in livro.Worksheets)
        {
            var linhaCabecalho = AcharCabecalho(aba);
            if (linhaCabecalho is not null)
            {
                return LerAba(aba, linhaCabecalho.Value, competencia);
            }
        }

        var erro = new AvisoPlanilha(
            CodigosAvisoPlanilha.CabecalhoNaoEncontrado, null, null,
            $"Não encontrei a linha de cabeçalho (com '{ColunasPlanilha.TituloNome}' e '{ColunasPlanilha.TituloFaltaDias}') em nenhuma aba.");
        return new ResultadoLeituraPlanilha(null, null, [], [erro], []);
    }

    private static int? AcharCabecalho(IXLWorksheet aba)
    {
        var ultima = Math.Min(aba.LastRowUsed()?.RowNumber() ?? 0, LinhasProcuraCabecalho);
        for (var l = 1; l <= ultima; l++)
        {
            if (ColunasPlanilha.PareceCabecalho(TitulosDaLinha(aba, l).Select(t => t.Titulo)))
            {
                return l;
            }
        }

        return null;
    }

    private static List<(int Coluna, string Titulo)> TitulosDaLinha(IXLWorksheet aba, int linha) =>
        aba.Row(linha).CellsUsed()
            .Select(c => (c.Address.ColumnNumber, Titulo: ColunasPlanilha.Normalizar(Texto(Valor(c)))))
            .Where(c => c.Titulo.Length > 0)
            .ToList();

    private static ResultadoLeituraPlanilha LerAba(IXLWorksheet aba, int linhaCabecalho, MesCompetencia competencia)
    {
        var cabecalho = TitulosDaLinha(aba, linhaCabecalho);
        var mapa = ColunasPlanilha.Mapear(cabecalho);

        var erros = ColunasPlanilha.Todas
            .Where(d => d.Obrigatoria && !mapa.ContainsKey(d.Campo))
            .Select(d => new AvisoPlanilha(
                CodigosAvisoPlanilha.ColunaAusente, linhaCabecalho, d.Titulo,
                $"Coluna obrigatória '{d.Titulo}' não encontrada no cabeçalho da linha {linhaCabecalho}."))
            .ToList();

        if (erros.Count > 0)
        {
            return new ResultadoLeituraPlanilha(aba.Name, linhaCabecalho, [], erros, [], cabecalho);
        }

        var avisos = new List<AvisoPlanilha>();
        var linhas = new List<LinhaPlanilhaLida>();
        var ultima = aba.LastRowUsed()?.RowNumber() ?? linhaCabecalho;

        for (var l = linhaCabecalho + 1; l <= ultima; l++)
        {
            var leitor = new LeitorLinha(aba, l, mapa, avisos);
            var nome = leitor.Texto(CampoPlanilha.Nome);
            if (nome is null || TextoNormalizado.Normalizar(nome).StartsWith("TOTAL", StringComparison.Ordinal))
            {
                continue; // linha vazia, de separação ou de totais
            }

            var (optante, valorVt) = leitor.OptanteVt();
            linhas.Add(new LinhaPlanilhaLida(
                Linha: l,
                Nome: nome,
                Matricula: leitor.Matricula(),
                Cargo: leitor.Texto(CampoPlanilha.Cargo),
                Posto: leitor.Texto(CampoPlanilha.Posto),
                MesReferencia: leitor.Data(CampoPlanilha.MesReferencia),
                Admissao: leitor.Data(CampoPlanilha.Admissao),
                Demissao: leitor.Data(CampoPlanilha.Demissao),
                FaltaDias: leitor.Numero(CampoPlanilha.FaltaDias),
                FaltaHoras: leitor.Numero(CampoPlanilha.FaltaHoras),
                FaltaMinutos: leitor.Numero(CampoPlanilha.FaltaMinutos),
                Cobertura: leitor.Numero(CampoPlanilha.Cobertura),
                OptanteVt: optante,
                ValorVtDia: valorVt,
                Observacao: leitor.Texto(CampoPlanilha.Observacao),
                Calculados: new ValoresCalculadosSollo(
                    leitor.Numero(CampoPlanilha.ValorPosto),
                    leitor.Numero(CampoPlanilha.Remuneracao),
                    leitor.Numero(CampoPlanilha.DiasFaturados),
                    leitor.Numero(CampoPlanilha.TotalPosto),
                    leitor.Numero(CampoPlanilha.ValorVaDia),
                    leitor.Numero(CampoPlanilha.DiasVa),
                    leitor.Numero(CampoPlanilha.TotalVa),
                    leitor.Numero(CampoPlanilha.DescontoVaDias),
                    leitor.Numero(CampoPlanilha.ValorVtGo),
                    leitor.Numero(CampoPlanilha.DescontoVtDias),
                    leitor.Numero(CampoPlanilha.SalarioBruto),
                    leitor.Numero(CampoPlanilha.DecimoTerceiro),
                    leitor.Numero(CampoPlanilha.Ferias),
                    leitor.Numero(CampoPlanilha.AdicionalFgts),
                    leitor.Numero(CampoPlanilha.GrupoA),
                    leitor.Numero(CampoPlanilha.TotalProvisionado))));
        }

        avisos.AddRange(NomesDuplicados(linhas));
        avisos.AddRange(DatasForaDaCompetencia(linhas, competencia));
        return new ResultadoLeituraPlanilha(aba.Name, linhaCabecalho, linhas, [], avisos, cabecalho);
    }

    private static IEnumerable<AvisoPlanilha> NomesDuplicados(List<LinhaPlanilhaLida> linhas) =>
        linhas.GroupBy(l => TextoNormalizado.Normalizar(l.Nome))
            .Where(g => g.Count() > 1)
            .Select(g => g.Select(l => l.Linha).Order().ToList())
            .OrderBy(nums => nums[0])
            .Select(nums => new AvisoPlanilha(
                CodigosAvisoPlanilha.NomeDuplicado, nums[0], ColunasPlanilha.TituloNome,
                $"Linhas {Enumerar(nums)} têm o mesmo nome. Confira o vínculo de cada uma."));

    private static IEnumerable<AvisoPlanilha> DatasForaDaCompetencia(List<LinhaPlanilhaLida> linhas, MesCompetencia competencia)
    {
        var mes = $"{competencia.Mes:D2}/{competencia.Ano:D4}";
        foreach (var l in linhas)
        {
            if (l.Demissao is { } demissao && (demissao < competencia.PrimeiroDia || demissao > competencia.UltimoDia))
            {
                yield return new AvisoPlanilha(CodigosAvisoPlanilha.DataForaCompetencia, l.Linha, "DATA DE DEMISSAO",
                    $"Linha {l.Linha}: demissão em {Data(demissao)}, fora de {mes}.");
            }

            if (l.Admissao is { } admissao && admissao > competencia.UltimoDia)
            {
                yield return new AvisoPlanilha(CodigosAvisoPlanilha.DataForaCompetencia, l.Linha, "DATA DE ADMISSAO",
                    $"Linha {l.Linha}: admissão em {Data(admissao)}, depois de {mes}.");
            }
        }

        // Mês de referência: um aviso só, para não repetir em todas as linhas quando a planilha inteira é de outro mês.
        var divergentes = linhas
            .Where(l => l.MesReferencia is { } m && (m.Year != competencia.Ano || m.Month != competencia.Mes))
            .Select(l => l.Linha)
            .ToList();
        if (divergentes.Count > 0)
        {
            yield return new AvisoPlanilha(CodigosAvisoPlanilha.DataForaCompetencia, divergentes[0], "MES DE REFERENCIA",
                $"{divergentes.Count} linha(s) com o mês de referência diferente de {mes} (a primeira é a linha {divergentes[0]}).");
        }
    }

    // ------------------------------------------------------------------ células

    /// <summary>Fórmula: o valor gravado pelo Excel (não recalcula; as fórmulas da Sollo usam referências de tabela).</summary>
    internal static XLCellValue Valor(IXLCell celula) => celula.HasFormula ? celula.CachedValue : celula.Value;

    private static string? Texto(XLCellValue valor) => valor.Type switch
    {
        XLDataType.Text => Vazio(TextoNormalizado.LimparEspacos(valor.GetText())),
        XLDataType.Number => valor.GetNumber().ToString(CultureInfo.InvariantCulture),
        _ => null,
    };

    private static string? Vazio(string texto) => texto.Length == 0 ? null : texto;

    internal static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    private static string Enumerar(List<int> numeros) =>
        numeros.Count == 1 ? $"{numeros[0]}" : $"{string.Join(", ", numeros.Take(numeros.Count - 1))} e {numeros[^1]}";

    /// <summary>
    /// Número escrito como texto, no formato brasileiro: "12,34", "1.234,56", "R$ 12,34". Texto com ponto decimal
    /// ("12.34") NÃO é aceito: em pt-BR seria lido como 1234, e é melhor avisar do que errar o valor.
    /// </summary>
    internal static decimal? NumeroPtBr(string? texto)
    {
        if (texto is null)
        {
            return null;
        }

        var limpo = texto.Replace("R$", string.Empty, StringComparison.OrdinalIgnoreCase).Replace(' ', ' ').Trim();
        return RegexNumeroPtBr().IsMatch(limpo) && decimal.TryParse(limpo, NumberStyles.Number, PtBr, out var v) ? v : null;
    }

    internal static decimal? ParaDecimal(double numero) =>
        Math.Abs(numero) < 1e15 ? (decimal)numero : null;

    [GeneratedRegex(@"^-?(\d{1,3}(\.\d{3})+|\d+)(,\d+)?$")]
    private static partial Regex RegexNumeroPtBr();

    /// <summary>Lê os campos de uma linha e registra os avisos de valor inválido.</summary>
    private sealed class LeitorLinha(
        IXLWorksheet aba, int linha, Dictionary<CampoPlanilha, (int Coluna, string Titulo)> mapa, List<AvisoPlanilha> avisos)
    {
        private XLCellValue? Celula(CampoPlanilha campo, out string titulo)
        {
            if (!mapa.TryGetValue(campo, out var coluna))
            {
                titulo = string.Empty;
                return null;
            }

            titulo = coluna.Titulo;
            return Valor(aba.Cell(linha, coluna.Coluna));
        }

        public string? Texto(CampoPlanilha campo) =>
            Celula(campo, out _) is { } valor ? LeitorPlanilha.Texto(valor) : null;

        /// <summary>Matrícula vem como número em umas linhas e texto em outras: "12345" nos dois casos.</summary>
        public string? Matricula()
        {
            if (Celula(CampoPlanilha.Matricula, out _) is not { } valor)
            {
                return null;
            }

            return valor.Type == XLDataType.Number && valor.GetNumber() is var n && n == Math.Floor(n)
                ? ((long)n).ToString(CultureInfo.InvariantCulture)
                : LeitorPlanilha.Texto(valor);
        }

        public decimal? Numero(CampoPlanilha campo)
        {
            if (Celula(campo, out var titulo) is not { } valor)
            {
                return null;
            }

            switch (valor.Type)
            {
                case XLDataType.Blank:
                    return null;
                case XLDataType.Number when ParaDecimal(valor.GetNumber()) is { } numero:
                    return numero;
                case XLDataType.Text when string.IsNullOrWhiteSpace(valor.GetText()):
                    return null;
                case XLDataType.Text when NumeroPtBr(valor.GetText()) is { } numero:
                    return numero;
                default:
                    Avisar(titulo, "não é número");
                    return null;
            }
        }

        public DateOnly? Data(CampoPlanilha campo)
        {
            if (Celula(campo, out var titulo) is not { } valor)
            {
                return null;
            }

            switch (valor.Type)
            {
                case XLDataType.Blank:
                    return null;
                case XLDataType.DateTime:
                    return DateOnly.FromDateTime(valor.GetDateTime());
                case XLDataType.Number when valor.GetNumber() is >= 32874d and < 73051d: // 01/01/1990 a 01/01/2100, número de série do Excel
                    return DateOnly.FromDateTime(DateTime.FromOADate(valor.GetNumber()));
                case XLDataType.Text when string.IsNullOrWhiteSpace(valor.GetText()):
                    return null;
                case XLDataType.Text when DateOnly.TryParseExact(valor.GetText().Trim(), "dd/MM/yyyy", PtBr, DateTimeStyles.None, out var data):
                    return data;
                default:
                    Avisar(titulo, "não é data");
                    return null;
            }
        }

        /// <summary>
        /// Coluna OPTANTE DE VT (Q23, decidido em 03/12): número no formato brasileiro = optante, e o número é o valor
        /// do VT POR DIA; "NÃO OPTANTE" = não optante; qualquer outra coisa (inclusive vazio) = aviso, sem valor.
        /// </summary>
        public (bool? Optante, decimal? ValorDia) OptanteVt()
        {
            if (Celula(CampoPlanilha.OptanteVt, out var titulo) is not { } valor)
            {
                return (null, null);
            }

            if (valor.Type == XLDataType.Number && ParaDecimal(valor.GetNumber()) is { } numero)
            {
                return (true, numero);
            }

            if (valor.Type == XLDataType.Text)
            {
                var texto = valor.GetText();
                if (TextoNormalizado.Normalizar(texto) == "NAO OPTANTE")
                {
                    return (false, null);
                }

                if (NumeroPtBr(texto) is { } valorDia)
                {
                    return (true, valorDia);
                }
            }

            avisos.Add(new AvisoPlanilha(CodigosAvisoPlanilha.ValorInvalido, linha, titulo,
                $"Linha {linha}, coluna {titulo}: esperado 'NÃO OPTANTE' ou o valor do VT por dia (ex.: 12,34). A linha foi lida sem esse valor."));
            return (null, null);
        }

        private void Avisar(string titulo, string problema) =>
            avisos.Add(new AvisoPlanilha(CodigosAvisoPlanilha.ValorInvalido, linha, titulo,
                $"Linha {linha}, coluna {titulo}: o valor {problema}. A linha foi lida sem esse valor."));
    }
}
