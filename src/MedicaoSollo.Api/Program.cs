using System.Text.Json.Serialization;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.ComandosLocais;
using MedicaoSollo.Api.Erros;
using MedicaoSollo.Api.OpenApi;
using MedicaoSollo.Api.Producao;
using MedicaoSollo.Api.Seguranca;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Infrastructure;
using MedicaoSollo.Infrastructure.Ambientes;
using Scalar.AspNetCore;

// ---- Modo "juntar-pdf" (Q31): só junta PDFs locais, sem banco nem segredos; por isso vem antes de tudo ----
// dotnet run --project src/MedicaoSollo.Api -- juntar-pdf <saida.pdf> <entrada1.pdf> <entrada2.pdf> [...]
if (args.Contains(ComandoJuntarPdf.Nome, StringComparer.OrdinalIgnoreCase))
{
    Environment.ExitCode = ComandoJuntarPdf.Executar(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);

// ---- Perfil Producao (D31): Railway + Supabase de produção ----
// Servindo: configuração só por variáveis de ambiente (fora do Development o ASP.NET não lê user-secrets).
// Comandos locais "seed" e "redefinir-senha" (máquina do responsável): também o cofre de user-secrets do seed
// (id medicao-sollo-api-producao). Eles não servem HTTP, então dispensam as travas de CORS, chaves e pasta.
var producao = AmbienteProducao.EhProducao(builder.Environment.EnvironmentName);
var comandoSeed = args.Contains("seed", StringComparer.OrdinalIgnoreCase);
var comandoRedefinirSenha = args.Contains(ComandoRedefinirSenha.Nome, StringComparer.OrdinalIgnoreCase);
var comandoExportar = args.Contains(ComandoCopiaDados.NomeExportar, StringComparer.OrdinalIgnoreCase);
var comandoImportar = args.Contains(ComandoCopiaDados.NomeImportar, StringComparer.OrdinalIgnoreCase);
var comandoVerificarPonto = args.Contains(ComandoVerificarPonto.Nome, StringComparer.OrdinalIgnoreCase);
var comandoVerificarConferencia = args.Contains(ComandoVerificarConferencia.Nome, StringComparer.OrdinalIgnoreCase);
var comandoCompararMedicao = args.Contains(ComandoCompararMedicao.Nome, StringComparer.OrdinalIgnoreCase);
var comandoLocal = comandoSeed || comandoRedefinirSenha || comandoExportar || comandoImportar || comandoVerificarPonto
    || comandoVerificarConferencia || comandoCompararMedicao;
if (producao && comandoLocal)
{
    AmbienteProducao.AdicionarSegredosDoSeed(builder.Configuration);
}
else if (producao)
{
    TravasProducao.ExigirChavesProprias(builder.Configuration["Jwt:Chave"], builder.Configuration["Armazenamento:ChaveUrl"]);
    TravasProducao.ExigirCaminhoSeguro(
        builder.Configuration["Armazenamento:Pasta"], TravasProducao.PastasOneDriveDaMaquina(), "Armazenamento__Pasta");
}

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

// Segurança mínima para a internet (D31): proxy da Railway, limite de login, /health.
builder.Services.AddProxyReverso(producao);
builder.Services.AddLimiteLogin();
builder.Services.AddHealthChecks().AddCheck<ChecagemSaude>("banco-e-pasta");

// CORS: origens separadas por vírgula em Cors__Origins. Em Producao, obrigatórias e só https (padrão fora dela: Vite local).
var origensCors = producao && comandoLocal
    ? new List<string>()
    : TravasProducao.OrigensCors(builder.Configuration, producao);
// D33: também o link fixo do preview de cada branch do front (OrigemPreviewVercel, padrão exato).
var origensPermitidas = new HashSet<string>(origensCors, StringComparer.OrdinalIgnoreCase);
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .SetIsOriginAllowed(origem => origensPermitidas.Contains(origem) || OrigemPreviewVercel.Aceita(origem))
    .AllowAnyHeader()
    .AllowAnyMethod()
    // docs/04 4-B (14/12): o front lê o nome do arquivo dos downloads (pacote do dia 28) no navegador.
    .WithExposedHeaders("Content-Disposition")));

builder.Services.AddOpenApi(o => o.AddDocumentTransformer<TransformadorSegurancaBearer>());

var app = builder.Build();

