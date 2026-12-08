using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Infrastructure;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Usa o banco dedicado de testes (variável TESTS_DB): apaga e recria o schema "public", aplica a migration
/// e o seed, e expõe a API em memória. Recusa rodar se TESTS_DB for o banco de desenvolvimento.
/// Sem TESTS_DB a fixture não faz nada e os testes ([FactSkipSemBanco]) aparecem como ignorados.
/// Compartilhado por todas as classes da coleção "Api" (que rodam em sequência).
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string SenhaSeed = "Senha-de-teste-123";
    public const string ChaveJwt = "chave-jwt-somente-para-testes-0123456789-abcdef";
    public const string ChaveUrl = "chave-url-somente-para-testes-0123456789-abcdef";

    public static readonly JsonSerializerOptions Json = CriarOpcoesJson();

    /// <summary>Pasta de armazenamento desta execução, em %TEMP%. Apagada no fim.</summary>
    public string PastaArmazenamento { get; } =
        Path.Combine(Path.GetTempPath(), "medicao-sollo-testes", Guid.NewGuid().ToString("N"));

    private FabricaApi? _fabrica;

    public WebApplicationFactory<Program> Fabrica => _fabrica ?? throw new InvalidOperationException(
        $"Fixture não inicializada: a variável {BancoDeTestes.VariavelAmbiente} não está definida.");

    public async Task InitializeAsync()
    {
        if (BancoDeTestes.ConnectionString is not { } connectionString)
        {
            return; // sem TESTS_DB: os testes estão marcados como ignorados e não usam a fixture.
        }

        BancoDeTestes.ExigirDiferenteDoDesenvolvimento(connectionString);
        await BancoDeTestes.RecriarSchemaPublicAsync(connectionString);

        _fabrica = new FabricaApi(connectionString, PastaArmazenamento);
        await InicializacaoBanco.AplicarMigrationsESeedAsync(_fabrica.Services, SenhaSeed);
    }

    public async Task DisposeAsync()
    {
        if (_fabrica is not null)
        {
            await _fabrica.DisposeAsync();
        }

        if (Directory.Exists(PastaArmazenamento))
        {
            Directory.Delete(PastaArmazenamento, recursive: true);
        }
    }

    public HttpClient CriarCliente() => Fabrica.CreateClient();

    public async Task<HttpClient> CriarClienteAutenticadoAsync(string email)
    {
        var cliente = CriarCliente();
        var resposta = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email, senha = SenhaSeed });
        resposta.EnsureSuccessStatusCode();
        var login = await resposta.Content.ReadFromJsonAsync<LoginResponse>(Json);
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        return cliente;
    }

    /// <summary>Executa algo com um DbContext num escopo próprio (para preparar ou conferir dados).</summary>
    public async Task<T> NoBancoAsync<T>(Func<MedicaoSolloDbContext, Task<T>> acao)
    {
        await using var escopo = Fabrica.Services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
        return await acao(db);
    }

    public async Task<Guid> ContratoSeedIdAsync()
    {
        using var cliente = await CriarClienteAutenticadoAsync("gestor@teste.local");
        var contratos = await cliente.GetFromJsonAsync<List<ContratoDto>>("/api/v1/contratos", Json);
        return contratos!.Single(c => c.Numero == "22/2025").Id;
    }

    /// <summary>
    /// Liga <c>solloOperaEnvio</c> no contrato do seed (pela API, como o Gestor) e devolve algo que o desliga no fim
    /// do teste: o padrão é desligado (Fase 1) e o banco é compartilhado pela coleção. Use com <c>await using</c>.
    /// </summary>
    public async Task<IAsyncDisposable> LigarSolloOperaEnvioAsync()
    {
        await DefinirSolloOperaEnvioAsync(true);
        return new Restauracao(() => DefinirSolloOperaEnvioAsync(false));
    }

    private async Task DefinirSolloOperaEnvioAsync(bool valor)
    {
        var contratoId = await ContratoSeedIdAsync();
        var url = $"/api/v1/contratos/{contratoId}/parametros";
        using var gestor = await CriarClienteAutenticadoAsync("gestor@teste.local");

        var atuais = await gestor.GetFromJsonAsync<ParametrosDto>(url, Json);
        var resposta = await gestor.PutAsJsonAsync(url, atuais! with { SolloOperaEnvio = valor }, Json);
        resposta.EnsureSuccessStatusCode();
    }

    private sealed class Restauracao(Func<Task> restaurar) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => new(restaurar());
    }

    private static JsonSerializerOptions CriarOpcoesJson()
    {
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Program.ConfigurarEnums(opcoes); // as mesmas regras de enum da API, inclusive AcaoCompetencia
        return opcoes;
    }

    private sealed class FabricaApi(string connectionString, string pastaArmazenamento) : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
            // Adicionado por último: tem precedência sobre user-secrets e variáveis de ambiente da máquina.
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = connectionString,
                ["Jwt:Chave"] = ChaveJwt,
                ["SEED_DEFAULT_PASSWORD"] = SenhaSeed,
                ["Armazenamento:Pasta"] = pastaArmazenamento,
                ["Armazenamento:ChaveUrl"] = ChaveUrl,
                // Os testes fazem muitos logins com o mesmo e-mail; o limite real é testado em SegurancaApiTests.
                ["LimiteLogin:PorIp"] = "100000",
                ["LimiteLogin:PorEmail"] = "100000",
            }));
        }
    }
}

[CollectionDefinition(Nome)]
public sealed class ColecaoApi : ICollectionFixture<ApiFixture>
{
    public const string Nome = "Api";
}
