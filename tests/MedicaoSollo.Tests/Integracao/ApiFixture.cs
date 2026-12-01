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
using Testcontainers.PostgreSql;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// Sobe um Postgres 17 descartável (Docker), aplica a migration e o seed, e expõe a API em memória.
/// Compartilhado por todas as classes da coleção "Api" (que rodam em sequência).
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string SenhaSeed = "Senha-de-teste-123";
    public const string ChaveJwt = "chave-jwt-somente-para-testes-0123456789-abcdef";

    public static readonly JsonSerializerOptions Json = CriarOpcoesJson();

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:17")
        .Build();

    private FabricaApi? _fabrica;

    public WebApplicationFactory<Program> Fabrica => _fabrica ?? throw new InvalidOperationException("Fixture não inicializada.");

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        _fabrica = new FabricaApi(_postgres.GetConnectionString());
        await InicializacaoBanco.AplicarMigrationsESeedAsync(_fabrica.Services, SenhaSeed);
    }

    public async Task DisposeAsync()
    {
        if (_fabrica is not null)
        {
            await _fabrica.DisposeAsync();
        }

        await _postgres.DisposeAsync();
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

    private static JsonSerializerOptions CriarOpcoesJson()
    {
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Program.ConfigurarEnums(opcoes); // as mesmas regras de enum da API, inclusive AcaoCompetencia
        return opcoes;
    }

    private sealed class FabricaApi(string connectionString) : WebApplicationFactory<Program>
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
            }));
        }
    }
}

[CollectionDefinition(Nome)]
public sealed class ColecaoApi : ICollectionFixture<ApiFixture>
{
    public const string Nome = "Api";
}
