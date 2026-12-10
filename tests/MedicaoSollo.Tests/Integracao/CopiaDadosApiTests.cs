using MedicaoSollo.Infrastructure.Copia;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Shouldly;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Ida e volta da cópia de dados sem pg_dump (10/12) no banco de testes: exporta o schema "public" (com tudo o que as
/// outras classes da coleção gravaram), migra um schema NOVO até a mesma versão e importa lá. O "public" nunca é
/// alterado; o schema da cópia é apagado no fim.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class CopiaDadosApiTests(ApiFixture fixture)
{
    private const string Publico = "public";

    [FactSkipSemBanco]
    public async Task Exportar_e_importar_num_schema_novo_devolve_exatamente_os_mesmos_dados()
    {
        _ = fixture; // a fixture recria o banco, migra e roda o seed antes da coleção
        var pasta = Path.Combine(Path.GetTempPath(), "medicao-sollo-copia", Guid.NewGuid().ToString("N"));
        var schema = $"copia_teste_{Guid.NewGuid():N}"[..24];

        await using var conexao = new NpgsqlConnection(BancoDeTestes.ConnectionString);
        await conexao.OpenAsync();
        try
        {
            // Ida
            var resumo = await CopiaDados.ExportarAsync(conexao, Publico, pasta, DateTimeOffset.UtcNow);

            resumo.Ambiente.ShouldBe("dev"); // testes contam como dev
            resumo.UltimaMigration.ShouldBe(await UltimaMigrationDoCodigoAsync());
            resumo.Tabelas.Select(t => t.Nome).ShouldContain(CopiaDados.TabelaMigrations);
            resumo.Tabelas.Select(t => t.Nome).ShouldContain("pendencia");
            foreach (var t in resumo.Tabelas)
            {
                File.Exists(Path.Combine(pasta, t.Arquivo)).ShouldBeTrue();
                (await ContarAsync(conexao, Publico, t.Nome)).ShouldBe(t.Linhas, t.Nome);
            }

            // A ordem de carga respeita as chaves: contrato antes de competência, competência antes de pendência.
            var ordem = resumo.Tabelas.ToDictionary(t => t.Nome, t => t.Ordem);
            ordem["contrato"].ShouldBeLessThan(ordem["competencia"]);
            ordem["competencia"].ShouldBeLessThan(ordem["pendencia"]);
            ordem["pendencia"].ShouldBeLessThan(ordem["pendencia_interacao"]);
            resumo.Tabelas.Sum(t => t.Linhas).ShouldBeGreaterThan(0);

            // Volta: um schema novo, migrado até a versão da cópia, vazio.
            await ExecutarAsync(conexao, $"CREATE SCHEMA \"{schema}\"");
            await MigrarAsync(schema, resumo.UltimaMigration);
            await CopiaDados.ImportarAsync(conexao, schema, pasta);

            foreach (var t in resumo.Tabelas)
            {
                (await ContarAsync(conexao, schema, t.Nome)).ShouldBe(t.Linhas, t.Nome);
                (await ImpressaoAsync(conexao, schema, t.Nome)).ShouldBe(await ImpressaoAsync(conexao, Publico, t.Nome), t.Nome);
            }

            // Importar de novo: o destino não está mais vazio, e nada muda.
            var antes = await ContarAsync(conexao, schema, "pendencia");
            (await Should.ThrowAsync<InvalidOperationException>(() => CopiaDados.ImportarAsync(conexao, schema, pasta)))
                .Message.ShouldContain("não está vazia");
            (await ContarAsync(conexao, schema, "pendencia")).ShouldBe(antes);
        }
        finally
        {
            await ExecutarAsync(conexao, $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE");
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, recursive: true);
            }
        }
    }

    [FactSkipSemBanco]
    public async Task Arquivo_alterado_ou_versao_diferente_e_recusado_antes_de_gravar()
    {
        _ = fixture;
        var pasta = Path.Combine(Path.GetTempPath(), "medicao-sollo-copia", Guid.NewGuid().ToString("N"));
        var schema = $"copia_teste_{Guid.NewGuid():N}"[..24];

        await using var conexao = new NpgsqlConnection(BancoDeTestes.ConnectionString);
        await conexao.OpenAsync();
        try
        {
            var resumo = await CopiaDados.ExportarAsync(conexao, Publico, pasta, DateTimeOffset.UtcNow);

            // Pasta já usada: a exportação não mistura cópias.
            (await Should.ThrowAsync<InvalidOperationException>(() => CopiaDados.ExportarAsync(conexao, Publico, pasta, DateTimeOffset.UtcNow)))
                .Message.ShouldContain("não está vazia");

            // Destino numa versão anterior à da cópia (tabelas ou migration diferentes: recusa, seja qual for o motivo).
            await ExecutarAsync(conexao, $"CREATE SCHEMA \"{schema}\"");
            var anterior = (await MigrationsDoCodigoAsync()).Where(m => string.CompareOrdinal(m, resumo.UltimaMigration) < 0).Max()!;
            await MigrarAsync(schema, anterior);
            (await Should.ThrowAsync<InvalidOperationException>(() => CopiaDados.ImportarAsync(conexao, schema, pasta)))
                .Message.ShouldContain("Nada foi gravado");

            // Mesma versão, mas um arquivo alterado depois da cópia.
            await MigrarAsync(schema, resumo.UltimaMigration);
            var contrato = resumo.Tabelas.Single(t => t.Nome == "contrato");
            await File.AppendAllTextAsync(Path.Combine(pasta, contrato.Arquivo), "\n");
            (await Should.ThrowAsync<InvalidOperationException>(() => CopiaDados.ImportarAsync(conexao, schema, pasta)))
                .Message.ShouldContain("tabela contrato");

            (await ContarAsync(conexao, schema, "contrato")).ShouldBe(0); // nada foi gravado
        }
        finally
        {
            await ExecutarAsync(conexao, $"DROP SCHEMA IF EXISTS \"{schema}\" CASCADE");
            if (Directory.Exists(pasta))
            {
                Directory.Delete(pasta, recursive: true);
            }
        }
    }

    /// <summary>Migra o schema novo com o próprio DbContext da aplicação: tabelas e histórico dentro dele (search path).</summary>
    private static async Task MigrarAsync(string schema, string ate)
    {
        await using var db = await ContextoNoSchemaAsync(schema);
        await db.GetService<IMigrator>().MigrateAsync(ate);
    }

    private static async Task<List<string>> MigrationsDoCodigoAsync()
    {
        await using var db = await ContextoNoSchemaAsync(Publico);
        return db.Database.GetMigrations().ToList();
    }

    private static async Task<string> UltimaMigrationDoCodigoAsync() => (await MigrationsDoCodigoAsync()).Max()!;

    /// <summary>
    /// DbContext numa conexão já aberta com <c>SET search_path</c>. O parâmetro "Search Path" da connection string vai na
    /// abertura da conexão, e o proxy do Neon o ignora (10/12): a migration caía no "public". O SET vale em qualquer Postgres.
    /// </summary>
    private static async Task<MedicaoSolloDbContext> ContextoNoSchemaAsync(string schema)
    {
        var conexao = new NpgsqlConnection(BancoDeTestes.ConnectionString);
        await conexao.OpenAsync();
        await ExecutarAsync(conexao, $"SET search_path TO \"{schema}\"");
        var opcoes = new DbContextOptionsBuilder<MedicaoSolloDbContext>()
            .UseNpgsql(conexao, contextOwnsConnection: true, o => o.MigrationsHistoryTable(CopiaDados.TabelaMigrations, schema))
            .Options;
        return new MedicaoSolloDbContext(opcoes);
    }

    private static async Task<long> ContarAsync(NpgsqlConnection conexao, string schema, string tabela)
    {
        await using var comando = new NpgsqlCommand($"SELECT count(*) FROM \"{schema}\".\"{tabela}\"", conexao);
        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    /// <summary>Impressão digital do conteúdo: md5 de todas as linhas como texto, em ordem.</summary>
    private static async Task<string> ImpressaoAsync(NpgsqlConnection conexao, string schema, string tabela)
    {
        await using var comando = new NpgsqlCommand(
            $"SELECT md5(coalesce(string_agg(t::text, '|' ORDER BY t::text), '')) FROM \"{schema}\".\"{tabela}\" t", conexao);
        return (string)(await comando.ExecuteScalarAsync())!;
    }

    private static async Task ExecutarAsync(NpgsqlConnection conexao, string sql)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        await comando.ExecuteNonQueryAsync();
    }
}
