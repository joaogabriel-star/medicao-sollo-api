using System.Text.Json.Serialization;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Erros;
using MedicaoSollo.Api.OpenApi;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Infrastructure;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ---- Serviços ----
builder.Services.AddInfraestrutura(); // DbContext, PasswordHasher, seed e TimeProvider

// Erros sempre em application/problem+json (RFC 7807).
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ManipuladorExcecoes>();

// JSON: camelCase (padrão web) e enums como string em PascalCase ("EmSaneamento").
// Exceção: AcaoCompetencia usa o código do contrato ("iniciar-conferencia"). O conversor específico
// precisa vir ANTES do JsonStringEnumConverter, porque vale o primeiro que aceitar o tipo.
builder.Services
    .AddControllers(o => o.Filters.Add<FiltroAuditoria>())
    .AddJsonOptions(o => ConfigurarEnums(o.JsonSerializerOptions));
// O gerador de OpenAPI lê estas opções; sem elas o documento mostraria enums como números.
builder.Services.ConfigureHttpJsonOptions(o => ConfigurarEnums(o.SerializerOptions));

builder.Services.AddAutenticacaoJwt(builder.Configuration);
builder.Services.AddPoliticasAutorizacao();

// URLs temporárias de download com a pasta local (docs/02 seção 3.5). O armazenamento vem do AddInfraestrutura.
builder.Services.AddSingleton<AssinadorUrlDownload>();

// CORS: origens separadas por vírgula em Cors__Origins (padrão: front do Vite).
var origensCors = (builder.Configuration["Cors:Origins"] ?? "http://localhost:5173")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(origensCors)
    .AllowAnyHeader()
    .AllowAnyMethod()));

builder.Services.AddOpenApi(o => o.AddDocumentTransformer<TransformadorSegurancaBearer>());

var app = builder.Build();

// ---- Modo "seed": aplica migrations, roda o seed e sai ----
// Uso: dotnet run --project src/MedicaoSollo.Api -- seed
if (args.Contains("seed", StringComparer.OrdinalIgnoreCase))
{
    await InicializacaoBanco.AplicarMigrationsESeedAsync(app.Services, app.Configuration["SEED_DEFAULT_PASSWORD"]);
    app.Logger.LogInformation("Migrations aplicadas e seed executado.");
    return;
}

// ---- Pipeline HTTP ----
app.UseExceptionHandler();
// Converte respostas de erro sem corpo (ex.: 401 e 403 do JWT, 404 de rota) em ProblemDetails.
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // /openapi/v1.json
    app.MapScalarApiReference(o => o.WithTitle("Medição Sollo API")); // /scalar
}

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

// Permite que os testes de integração usem WebApplicationFactory<Program>.
public partial class Program
{
    /// <summary>Enums como string; AcaoCompetencia e AcaoContrato no formato kebab-case do contrato.</summary>
    public static void ConfigurarEnums(System.Text.Json.JsonSerializerOptions opcoes)
    {
        opcoes.Converters.Add(new AcaoCompetenciaJsonConverter());
        opcoes.Converters.Add(new MedicaoSollo.Domain.Contratos.AcaoContratoJsonConverter());
        opcoes.Converters.Add(new JsonStringEnumConverter());
    }
}
