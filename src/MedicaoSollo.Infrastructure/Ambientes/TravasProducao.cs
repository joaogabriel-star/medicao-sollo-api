using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MedicaoSollo.Infrastructure.Ambientes;

/// <summary>Travas de Producao além do banco (D31): usuários de teste, CORS, chaves e pastas.</summary>
public static class TravasProducao
{
    public const string DominioTeste = "@teste.local";

    /// <summary>Nenhum usuário <c>@teste.local</c> (senha padrão conhecida) num banco de produção.</summary>
    public static async Task ExigirSemUsuariosDeTesteAsync(MedicaoSolloDbContext db, CancellationToken ct = default)
    {
        var quantidade = await db.Usuarios.CountAsync(u => u.Email.EndsWith(DominioTeste), ct);
        if (quantidade > 0)
        {
            throw new TravaAmbienteException(
                $"Há {quantidade} usuário(s) {DominioTeste} neste banco. Em Producao não pode haver usuário do seed de desenvolvimento.");
        }
    }

    /// <summary>
    /// Origens do CORS (<c>Cors:Origins</c>, separadas por vírgula). Em Producao: obrigatórias, só https, sem "*" e sem
    /// caminho (só esquema, servidor e porta, como o navegador manda no Origin). Fora dela, o padrão é o Vite local.
    /// </summary>
    public static IReadOnlyList<string> OrigensCors(IConfiguration configuracao, bool producao)
    {
        var origens = (configuracao["Cors:Origins"] ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        if (!producao)
        {
            return origens.Count > 0 ? origens : new List<string> { "http://localhost:5173" };
        }

        if (origens.Count == 0)
        {
            throw new TravaAmbienteException("Em Producao defina Cors__Origins com a URL do front (ex.: https://medicao-sollo.vercel.app).");
        }

        var invalidas = origens.Where(o => !OrigemHttpsValida(o)).ToList();
        if (invalidas.Count > 0)
        {
            throw new TravaAmbienteException(
                $"Em Producao Cors__Origins aceita só origens https sem caminho e sem \"*\". Recusadas: {string.Join(", ", invalidas)}.");
        }

        return origens;
    }

    /// <summary>Em Producao, Jwt:Chave e Armazenamento:ChaveUrl são obrigatórias (o tamanho é validado nas opções) e diferentes entre si.</summary>
    public static void ExigirChavesProprias(string? chaveJwt, string? chaveUrl)
    {
        if (string.IsNullOrWhiteSpace(chaveJwt) || string.IsNullOrWhiteSpace(chaveUrl))
        {
            throw new TravaAmbienteException("Em Producao defina Jwt__Chave e Armazenamento__ChaveUrl, geradas só para produção.");
        }

        if (string.Equals(chaveJwt, chaveUrl, StringComparison.Ordinal))
        {
            throw new TravaAmbienteException("Jwt__Chave e Armazenamento__ChaveUrl precisam ser chaves diferentes.");
        }
    }

    /// <summary>Variáveis que o OneDrive cria no Windows (pessoal e corporativo).</summary>
    public static IReadOnlyList<string> PastasOneDriveDaMaquina() =>
        new[] { "OneDrive", "OneDriveCommercial", "OneDriveConsumer" }
            .Select(nome => Environment.GetEnvironmentVariable(nome))
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p!)
            .ToList();

    /// <summary>
    /// Caminho absoluto, fora de qualquer repositório git (nenhuma pasta acima tem ".git") e fora do OneDrive (nem dentro
    /// das pastas do OneDrive da máquina, nem com uma pasta cujo nome comece por "OneDrive"). Vale para a pasta dos
    /// arquivos (volume da Railway) e para o arquivo local de usuários do seed.
    /// </summary>
    public static void ExigirCaminhoSeguro(string? caminho, IEnumerable<string> pastasOneDrive, string nome)
    {
        if (string.IsNullOrWhiteSpace(caminho))
        {
            throw new TravaAmbienteException($"Em Producao {nome} é obrigatório.");
        }

        if (!Path.IsPathFullyQualified(caminho))
        {
            throw new TravaAmbienteException($"Em Producao {nome} precisa ser um caminho completo (ex.: /data/arquivos na Railway).");
        }

        var completo = Normalizar(caminho);

        var dentroDoOneDrive =
            pastasOneDrive.Select(Normalizar).Any(od => Dentro(completo, od)) ||
            completo.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(parte => parte.StartsWith("OneDrive", StringComparison.OrdinalIgnoreCase));
        if (dentroDoOneDrive)
        {
            throw new TravaAmbienteException($"{nome} está dentro do OneDrive. Dados de produção não podem ser sincronizados.");
        }

        for (var atual = new DirectoryInfo(completo); atual is not null; atual = atual.Parent)
        {
            var git = Path.Combine(atual.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git))
            {
                throw new TravaAmbienteException($"{nome} está dentro de um repositório git. Use um caminho fora do repositório.");
            }
        }
    }

    private static bool OrigemHttpsValida(string origem) =>
        origem != "*" &&
        Uri.TryCreate(origem, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.AbsolutePath == "/" && !origem.EndsWith('/') &&
        string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        !uri.Host.Contains('*');

    private static string Normalizar(string pasta) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(pasta));

    private static bool Dentro(string pasta, string base_) =>
        string.Equals(pasta, base_, StringComparison.OrdinalIgnoreCase) ||
        pasta.StartsWith(base_ + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}
