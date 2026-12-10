using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MedicaoSollo.Infrastructure.Ambientes;
using Npgsql;

namespace MedicaoSollo.Infrastructure.Copia;

/// <summary>Uma tabela copiada: ordem de carga (mães antes das filhas), arquivo CSV, linhas e SHA-256 do arquivo.</summary>
public sealed record TabelaCopiada(int Ordem, string Nome, string Arquivo, long Linhas, string Sha256);

/// <summary>O <c>resumo.json</c> da cópia: de onde veio (marcador), em que versão do schema (última migration) e as tabelas.</summary>
public sealed record ResumoCopia(int Versao, DateTimeOffset ExportadoEm, string? Ambiente, string UltimaMigration,
    IReadOnlyList<TabelaCopiada> Tabelas);

/// <summary>
/// Cópia de segurança dos DADOS de um schema, sem pg_dump (a máquina do responsável não roda os executáveis do
/// PostgreSQL, 10/12). O schema vem das migrations: a cópia guarda a última aplicada, e a volta migra um banco vazio
/// até ela antes de carregar. Uma tabela por arquivo CSV (COPY do próprio Postgres, que faz a ida e a volta sem perda
/// de tipo), todas lidas numa só transação REPEATABLE READ (um retrato consistente). Nada de conteúdo vai para a tela
/// ou para o log: só nomes de tabelas e contagens.
/// </summary>
public static class CopiaDados
{
    public const int VersaoFormato = 1;
    public const string ArquivoResumo = "resumo.json";
    public const string TabelaMigrations = "__EFMigrationsHistory";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// Grava cada tabela do <paramref name="schema"/> em <paramref name="pasta"/> (que precisa estar vazia ou não existir)
    /// e o resumo por último: cópia sem resumo é cópia incompleta.
    /// </summary>
    public static async Task<ResumoCopia> ExportarAsync(
        NpgsqlConnection conexao, string schema, string pasta, DateTimeOffset agora, CancellationToken ct = default)
    {
        if (Directory.Exists(pasta) && Directory.EnumerateFileSystemEntries(pasta).Any())
        {
            throw new InvalidOperationException("A pasta da cópia já existe e não está vazia. Use uma pasta nova.");
        }

        Directory.CreateDirectory(pasta);

        await using var transacao = await conexao.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await ExecutarAsync(conexao, "SET TRANSACTION READ ONLY", ct);

        var ordem = OrdemPorChaves(await TabelasAsync(conexao, schema, ct), await ChavesAsync(conexao, schema, ct));
        var ultimaMigration = await UltimaMigrationAsync(conexao, schema, ct)
            ?? throw new InvalidOperationException($"O schema não tem a tabela {TabelaMigrations} com migrations: nada para copiar.");
        var ambiente = ordem.Contains(MarcadorAmbiente.Tabela)
            ? await EscalarAsync(conexao,
                $"SELECT ambiente FROM {Nome(schema, MarcadorAmbiente.Tabela)} WHERE chave = '{MarcadorAmbiente.ChaveUnica}'", ct) as string
            : null;

        var tabelas = new List<TabelaCopiada>();
        for (var i = 0; i < ordem.Count; i++)
        {
            var tabela = ordem[i];
            var linhas = Convert.ToInt64(await EscalarAsync(conexao, $"SELECT count(*) FROM {Nome(schema, tabela)}", ct));
            var arquivo = $"{i + 1:D2}-{tabela}.csv";
            var caminho = Path.Combine(pasta, arquivo);

            using (var leitor = await conexao.BeginTextExportAsync(
                       $"COPY {Nome(schema, tabela)} TO STDOUT (FORMAT csv, HEADER true)", ct))
            {
                await using var escritor = new StreamWriter(caminho, append: false, new UTF8Encoding(false));
                await CopiarAsync(leitor, escritor, ct);
            }

            tabelas.Add(new TabelaCopiada(i + 1, tabela, arquivo, linhas, await Sha256Async(caminho, ct)));
        }

        await transacao.CommitAsync(ct);

        var resumo = new ResumoCopia(VersaoFormato, agora, ambiente, ultimaMigration, tabelas);
        await File.WriteAllTextAsync(Path.Combine(pasta, ArquivoResumo), JsonSerializer.Serialize(resumo, Json), ct);
        return resumo;
    }

    /// <summary>Lê e valida o resumo de uma cópia (sem abrir o banco).</summary>
    public static ResumoCopia LerResumo(string pasta)
    {
        var caminho = Path.Combine(pasta, ArquivoResumo);
        if (!File.Exists(caminho))
        {
            throw new InvalidOperationException($"A pasta não tem o {ArquivoResumo}: não é uma cópia completa.");
        }

        var resumo = JsonSerializer.Deserialize<ResumoCopia>(File.ReadAllText(caminho), Json)
            ?? throw new InvalidOperationException($"{ArquivoResumo} vazio.");
        if (resumo.Versao != VersaoFormato)
        {
            throw new InvalidOperationException($"{ArquivoResumo} no formato {resumo.Versao}; este código lê o formato {VersaoFormato}.");
        }

        if (string.IsNullOrWhiteSpace(resumo.UltimaMigration) || resumo.Tabelas is not { Count: > 0 })
        {
            throw new InvalidOperationException($"{ArquivoResumo} sem migration ou sem tabelas.");
        }

        return resumo;
    }

