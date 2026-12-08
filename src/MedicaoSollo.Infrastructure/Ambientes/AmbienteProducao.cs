using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace MedicaoSollo.Infrastructure.Ambientes;

/// <summary>
/// Produção (D31): API na Railway, banco num projeto Supabase de produção, front na Vercel.
/// O perfil é escolhido por <c>ASPNETCORE_ENVIRONMENT=Producao</c>. A API servindo lê a configuração só de variáveis
/// de ambiente (e do appsettings.json versionado, que não tem segredo). O comando <c>seed</c>, rodado da máquina do
/// responsável, também lê um cofre de user-secrets próprio (<see cref="UserSecretsIdProducao"/>).
/// As travas ficam em <see cref="TravasBanco"/>, <see cref="TravasMarcador"/> e <see cref="TravasProducao"/>.
/// </summary>
public static class AmbienteProducao
{
    public const string NomeAmbiente = "Producao";

    /// <summary>Em Producao a API lê SÓ esta connection string; nunca cai na Default.</summary>
    public const string ConnectionStringProducao = "Producao";

    public const string ConnectionStringPadrao = "Default";

    /// <summary>Ref do projeto Supabase de desenvolvimento (o "xxxx" de db.xxxx.supabase.co e de postgres.xxxx). Obrigatório em Producao.</summary>
    public const string ChaveRefDev = "Supabase:RefDev";

    /// <summary>Ref do projeto de produção. Opcional: em Producao, se informado, tem de bater; fora dela, é recusado.</summary>
    public const string ChaveRefProducao = "Supabase:RefProducao";

    /// <summary>Valores do marcador gravado no banco (tabela marcador_ambiente).</summary>
    public const string MarcadorProducao = "producao";

    public const string MarcadorDev = "dev";

    /// <summary>Cofre de user-secrets do seed de produção (connection string e caminho do arquivo de usuários).</summary>
    public const string UserSecretsIdProducao = "medicao-sollo-api-producao";

    public static bool EhProducao(string? nomeAmbiente) =>
        string.Equals(nomeAmbiente, NomeAmbiente, StringComparison.OrdinalIgnoreCase);

    public static string Marcador(bool producao) => producao ? MarcadorProducao : MarcadorDev;

    /// <summary>Adiciona o cofre do seed de produção onde o Development poria os user-secrets dele.</summary>
    public static void AdicionarSegredosDoSeed(IConfigurationBuilder configuracao) =>
        InserirAntesDasVariaveisDeAmbiente(
            configuracao, new ConfigurationBuilder().AddUserSecrets(UserSecretsIdProducao, reloadOnChange: false).Sources.Single());

    /// <summary>
    /// Põe a fonte depois do appsettings e ANTES das variáveis de ambiente (sem prefixo) e da linha de comando,
    /// para que uma variável ou um argumento continuem valendo mais que o segredo, como no Development.
    /// </summary>
    public static void InserirAntesDasVariaveisDeAmbiente(IConfigurationBuilder configuracao, IConfigurationSource fonte)
    {
        var fontes = configuracao.Sources;
        for (var i = fontes.Count - 1; i >= 0; i--)
        {
            if (fontes[i] is EnvironmentVariablesConfigurationSource { Prefix: null or "" })
            {
                fontes.Insert(i, fonte);
                return;
            }
        }

        fontes.Add(fonte);
    }
}

/// <summary>Uma trava de ambiente recusou seguir. A mensagem diz o que conferir; nunca traz senha.</summary>
public sealed class TravaAmbienteException(string mensagem) : InvalidOperationException(mensagem);