// ---- Modo "seed": aplica migrations, roda o seed e sai ----
// Dev: dotnet run --project src/MedicaoSollo.Api -- seed
// Producao: dotnet run --project src/MedicaoSollo.Api --launch-profile Producao -- seed (usuários do arquivo local)
if (comandoSeed)
{
    if (producao)
    {
        Environment.ExitCode = await ComandoSeedProducao.ExecutarAsync(app.Services, app.Configuration) ? 0 : 1;
        return;
    }

    await InicializacaoBanco.AplicarMigrationsESeedAsync(app.Services, app.Configuration["SEED_DEFAULT_PASSWORD"]);
    app.Logger.LogInformation("Migrations aplicadas e seed executado (ambiente dev).");
    return;
}

// ---- Modo "redefinir-senha": troca a senha de um usuário (sem eco, auditada) e sai ----
// Producao: dotnet run --project src/MedicaoSollo.Api --launch-profile Producao -- redefinir-senha <email>
if (comandoRedefinirSenha)
{
    var email = ComandoRedefinirSenha.EmailDosArgumentos(args);
    Environment.ExitCode = await ComandoRedefinirSenha.ExecutarAsync(app.Services, email, producao) ? 0 : 1;
    return;
}

// ---- Modos "exportar-dados" e "importar-dados": cópia de segurança do banco de produção sem pg_dump (10/12) ----
// Producao: dotnet run --project src/MedicaoSollo.Api --launch-profile Producao -- exportar-dados C:\Piloto\backup
if (comandoExportar)
{
    var pasta = ComandoCopiaDados.ArgumentoDepois(args, ComandoCopiaDados.NomeExportar);
    Environment.ExitCode = await ComandoCopiaDados.ExportarAsync(app.Services, pasta, producao) ? 0 : 1;
    return;
}

if (comandoImportar)
{
    var pasta = ComandoCopiaDados.ArgumentoDepois(args, ComandoCopiaDados.NomeImportar);
    Environment.ExitCode = await ComandoCopiaDados.ImportarAsync(app.Services, pasta, producao) ? 0 : 1;
    return;
}

// ---- Modo "verificar-ponto" (4-D bis, passo 3): conferência do Excel do ponto, só leitura, só contagens ----
// Dev: dotnet run --project src/MedicaoSollo.Api -- verificar-ponto <arquivo.xlsx> [AAAA-MM] [--traducoes-padrao]
// Producao (só leitura): dotnet run --project src/MedicaoSollo.Api --launch-profile Producao -- verificar-ponto <arquivo.xlsx>
if (comandoVerificarPonto)
{
    Environment.ExitCode = await ComandoVerificarPonto.ExecutarAsync(app.Services, args, Console.Out, Console.Error);
    return;
}

// ---- Modo "verificar-conferencia" (4-E, M3-b, passo 4): conferência do mês, só leitura, só contagens ----
// Producao (só leitura): dotnet run --project src/MedicaoSollo.Api --launch-profile Producao -- verificar-conferencia AAAA-MM
if (comandoVerificarConferencia)
{
    Environment.ExitCode = await ComandoVerificarConferencia.ExecutarAsync(app.Services, args, Console.Out, Console.Error);
    return;
}

// ---- Modo "comparar-medicao" (4-F, M4, passo 3): medição gerada × planilha da Sollo, só leitura, só contagens ----
// Producao (só leitura): dotnet run --project src/MedicaoSollo.Api --launch-profile Producao -- comparar-medicao AAAA-MM <arquivo.xlsx>
if (comandoCompararMedicao)
{
    Environment.ExitCode = await ComandoCompararMedicao.ExecutarAsync(app.Services, args, Console.Out, Console.Error);
    return;
}

// ---- Travas ao subir: marcador do banco ("producao" só em Producao, nunca fora dela) e, em Producao, nenhum @teste.local ----
await TravasMarcador.VerificarAoSubirAsync(app.Services, producao);

// ---- Trava ao subir em Producao: nenhuma migration pendente (a API não migra; quem migra é o seed, depois da cópia) ----
if (producao)
{
    await TravaMigrations.ExigirSemPendentesAsync(app.Services);
}

// ---- Pipeline HTTP ----
app.UseForwardedHeaders(); // antes de tudo que lê o IP ou o esquema (no-op fora de Producao, salvo configuração)
app.UseExceptionHandler();
// Converte respostas de erro sem corpo (ex.: 401 e 403 do JWT, 404 de rota, 429 do limite) em ProblemDetails.
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi(); // /openapi/v1.json
    app.MapScalarApiReference(o => o.WithTitle("Medição Sollo API")); // /scalar
}

app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseTravaTrocaSenha(); // D35: com deveTrocarSenha, só /auth/me e /auth/trocar-senha (403 TROCA_SENHA_OBRIGATORIA)
app.MapHealthChecks(ChecagemSaude.Rota).AllowAnonymous();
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
