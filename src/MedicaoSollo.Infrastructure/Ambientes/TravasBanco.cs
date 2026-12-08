using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MedicaoSollo.Infrastructure.Ambientes;

/// <summary>
/// Escolhe a connection string do ambiente e confere que ela não aponta para o banco errado (D31).
/// Producao: só <c>ConnectionStrings:Producao</c>, nunca o projeto Supabase de dev nem o Neon (banco de testes).
/// Demais ambientes: a <c>Default</c>, que não pode ser o projeto de produção quando o ref dele é conhecido.
/// A trava definitiva é o marcador no banco (<see cref="TravasMarcador"/>). As mensagens nunca trazem a connection string.
/// </summary>
public static class TravasBanco
{
    public static string ConnectionString(IConfiguration configuracao, bool producao)
    {
        var refDev = Limpo(configuracao[AmbienteProducao.ChaveRefDev]);
        var refProducao = Limpo(configuracao[AmbienteProducao.ChaveRefProducao]);

        if (producao)
        {
            var connectionProducao = Limpo(configuracao.GetConnectionString(AmbienteProducao.ConnectionStringProducao))
                ?? throw new TravaAmbienteException(
                    "Em Producao a API lê só ConnectionStrings:Producao (nunca a Default), e ela não está configurada. " +
                    "Defina a variável de ambiente ConnectionStrings__Producao.");

            ExigirBancoDeProducao(connectionProducao, refDev, refProducao);
            return connectionProducao;
        }

        var padrao = Limpo(configuracao.GetConnectionString(AmbienteProducao.ConnectionStringPadrao))
            ?? throw new InvalidOperationException(
                "Connection string 'Default' não configurada. Use 'dotnet user-secrets set \"ConnectionStrings:Default\" \"...\"' " +
                "ou a variável de ambiente ConnectionStrings__Default.");

        RecusarBancoDeProducao(padrao, refProducao, "ConnectionStrings:Default");
        return padrao;
    }

    /// <summary>Producao: exige o ref de dev configurado e recusa o projeto de dev, o Neon e (se informado) outro projeto que não o de produção.</summary>
    public static void ExigirBancoDeProducao(string connectionString, string? refDev, string? refProducao)
    {
        if (refDev is null)
        {
            throw new TravaAmbienteException(
                $"Em Producao configure {AmbienteProducao.ChaveRefDev} (variável Supabase__RefDev), para a API recusar o projeto de desenvolvimento.");
        }

        var banco = Analisar(connectionString, "ConnectionStrings:Producao");
        if ((banco.Host ?? string.Empty).Contains("neon.tech", StringComparison.OrdinalIgnoreCase))
        {
            throw new TravaAmbienteException(
                "ConnectionStrings:Producao aponta para o Neon (banco de testes, apagado a cada execução). Produção usa o Supabase de produção.");
        }

        var refConexao = RefSupabase(banco);
        if (refConexao is not null && string.Equals(refConexao, refDev, StringComparison.OrdinalIgnoreCase))
        {
            throw new TravaAmbienteException(
                "ConnectionStrings:Producao aponta para o projeto Supabase de DESENVOLVIMENTO. Produção usa só o projeto de produção.");
        }

        if (refProducao is not null && !string.Equals(refConexao, refProducao, StringComparison.OrdinalIgnoreCase))
        {
            throw new TravaAmbienteException(
                $"ConnectionStrings:Producao não é do projeto informado em {AmbienteProducao.ChaveRefProducao}. Confira os dois.");
        }
    }

    /// <summary>Fora de Producao (dev, testes), a conexão não pode ser o projeto de produção, quando o ref dele é conhecido.</summary>
    public static void RecusarBancoDeProducao(string connectionString, string? refProducao, string origem)
    {
        if (refProducao is null || TentarAnalisar(connectionString) is not { } banco)
        {
            return; // sem ref para comparar, ou não é key-value do Npgsql (o próprio Npgsql recusa ao conectar).
        }

        if (string.Equals(RefSupabase(banco), refProducao, StringComparison.OrdinalIgnoreCase))
        {
            throw new TravaAmbienteException(
                $"{origem} aponta para o projeto de PRODUÇÃO (dados reais). Fora do perfil Producao a API não o abre.");
        }
    }

    /// <summary>
    /// Ref do projeto Supabase: o sufixo do usuário no pooler (postgres.&lt;ref&gt; em *.pooler.supabase.com) ou o meio do
    /// servidor na conexão direta (db.&lt;ref&gt;.supabase.co). null quando não é Supabase.
    /// </summary>
    public static string? RefSupabase(NpgsqlConnectionStringBuilder banco)
    {
        var host = (banco.Host ?? string.Empty).Trim().ToLowerInvariant();
        var usuario = (banco.Username ?? string.Empty).Trim();

        if (host.EndsWith(".supabase.com", StringComparison.Ordinal))
        {
            var ponto = usuario.IndexOf('.');
            return ponto > 0 && ponto < usuario.Length - 1 ? usuario[(ponto + 1)..].ToLowerInvariant() : null;
        }

        const string prefixo = "db.";
        const string sufixo = ".supabase.co";
        if (host.StartsWith(prefixo, StringComparison.Ordinal) && host.EndsWith(sufixo, StringComparison.Ordinal)
            && host.Length > prefixo.Length + sufixo.Length)
        {
            return host[prefixo.Length..^sufixo.Length];
        }

        return null;
    }

    private static NpgsqlConnectionStringBuilder Analisar(string connectionString, string origem) =>
        TentarAnalisar(connectionString) ?? throw new TravaAmbienteException(
            $"{origem} não é uma connection string válida do Npgsql. Use o formato " +
            "\"Host=...;Port=5432;Database=postgres;Username=...;Password=...;SSL Mode=Require\" (não a URL postgresql://).");

    private static NpgsqlConnectionStringBuilder? TentarAnalisar(string connectionString)
    {
        try
        {
            return new NpgsqlConnectionStringBuilder(connectionString);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return null;
        }
    }

    private static string? Limpo(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
