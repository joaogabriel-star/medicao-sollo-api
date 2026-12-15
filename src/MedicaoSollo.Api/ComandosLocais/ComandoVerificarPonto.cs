using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;

namespace MedicaoSollo.Api.ComandosLocais;

/// <summary>
/// "-- verificar-ponto &lt;arquivo.xlsx&gt; [AAAA-MM] [--traducoes-padrao] [--mostrar-textos]" (4-D bis, passo 3):
/// conferência de sanidade do Excel do ponto, SÓ LEITURA. Lê o arquivo com o mesmo leitor e a mesma regra da rota
/// <c>POST /ponto/importar</c>, com os colaboradores e as traduções do contrato 22/2025 lidos numa transação
/// <c>READ ONLY</c> (o banco recusa qualquer escrita), e imprime só contagens: nunca nome, matrícula, observação ou o
/// caminho do arquivo.
/// <list type="bullet">
/// <item>Sem o mês, usa o mês com mais linhas do arquivo.</item>
/// <item><c>--traducoes-padrao</c>: usa o seed da 4-D bis (<see cref="TraducaoOcorrenciaPonto.Seed"/>) no lugar da
/// tabela do banco (útil enquanto a tabela do banco não tem os textos novos).</item>
/// <item><c>--mostrar-textos</c>: mostra os textos não reconhecidos (texto livre do arquivo: não cole a saída se algum
/// trouxer dado pessoal). Sem ela, cada texto sai só com o tamanho e a quantidade.</item>
/// </list>
/// Dev usa o banco de desenvolvimento (só colaboradores fictícios: quase nada vincula); com
/// <c>--launch-profile Producao</c>, o banco de produção, só leitura.
/// </summary>
public static class ComandoVerificarPonto
{
    public const string Nome = "verificar-ponto";
    public const string OpcaoTraducoesPadrao = "--traducoes-padrao";
    public const string OpcaoMostrarTextos = "--mostrar-textos";

    private const string Uso =
        "Uso: -- verificar-ponto <arquivo.xlsx> [AAAA-MM] [--traducoes-padrao] [--mostrar-textos]  (só leitura; saída só com contagens)";

    public sealed record Argumentos(string Arquivo, string? Mes, bool TraducoesPadrao, bool MostrarTextos);

    /// <summary>O que vem depois de "verificar-ponto". Null se faltar o arquivo, sobrar argumento ou houver opção desconhecida.</summary>
    public static Argumentos? LerArgumentos(IReadOnlyList<string> args)
    {
        var posicao = args.ToList().FindIndex(a => string.Equals(a, Nome, StringComparison.OrdinalIgnoreCase));
        if (posicao < 0)
        {
            return null;
        }

        var resto = args.Skip(posicao + 1).ToList();
        var opcoes = resto.Where(a => a.StartsWith("--", StringComparison.Ordinal)).ToList();
        var posicionais = resto.Where(a => !a.StartsWith("--", StringComparison.Ordinal)).ToList();
        var conhecidas = new[] { OpcaoTraducoesPadrao, OpcaoMostrarTextos };
        if (posicionais.Count is < 1 or > 2 || opcoes.Any(o => !conhecidas.Contains(o, StringComparer.OrdinalIgnoreCase)))
        {
            return null;
        }

        return new Argumentos(
            posicionais[0],
            posicionais.Count == 2 ? posicionais[1] : null,
            opcoes.Contains(OpcaoTraducoesPadrao, StringComparer.OrdinalIgnoreCase),
            opcoes.Contains(OpcaoMostrarTextos, StringComparer.OrdinalIgnoreCase));
    }

    public static async Task<int> ExecutarAsync(
        IServiceProvider services, IReadOnlyList<string> args, TextWriter saida, TextWriter erro, CancellationToken ct = default)
    {
        var argumentos = LerArgumentos(args);
        if (argumentos is null)
        {
            await erro.WriteLineAsync(Uso);
            return 1;
        }

        MesCompetencia? mesInformado = null;
        if (argumentos.Mes is not null)
        {
            if (!MesCompetencia.TryParse(argumentos.Mes, out var m))
            {
                await erro.WriteLineAsync("Mês inválido: use AAAA-MM. Nada foi lido.");
                return 1;
            }

            mesInformado = m;
        }

        ResultadoLeituraPonto leitura;
        try
        {
            var caminho = Path.GetFullPath(argumentos.Arquivo);
            if (!File.Exists(caminho))
            {
                await erro.WriteLineAsync("O arquivo não existe. Nada foi lido.");
                return 1;
            }

            if (new FileInfo(caminho).Length > RegrasUpload.LimitePlanilha)
            {
                await saida.WriteLineAsync($"Aviso: o arquivo passa de {RegrasUpload.LimitePlanilha / RegrasUpload.Megabyte} MB; a rota de importação o recusaria (413).");
            }

            await using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
            leitura = LeitorPontoExcel.Ler(arquivo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Só o tipo do erro: a mensagem de uma biblioteca pode citar o conteúdo.
            await erro.WriteLineAsync($"Não foi possível ler o arquivo como .xlsx ({ex.GetType().Name}). Nada foi lido do banco.");
            return 1;
        }

        if (leitura.ColunasFaltando.Count > 0)
        {
            await erro.WriteLineAsync($"Layout não reconhecido (a rota responderia 400). Faltam as colunas: {string.Join(", ", leitura.ColunasFaltando)}.");
            return 1;
        }

        if ((mesInformado ?? VerificacaoPonto.MesMaisFrequente(leitura.Linhas)) is not { } mes)
        {
            await erro.WriteLineAsync("Nenhuma linha com data legível: informe o mês (AAAA-MM).");
            return 1;
        }

        await using var escopo = services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
        if (await VerificacaoPonto.LerDoBancoAsync(db, ct) is not { } doBanco)
        {
            await erro.WriteLineAsync("O contrato do seed não existe neste banco. Nada foi gravado.");
            return 1;
        }

        var colaboradores = doBanco.Colaboradores;
        var (traducoes, origem) = argumentos.TraducoesPadrao
            ? (VerificacaoPonto.IndiceSeed(), "seed da 4-D bis")
            : (ClassificacaoDiaPonto.Indice(doBanco.Traducoes), "tabela do banco");

        var resultado = ImportacaoPontoExcel.Aplicar(leitura.Linhas, colaboradores, mes, traducoes);
        var relatorio = VerificacaoPonto.Montar(leitura.Linhas, resultado, mes);
        foreach (var linha in VerificacaoPonto.Linhas(relatorio, origem, traducoes.Count, argumentos.MostrarTextos))
        {
            await saida.WriteLineAsync(linha);
        }

        await saida.WriteLineAsync($"Colaboradores do contrato no banco: {colaboradores.Count}. Nada foi gravado.");
        return 0;
    }
}
