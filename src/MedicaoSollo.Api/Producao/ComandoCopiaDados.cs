using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Copia;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace MedicaoSollo.Api.Producao;

/// <summary>
/// Cópia de segurança do banco de produção sem pg_dump (10/12): rodados da máquina do responsável, no perfil Producao,
/// com o mesmo cofre do seed (<see cref="CopiaDados"/> faz o trabalho).
/// <list type="bullet">
/// <item><c>-- exportar-dados &lt;pasta&gt;</c>: grava uma subpasta nova com um CSV por tabela e o resumo.json.</item>
/// <item><c>-- importar-dados &lt;pasta-da-copia&gt;</c>: só num banco NOVO (sem marcador), migra até a versão da cópia
/// e carrega; pede para digitar IMPORTAR antes de gravar.</item>
/// </list>
/// A pasta precisa ficar fora do Git e do OneDrive (dados reais). A tela mostra só nomes de tabelas e contagens.
/// </summary>
public static class ComandoCopiaDados
{
    public const string NomeExportar = "exportar-dados";
    public const string NomeImportar = "importar-dados";
    public const string Confirmacao = "IMPORTAR";
    private const string Schema = "public";

    /// <summary>O argumento logo depois de <paramref name="nome"/>, se houver.</summary>
    public static string? ArgumentoDepois(IReadOnlyList<string> args, string nome)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], nome, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    public static async Task<bool> ExportarAsync(IServiceProvider services, string? pastaBase, bool producao, CancellationToken ct = default)
    {
        if (!producao)
        {
            Console.Error.WriteLine("Rode no perfil Producao (--launch-profile Producao): a cópia é do banco de produção.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(pastaBase))
        {
            Console.Error.WriteLine($"Informe a pasta: -- {NomeExportar} <pasta fora do Git e do OneDrive>");
            return false;
        }

        try
        {
            TravasProducao.ExigirCaminhoSeguro(pastaBase, TravasProducao.PastasOneDriveDaMaquina(), "a pasta da cópia");
            await TravasMarcador.VerificarAoSubirAsync(services, producao: true, ct);

            await using var escopo = services.CreateAsyncScope();
            var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
            var agora = escopo.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            var pasta = Path.Combine(pastaBase, $"producao-{agora:yyyyMMdd-HHmmss}Z");

            await using var conexao = new NpgsqlConnection(db.Database.GetConnectionString());
            await conexao.OpenAsync(ct);
            Console.WriteLine("Exportando os dados de produção...");
            var resumo = await CopiaDados.ExportarAsync(conexao, Schema, pasta, agora, ct);

            foreach (var t in resumo.Tabelas)
            {
                Console.WriteLine($"  {t.Nome}: {t.Linhas} linha(s)");
            }

            Console.WriteLine($"Cópia concluída: {resumo.Tabelas.Count} tabela(s), {resumo.Tabelas.Sum(t => t.Linhas)} linha(s), " +
                              $"migration {resumo.UltimaMigration}.");
            Console.WriteLine($"Pasta: {pasta}");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NpgsqlException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"{ex.Message} A cópia não foi concluída.");
            return false;
        }
    }

    public static async Task<bool> ImportarAsync(IServiceProvider services, string? pasta, bool producao, CancellationToken ct = default)
    {
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Rode num terminal interativo: a importação pede confirmação.");
            return false;
        }

        if (!producao)
        {
            Console.Error.WriteLine("Rode no perfil Producao (--launch-profile Producao): a cópia tem dados reais e só volta para produção.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(pasta) || !Directory.Exists(pasta))
        {
            Console.Error.WriteLine($"Informe a pasta de uma cópia existente: -- {NomeImportar} <pasta da cópia>");
            return false;
        }

        try
        {
            TravasProducao.ExigirCaminhoSeguro(pasta, TravasProducao.PastasOneDriveDaMaquina(), "a pasta da cópia");
            var resumo = CopiaDados.LerResumo(pasta);
            if (resumo.Ambiente != AmbienteProducao.MarcadorProducao)
            {
                throw new TravaAmbienteException("A cópia não veio de um banco marcado 'producao'. Nada foi gravado.");
            }

            await using var escopo = services.CreateAsyncScope();
            var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
            ExigirDestinoNovo(
                await TravasMarcador.LerAsync(db, ct),
                db.Database.GetMigrations().ToList(),
                (await db.Database.GetAppliedMigrationsAsync(ct)).ToList(),
                resumo.UltimaMigration);

            Console.WriteLine($"Cópia de {resumo.ExportadoEm:dd/MM/yyyy HH:mm} (UTC): {resumo.Tabelas.Count} tabela(s), " +
                              $"{resumo.Tabelas.Sum(t => t.Linhas)} linha(s), migration {resumo.UltimaMigration}.");
            Console.Write($"O banco de destino (ConnectionStrings:Producao do cofre) vai receber estes dados. Digite {Confirmacao} para seguir: ");
            if (!string.Equals(Console.ReadLine()?.Trim(), Confirmacao, StringComparison.Ordinal))
            {
                Console.Error.WriteLine("Cancelado. Nada foi gravado.");
                return false;
            }

            await db.GetService<IMigrator>().MigrateAsync(resumo.UltimaMigration, cancellationToken: ct);

            await using var conexao = new NpgsqlConnection(db.Database.GetConnectionString());
            await conexao.OpenAsync(ct);
            await CopiaDados.ImportarAsync(conexao, Schema, pasta, ct);

            Console.WriteLine("Importação concluída. Rode o seed de produção para aplicar as migrations mais novas, se houver.");
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or NpgsqlException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
            return false;
        }
    }

    /// <summary>
    /// O destino precisa ser um banco NOVO: sem marcador de ambiente e sem migration depois da versão da cópia (migrar
    /// "até" ela num banco mais novo desfaria migrations). A versão da cópia precisa existir neste código.
    /// </summary>
    public static void ExigirDestinoNovo(string? marcador, IReadOnlyList<string> conhecidas, IReadOnlyList<string> aplicadas, string versaoCopia)
    {
        if (marcador is not null)
        {
            throw new TravaAmbienteException(
                $"O banco de destino já tem o marcador '{marcador}': a importação só grava num banco NOVO e vazio. Nada foi gravado.");
        }

        if (!conhecidas.Contains(versaoCopia, StringComparer.Ordinal))
        {
            throw new TravaAmbienteException($"A cópia está na migration {versaoCopia}, que este código não conhece. Nada foi gravado.");
        }

        if (aplicadas.Any(m => string.CompareOrdinal(m, versaoCopia) > 0))
        {
            throw new TravaAmbienteException(
                $"O banco de destino já tem migrations mais novas que a cópia ({versaoCopia}). Nada foi gravado.");
        }
    }
}
