using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace MedicaoSollo.Api.Seguranca;

/// <summary>
/// Limites de tentativas de login (D31), por IP (rate limiter do ASP.NET, na rota) e por e-mail (no controller, depois
/// de ler o corpo). Toda tentativa conta, com ou sem sucesso. Janelas fixas; estourou → 429.
/// Configurável em "LimiteLogin" (os testes sobem os limites, porque fazem muitos logins com o mesmo e-mail).
/// </summary>
public sealed class OpcoesLimiteLogin
{
    public const string Secao = "LimiteLogin";

    public int PorIp { get; set; } = 10;
    public int JanelaIpSegundos { get; set; } = 60;
    public int PorEmail { get; set; } = 5;
    public int JanelaEmailSegundos { get; set; } = 900;
}

public static class LimiteLogin
{
    public const string PoliticaPorIp = "login-por-ip";

    public static IServiceCollection AddLimiteLogin(this IServiceCollection services)
    {
        services.AddOptions<OpcoesLimiteLogin>()
            .BindConfiguration(OpcoesLimiteLogin.Secao)
            .Validate(o => o is { PorIp: > 0, JanelaIpSegundos: > 0, PorEmail: > 0, JanelaEmailSegundos: > 0 },
                "LimiteLogin: limites e janelas precisam ser maiores que zero.")
            .ValidateOnStart();

        services.AddSingleton<LimitadorLoginPorEmail>();

        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // As opções são lidas na requisição (não no registro), para os testes poderem trocá-las.
            o.AddPolicy(PoliticaPorIp, contexto =>
            {
                var opcoes = contexto.RequestServices.GetRequiredService<IOptions<OpcoesLimiteLogin>>().Value;
                return RateLimitPartition.GetFixedWindowLimiter(
                    contexto.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = opcoes.PorIp,
                        Window = TimeSpan.FromSeconds(opcoes.JanelaIpSegundos),
                        QueueLimit = 0,
                    });
            });
        });

        return services;
    }
}

/// <summary>Limite por e-mail (normalizado). Um limitador de janela fixa por e-mail; os ociosos são descartados pelo próprio .NET.</summary>
public sealed class LimitadorLoginPorEmail : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limitador;

    public LimitadorLoginPorEmail(IOptions<OpcoesLimiteLogin> opcoes)
    {
        var valor = opcoes.Value;
        _limitador = PartitionedRateLimiter.Create<string, string>(email => RateLimitPartition.GetFixedWindowLimiter(
            email,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = valor.PorEmail,
                Window = TimeSpan.FromSeconds(valor.JanelaEmailSegundos),
                QueueLimit = 0,
            }));
    }

    /// <summary>true = pode tentar (e a tentativa já foi contada).</summary>
    public bool Permitir(string emailNormalizado)
    {
        using var permissao = _limitador.AttemptAcquire(emailNormalizado);
        return permissao.IsAcquired;
    }

    public void Dispose() => _limitador.Dispose();
}
