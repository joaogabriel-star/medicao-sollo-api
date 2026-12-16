using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Medicao;
using MedicaoSollo.Infrastructure.Persistencia;

namespace MedicaoSollo.Api.ComandosLocais;

/// <summary>
/// "-- comparar-medicao &lt;AAAA-MM&gt; &lt;arquivo-sollo.xlsx&gt;" (docs/04 4-F, M4, passo 3): calcula a medição do mês do
/// contrato 22/2025 (a mesma das rotas, <see cref="ConsultaMedicao"/>, numa transação <c>READ ONLY</c>: nada é gravado,
/// nem o registro da geração) e compara, linha a linha, com a planilha da Sollo lida pelo importador de sempre
/// (<see cref="LeitorPlanilha"/>). Imprime só o cabeçalho da Sollo (estrutura), contagens de pareamento e diferenças
/// por coluna: nunca nome, matrícula ou o caminho do arquivo. É o que valida novembro.
/// Use caminho ABSOLUTO (o <c>dotnet run</c> roda na pasta do projeto). Com <c>--launch-profile Producao</c>, o banco de
/// produção (cofre do seed).
/// <para>Também imprime (15/12) a diferença em E por cargo, os motivos das linhas só de um lado (com o cadastro inteiro
/// do contrato, lido em <c>READ ONLY</c>) e os avisos por código. <c>--faltas-da-sollo</c>: refaz E, F, P, Y e Z–AD com
/// L, M, N e O da planilha da Sollo, para separar o erro da fórmula do erro dos dados.</para>
/// </summary>
public static class ComandoCompararMedicao
{
    public const string Nome = "comparar-medicao";
    public const string OpcaoFaltasDaSollo = "--faltas-da-sollo";

    private const string Uso =
        "Uso: -- comparar-medicao <AAAA-MM> <arquivo-sollo.xlsx> [--faltas-da-sollo]  (só leitura; saída só com contagens)";

    public sealed record Argumentos(MesCompetencia Mes, string Arquivo, bool FaltasDaSollo = false);

    /// <summary>
    /// O mês, o arquivo e a opção depois de "comparar-medicao". Null se faltar, sobrar argumento, houver opção
    /// desconhecida ou o mês for inválido.
    /// </summary>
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
        if (opcoes.Any(o => !string.Equals(o, OpcaoFaltasDaSollo, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return posicionais.Count == 2 && MesCompetencia.TryParse(posicionais[0], out var mes)
            ? new Argumentos(mes, posicionais[1], opcoes.Count > 0)
            : null;
    }

    public static async Task<int> ExecutarAsync(
        IServiceProvider services, IReadOnlyList<string> args, TextWriter saida, TextWriter erro, CancellationToken ct = default)
    {
        if (LerArgumentos(args) is not { } argumentos)
        {
            await erro.WriteLineAsync(Uso);
            return 1;
        }

        ResultadoLeituraPlanilha leitura;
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
                await saida.WriteLineAsync($"Aviso: o arquivo passa de {RegrasUpload.LimitePlanilha / RegrasUpload.Megabyte} MB.");
            }

            await using var arquivo = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read);
            leitura = LeitorPlanilha.Ler(arquivo, argumentos.Mes);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Só o tipo do erro: a mensagem de uma biblioteca pode citar o conteúdo.
            await erro.WriteLineAsync($"Não foi possível ler o arquivo como .xlsx ({ex.GetType().Name}). Nada foi lido do banco.");
            return 1;
        }

        if (!leitura.Sucesso)
        {
            // Os erros de estrutura citam só títulos de coluna e números de linha.
            foreach (var e in leitura.Erros)
            {
                await erro.WriteLineAsync($"Layout não reconhecido: {e.Mensagem}");
            }

            return 1;
        }

        await using var escopo = services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
        var medicao = await ConsultaMedicao.CarregarDoSeedAsync(db, argumentos.Mes, ct);
        if (medicao is null)
        {
            await erro.WriteLineAsync("O contrato do seed não existe neste banco. Nada foi gravado.");
            return 1;
        }

        var cadastro = await ConsultaMedicao.CadastroDoSeedAsync(db, ct);
        var relatorio = ComparacaoMedicao.Comparar(medicao, leitura, cadastro, argumentos.FaltasDaSollo);
        foreach (var linha in ComparacaoMedicao.Linhas(argumentos.Mes, relatorio))
        {
            await saida.WriteLineAsync(linha);
        }

        await saida.WriteLineAsync(
            $"Sistema: {medicao.Avisos.Count} aviso(s), {medicao.Pendentes} dia(s) pendente(s) na conferência"
            + (medicao.SemPonto ? ", sem ponto importado" : string.Empty) + ". Nada foi gravado.");
        return 0;
    }
}
