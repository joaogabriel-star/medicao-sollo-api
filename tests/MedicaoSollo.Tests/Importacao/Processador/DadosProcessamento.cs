using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Tests.Importacao.Ponto;

namespace MedicaoSollo.Tests.Importacao.Processador;

/// <summary>
/// Dados FICTÍCIOS (D8) para os testes do processamento: o ponto da fixture (2 cartões de agosto/2026, um atestado
/// com o CPF de Alfa e uma página escaneada) movido para o mês do teste e com CPFs próprios do teste, para cada
/// teste ter os seus colaboradores no contrato do seed. A planilha é montada direto em memória.
/// </summary>
internal static class DadosProcessamento
{
    public const string NomeAlfa = GeradorFixturePonto.NomeAlfa;
    public const string NomeBeta = GeradorFixturePonto.NomeBeta;

    private static readonly DateOnly MesDaFixture = new(2026, 8, 1);

    /// <summary>CPFs fictícios do teste <paramref name="n"/> (1 a 99): "9nn.111.111-XX" e "9nn.222.222-XX".</summary>
    public static (string Alfa, string Beta) Cpfs(int n) => ($"9{n:00}.111.111-XX", $"9{n:00}.222.222-XX");

    /// <summary>O ponto da fixture, no mês <paramref name="mes"/> (precisa ter 31 dias) e com os CPFs do teste.</summary>
    public static ResultadoLeituraPonto Ponto(MesCompetencia mes, int n, Func<CartaoLido, CartaoLido>? ajustar = null)
    {
        var original = InterpretadorPonto.Interpretar(FixturePonto.Carregar());
        var meses = (mes.Ano - MesDaFixture.Year) * 12 + mes.Mes - MesDaFixture.Month;
        var (alfa, beta) = Cpfs(n);
        string Trocar(string? cpf) => cpf == GeradorFixturePonto.CpfAlfa ? alfa : cpf == GeradorFixturePonto.CpfBeta ? beta : cpf ?? string.Empty;

        var cartoes = original.Cartoes.Select(c =>
        {
            var movido = c with
            {
                Cpf = Trocar(c.Cpf),
                PeriodoInicio = c.PeriodoInicio?.AddMonths(meses),
                PeriodoFim = c.PeriodoFim?.AddMonths(meses),
                Dias = c.Dias.Select(d => d with { Data = d.Data.AddMonths(meses) }).ToList(),
            };
            return ajustar is null ? movido : ajustar(movido);
        }).ToList();
        var paginas = original.PaginasNaoCartao.Select(p => p with
        {
            Cpfs = p.Cpfs.Select(Trocar).ToList(),
            DatasCompletas = p.DatasCompletasNaPagina.Select(d => d.AddMonths(meses)).ToList(), // 3c-B: datasLidas no mês do teste
        }).ToList();

        return original with { Cartoes = cartoes, PaginasNaoCartao = paginas };
    }

    public static LinhaPlanilhaLida Linha(int linha, string nome, string? matricula = null, string cargo = "RECEPCIONISTA") =>
        new(linha, nome, matricula, cargo, null, null, null, null, null, null, null, null, null, null, null,
            new ValoresCalculadosSollo(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null));

    public static ResultadoLeituraPlanilha Planilha(params LinhaPlanilhaLida[] linhas) =>
        new("Medição Teste", 1, linhas, [], []);

    public static ResultadoLeituraPlanilha PlanilhaSemCabecalho() =>
        new(null, null, [], [new AvisoPlanilha(CodigosAvisoPlanilha.CabecalhoNaoEncontrado, null, null, "Cabeçalho não encontrado.")], []);
}

/// <summary>Leitor que devolve resultados prontos, no lugar do PdfPig e do ClosedXML.</summary>
internal sealed class LeitorFixo(ResultadoLeituraPonto ponto, ResultadoLeituraPlanilha planilha) : ILeitorArquivosProcessamento
{
    public Task<ResultadoLeituraPonto> LerPontoAsync(ArquivoImportado pdf, CancellationToken ct) => Task.FromResult(ponto);

    public Task<ResultadoLeituraPlanilha> LerPlanilhaAsync(ArquivoImportado planilha1, MesCompetencia mes, CancellationToken ct) =>
        Task.FromResult(planilha);

    /// <summary>As datas das páginas fictícias pedidas, como o PdfPig leria.</summary>
    public Task<IReadOnlySet<DiaMes>> LerDatasPaginasAsync(ArquivoImportado pdf, IReadOnlyCollection<int> paginas, CancellationToken ct) =>
        Task.FromResult<IReadOnlySet<DiaMes>>(ponto.PaginasNaoCartao
            .Where(p => paginas.Contains(p.Pagina))
            .SelectMany(p => p.DatasNaPagina)
            .ToHashSet());
}
