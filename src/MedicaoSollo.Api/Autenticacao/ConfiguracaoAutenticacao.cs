using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MedicaoSollo.Api.Autenticacao;

public static class ConfiguracaoAutenticacao
{
    public static IServiceCollection AddAutenticacaoJwt(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<OpcoesJwt>()
            .Bind(configuration.GetSection(OpcoesJwt.Secao))
            .Validate(
                o => Encoding.UTF8.GetByteCount(o.Chave ?? string.Empty) >= OpcoesJwt.TamanhoMinimoChaveBytes,
                $"Jwt:Chave precisa ter ao menos {OpcoesJwt.TamanhoMinimoChaveBytes} bytes. " +
                "Configure com 'dotnet user-secrets set \"Jwt:Chave\" \"...\"' ou a variável Jwt__Chave.")
            .Validate(o => o.ExpiracaoMinutos > 0, "Jwt:ExpiracaoMinutos deve ser maior que zero.")
            .ValidateOnStart();

        services.AddSingleton<ServicoToken>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        // Configurado de forma "preguiçosa" (lendo IOptions), para os testes poderem trocar a chave.
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<OpcoesJwt>>((bearer, opcoesJwt) =>
            {
                var jwt = opcoesJwt.Value;

                // Mantém os nomes das claims como estão no token ("sub", "perfil"...).
                bearer.MapInboundClaims = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Emissor,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audiencia,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = ServicoToken.CriarChave(jwt.Chave),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = ClaimsJwt.Nome,
                    // Permite usar RequireRole(...) com o perfil.
                    RoleClaimType = ClaimsJwt.Perfil,
                };
            });

        return services;
    }
}