    /// <summary>
    /// Carrega a cópia no <paramref name="schema"/>, que precisa estar migrado até a MESMA migration da cópia e com todas
    /// as tabelas vazias (a do histórico de migrations fica como está). Confere os arquivos (SHA-256) antes de gravar
    /// qualquer coisa; tudo numa transação, que confere a contagem de cada tabela. Qualquer diferença desfaz tudo.
    /// </summary>
    public static async Task<ResumoCopia> ImportarAsync(
        NpgsqlConnection conexao, string schema, string pasta, CancellationToken ct = default)
    {
        var resumo = LerResumo(pasta);
        foreach (var t in resumo.Tabelas)
        {
            var caminho = Path.Combine(pasta, t.Arquivo);
            if (!File.Exists(caminho) || await Sha256Async(caminho, ct) != t.Sha256)
            {
                throw new InvalidOperationException($"O arquivo da tabela {t.Nome} falta ou foi alterado (SHA-256 diferente). Nada foi gravado.");
            }
        }

        var destino = await TabelasAsync(conexao, schema, ct);
        var copiadas = resumo.Tabelas.Select(t => t.Nome).ToList();
        var faltam = copiadas.Except(destino, StringComparer.Ordinal).ToList();
        var sobram = destino.Except(copiadas, StringComparer.Ordinal).ToList();
        if (faltam.Count > 0 || sobram.Count > 0)
        {
            throw new InvalidOperationException(
                $"As tabelas do destino não são as da cópia (só na cópia: {Lista(faltam)}; só no destino: {Lista(sobram)}). Nada foi gravado.");
        }

        var migration = await UltimaMigrationAsync(conexao, schema, ct);
        if (migration != resumo.UltimaMigration)
        {
            throw new InvalidOperationException(
                $"O destino está na migration {migration ?? "(nenhuma)"} e a cópia na {resumo.UltimaMigration}. Nada foi gravado.");
        }

        await using var transacao = await conexao.BeginTransactionAsync(ct);
        foreach (var t in resumo.Tabelas.Where(t => t.Nome != TabelaMigrations))
        {
            if (Convert.ToInt64(await EscalarAsync(conexao, $"SELECT count(*) FROM {Nome(schema, t.Nome)}", ct)) > 0)
            {
                throw new InvalidOperationException($"A tabela {t.Nome} do destino não está vazia. Nada foi gravado.");
            }
        }

        foreach (var t in resumo.Tabelas.OrderBy(t => t.Ordem).Where(t => t.Nome != TabelaMigrations))
        {
            var caminho = Path.Combine(pasta, t.Arquivo);
            var colunas = string.Join(", ", ColunasDoCabecalho(caminho).Select(Aspas));

            // O COPY só termina (e só acusa erro de dado) quando o escritor é fechado: por isso o bloco próprio.
            await using (var escritor = await conexao.BeginTextImportAsync(
                             $"COPY {Nome(schema, t.Nome)} ({colunas}) FROM STDIN (FORMAT csv, HEADER true)", ct))
            {
                using var leitor = new StreamReader(caminho, new UTF8Encoding(false));
                await CopiarAsync(leitor, escritor, ct);
            }

            var carregadas = Convert.ToInt64(await EscalarAsync(conexao, $"SELECT count(*) FROM {Nome(schema, t.Nome)}", ct));
            if (carregadas != t.Linhas)
            {
                throw new InvalidOperationException($"A tabela {t.Nome} recebeu {carregadas} linha(s); a cópia tem {t.Linhas}. Nada foi gravado.");
            }
        }

        await transacao.CommitAsync(ct);
        return resumo;
    }

    /// <summary>
    /// Ordem de carga: toda tabela depois das tabelas que ela referencia (chave estrangeira). Empate em ordem alfabética,
    /// para a cópia sair sempre igual. Autorreferência não conta (o Postgres confere no fim do COPY). Ciclo = erro.
    /// </summary>
    public static IReadOnlyList<string> OrdemPorChaves(IEnumerable<string> tabelas, IEnumerable<(string Filha, string Mae)> chaves)
    {
        var pendentes = new SortedSet<string>(tabelas, StringComparer.Ordinal);
        var maes = pendentes.ToDictionary(t => t, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var (filha, mae) in chaves)
        {
            if (filha != mae && maes.ContainsKey(filha) && maes.ContainsKey(mae))
            {
                maes[filha].Add(mae);
            }
        }

        var ordem = new List<string>();
        while (pendentes.Count > 0)
        {
            var prontas = pendentes.Where(t => !maes[t].Any(pendentes.Contains)).ToList();
            if (prontas.Count == 0)
            {
                throw new InvalidOperationException($"Ciclo de chaves estrangeiras entre as tabelas: {string.Join(", ", pendentes)}.");
            }

            foreach (var t in prontas)
            {
                ordem.Add(t);
                pendentes.Remove(t);
            }
        }

        return ordem;
    }

