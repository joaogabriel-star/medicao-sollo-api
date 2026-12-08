using Microsoft.AspNetCore.HttpOverrides;

namespace MedicaoSollo.Api.Seguranca;

/// <summary>
/// Atrás do proxy da Railway (D31): o IP do usuário (LogAcesso e limite de login por IP) e o esquema https vêm de
/// X-Forwarded-For e X-Forwarded-Proto. Liga em Producao, ou com <c>ForwardedHeaders:Habilitar=true</c> (testes).
/// Confia só no último salto (ForwardLimit 1): o valor que o proxy da Railway acrescentou, não o que o cliente mandou.
/// A lista de proxies conhecidos é limpa porque o IP interno da Railway muda; quem chega na API é sempre o proxy.
/// </summary>
public static class Proxy
{
    public const string ChaveHabilitar = "ForwardedHeaders:Habilitar";

    public static IServiceCollection AddProxyReverso(this IServiceCollection services, bool producao)
    {
        // Lido na primeira requisição (não no registro), para os testes poderem ligar pela configuração.
        services.AddOptions<ForwardedHeadersOptions>().Configure<IConfiguration>((o, configuracao) =>
        {
            if (!producao && !configuracao.GetValue<bool>(ChaveHabilitar))
            {
                o.ForwardedHeaders = ForwardedHeaders.None;
                return;
            }

            o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            o.ForwardLimit = 1;
            o.KnownIPNetworks.Clear();
            o.KnownProxies.Clear();
        });

        return services;
    }
}
