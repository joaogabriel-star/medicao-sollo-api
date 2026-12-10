using MedicaoSollo.Infrastructure.Ambientes;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Banco dedicado aos testes de integração, informado na variável de ambiente <c>TESTS_DB</c>
/// (connection string do Npgsql, no formato "Host=...;Port=...;Database=...;Username=...;Password=...").
/// ATENÇÃO: a cada execução o schema "public" desse banco é APAGADO e recriado.
/// </summary>
public static class BancoDeTestes
{
    public const string VariavelAmbiente = "TESTS_DB";

    /// <summary>UserSecretsId do projeto Api. Serve só para conferir qual é o banco de desenvolvimento.</summary>
    private const string UserSecretsIdApi = "medicao-sollo-api-7c1f2d4e";

    public const string MotivoSkip =
        $"Testes de integração pulados: a variável de ambiente {VariavelAmbiente} não está definida. " +
        "Aponte-a para um banco Postgres DEDICADO aos testes (o schema 'public' dele é apagado a cada execução). Ver README.";

    public static string? ConnectionString
    {
        get
        {
            var valor = Environment.GetEnvironmentVariable(VariavelAmbiente);
            return string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
        }
    }

    public static bool Configurado => ConnectionString is not null;

    /// <summary>
    /// Trava de segurança: recusa rodar se o banco de testes for o mesmo do desenvolvimento
    /// (user-secrets ou variável ConnectionStrings__Default), porque os testes apagam o schema "public".
    /// Compara servidor, porta, banco e usuário (no pooler do Supabase o servidor é o mesmo e o usuário traz o projeto).
    /// </summary>
    public static void ExigirDiferenteDoDesenvolvimento(string connectionStringTestes)
    {
        NpgsqlConnectionStringBuilder testes;
        try
        {
            testes = new NpgsqlConnectionStringBuilder(connectionStringTestes);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            // Sem a exceção interna: a do Npgsql repete o texto inteiro da connection string, com a senha (10/12).
            throw new InvalidOperationException(
                $"{VariavelAmbiente} não é uma connection string válida do Npgsql. Use o formato " +
                "\"Host=...;Port=5432;Database=postgres;Username=...;Password=...;SSL Mode=Require\" (não a URL postgresql://).");
        }

        var configuracao = new ConfigurationBuilder()
            .AddUserSecrets(UserSecretsIdApi)
            .AddEnvironmentVariables()
            .Build();

        // D31: nunca o projeto de produção (dados reais), quando o ref dele está no cofre de dev.
        TravasBanco.RecusarBancoDeProducao(connectionStringTestes, configuracao[AmbienteProducao.ChaveRefProducao], VariavelAmbiente);

        var desenvolvimento = configuracao.GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(desenvolvimento))
        {
            return; // não há banco de desenvolvimento configurado nesta máquina: nada para comparar.
        }

        var mesmoTexto = string.Equals(desenvolvimento.Trim(), connectionStringTestes, StringComparison.Ordinal);

        var mesmoBanco = false;
        try
        {
            var dev = new NpgsqlConnectionStringBuilder(desenvolvimento);
            mesmoBanco =
                string.Equals(dev.Host, testes.Host, StringComparison.OrdinalIgnoreCase) &&
                dev.Port == testes.Port &&
                string.Equals(dev.Database, testes.Database, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(dev.Username, testes.Username, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            // A string de desenvolvimento não é key-value do Npgsql: só vale a comparação de texto acima.
        }

        if (mesmoTexto || mesmoBanco)
        {
            throw new InvalidOperationException(
                $"{VariavelAmbiente} aponta para o MESMO banco da connection string de desenvolvimento. " +
                "Os testes apagam o schema 'public'; recusando rodar. Use um banco/projeto separado só para testes.");
        }
    }

    /// <summary>Apaga e recria o schema "public" (e devolve as permissões padrão do Supabase, se esses papéis existirem).</summary>
    public static async Task RecriarSchemaPublicAsync(string connectionString)
    {
        await using var conexao = new NpgsqlConnection(connectionString);
        await conexao.OpenAsync();

        // D31: nunca apaga um banco marcado como produção, seja qual for a connection string.
        await using (var marcador = conexao.CreateCommand())
        {
            marcador.CommandText = "SELECT ambiente FROM marcador_ambiente WHERE chave = 'ambiente'";
            try
            {
                if (await marcador.ExecuteScalarAsync() is string ambiente && ambiente == AmbienteProducao.MarcadorProducao)
                {
                    throw new InvalidOperationException(
                        $"{VariavelAmbiente} aponta para um banco marcado como 'producao'. Os testes apagam o schema; recusando rodar.");
                }
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
            {
                // banco sem marcador: segue.
            }
        }

        await using var comando = conexao.CreateCommand();
        comando.CommandText = """
            DROP SCHEMA IF EXISTS public CASCADE;
            CREATE SCHEMA public;
            DO $$
            DECLARE papel text;
            BEGIN
                FOREACH papel IN ARRAY ARRAY['postgres', 'anon', 'authenticated', 'service_role'] LOOP
                    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = papel) THEN
                        EXECUTE format('GRANT USAGE, CREATE ON SCHEMA public TO %I', papel);
                    END IF;
                END LOOP;
            END $$;
            """;
        await comando.ExecuteNonQueryAsync();
    }
}

/// <summary>[Fact] que aparece como "ignorado" (com motivo) quando TESTS_DB não está definida.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class FactSkipSemBancoAttribute : FactAttribute
{
    public FactSkipSemBancoAttribute()
    {
        if (!BancoDeTestes.Configurado)
        {
            Skip = BancoDeTestes.MotivoSkip;
        }
    }
}

/// <summary>[Theory] que aparece como "ignorado" (com motivo) quando TESTS_DB não está definida.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class TheorySkipSemBancoAttribute : TheoryAttribute
{
    public TheorySkipSemBancoAttribute()
    {
        if (!BancoDeTestes.Configurado)
        {
            Skip = BancoDeTestes.MotivoSkip;
        }
    }
}