    /// <summary>Nomes das colunas na 1ª linha do CSV (o cabeçalho que o próprio COPY gravou), com as aspas do CSV desfeitas.</summary>
    internal static IReadOnlyList<string> ColunasDoCabecalho(string caminho)
    {
        using var leitor = new StreamReader(caminho, new UTF8Encoding(false));
        var cabecalho = leitor.ReadLine();
        if (string.IsNullOrEmpty(cabecalho))
        {
            throw new InvalidOperationException($"O arquivo {Path.GetFileName(caminho)} não tem cabeçalho.");
        }

        var colunas = new List<string>();
        var atual = new StringBuilder();
        var entreAspas = false;
        for (var i = 0; i < cabecalho.Length; i++)
        {
            var c = cabecalho[i];
            if (entreAspas)
            {
                if (c == '"' && i + 1 < cabecalho.Length && cabecalho[i + 1] == '"')
                {
                    atual.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreAspas = false;
                }
                else
                {
                    atual.Append(c);
                }
            }
            else if (c == '"')
            {
                entreAspas = true;
            }
            else if (c == ',')
            {
                colunas.Add(atual.ToString());
                atual.Clear();
            }
            else
            {
                atual.Append(c);
            }
        }

        colunas.Add(atual.ToString());
        return colunas;
    }

    /// <summary>Última migration aplicada no schema; null sem a tabela de histórico.</summary>
    public static async Task<string?> UltimaMigrationAsync(NpgsqlConnection conexao, string schema, CancellationToken ct = default)
    {
        if (!(await TabelasAsync(conexao, schema, ct)).Contains(TabelaMigrations))
        {
            return null;
        }

        return await EscalarAsync(conexao,
            $"SELECT \"MigrationId\" FROM {Nome(schema, TabelaMigrations)} ORDER BY \"MigrationId\" DESC LIMIT 1", ct) as string;
    }

    private static async Task<List<string>> TabelasAsync(NpgsqlConnection conexao, string schema, CancellationToken ct)
    {
        await using var comando = new NpgsqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = @schema AND table_type = 'BASE TABLE'", conexao);
        comando.Parameters.AddWithValue("schema", schema);
        var tabelas = new List<string>();
        await using var leitor = await comando.ExecuteReaderAsync(ct);
        while (await leitor.ReadAsync(ct))
        {
            tabelas.Add(leitor.GetString(0));
        }

        return tabelas;
    }

    private static async Task<List<(string Filha, string Mae)>> ChavesAsync(NpgsqlConnection conexao, string schema, CancellationToken ct)
    {
        await using var comando = new NpgsqlCommand("""
            SELECT filha.relname, mae.relname
            FROM pg_constraint c
            JOIN pg_class filha ON filha.oid = c.conrelid
            JOIN pg_class mae ON mae.oid = c.confrelid
            JOIN pg_namespace n ON n.oid = filha.relnamespace
            WHERE c.contype = 'f' AND n.nspname = @schema
            """, conexao);
        comando.Parameters.AddWithValue("schema", schema);
        var chaves = new List<(string, string)>();
        await using var leitor = await comando.ExecuteReaderAsync(ct);
        while (await leitor.ReadAsync(ct))
        {
            chaves.Add((leitor.GetString(0), leitor.GetString(1)));
        }

        return chaves;
    }

    private static async Task<object?> EscalarAsync(NpgsqlConnection conexao, string sql, CancellationToken ct)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        var valor = await comando.ExecuteScalarAsync(ct);
        return valor is DBNull ? null : valor;
    }

    private static async Task ExecutarAsync(NpgsqlConnection conexao, string sql, CancellationToken ct)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync(ct);
    }

    private static async Task CopiarAsync(TextReader origem, TextWriter destino, CancellationToken ct)
    {
        var buffer = new char[64 * 1024];
        int lidos;
        while ((lidos = await origem.ReadAsync(buffer, ct)) > 0)
        {
            await destino.WriteAsync(buffer.AsMemory(0, lidos), ct);
        }
    }

    private static async Task<string> Sha256Async(string caminho, CancellationToken ct)
    {
        await using var arquivo = File.OpenRead(caminho);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(arquivo, ct));
    }

    private static string Nome(string schema, string tabela) => $"{Aspas(schema)}.{Aspas(tabela)}";

    private static string Aspas(string identificador) => "\"" + identificador.Replace("\"", "\"\"") + "\"";

    private static string Lista(IReadOnlyCollection<string> nomes) => nomes.Count == 0 ? "nenhuma" : string.Join(", ", nomes);
}
