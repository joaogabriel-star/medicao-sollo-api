using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace MedicaoSollo.Api.OpenApi;

/// <summary>
/// Declara o esquema "Bearer" no documento OpenAPI, para que o Scalar ofereça
/// um campo de token e envie o cabeçalho Authorization nas chamadas.
/// </summary>
internal sealed class TransformadorSegurancaBearer : IOpenApiDocumentTransformer
{
    private const string Esquema = "Bearer";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Info.Title = "Medição Sollo API";
        document.Info.Description = "Contrato da API em docs/02-api-e-telas.md. Faça POST /api/v1/auth/login e use o token no botão de autenticação.";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[Esquema] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Description = "Token JWT devolvido por POST /api/v1/auth/login.",
        };

        document.Security ??= new List<OpenApiSecurityRequirement>();
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(Esquema, document)] = new List<string>(),
        });

        return Task.CompletedTask;
    }
}
