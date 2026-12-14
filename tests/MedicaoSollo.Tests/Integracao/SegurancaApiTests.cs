using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// D31, segurança mínima para a internet: /health anônimo, CORS só para a origem configurada, limite de login por e-mail
/// e por IP (429) e o IP real vindo do proxy (X-Forwarded-For). Os limites baixos e o proxy são ligados numa cópia da
/// API com configuração própria (a fixture sobe os limites para os outros testes).
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class SegurancaApiTests(ApiFixture fixture)
{
    private WebApplicationFactory<Program> ApiCom(params (string Chave, string Valor)[] valores) =>
        fixture.Fabrica.WithWebHostBuilder(b => b.ConfigureAppConfiguration((_, config) =>
            config.AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Chave, v.Valor)))));

    private static string EmailFicticio() => $"ninguem.{Guid.NewGuid():N}@exemplo.invalid";

    [FactSkipSemBanco]
    public async Task Health_e_anonimo_e_responde_Healthy()
    {
        using var cliente = fixture.CriarCliente();

        var resposta = await cliente.GetAsync("/health");

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await resposta.Content.ReadAsStringAsync()).ShouldBe("Healthy");
    }

    [FactSkipSemBanco]
    public async Task Cors_libera_so_a_origem_configurada()
    {
        using var cliente = fixture.CriarCliente();

        async Task<HttpResponseMessage> PreflightAsync(string origem)
        {
            var pedido = new HttpRequestMessage(HttpMethod.Options, "/api/v1/auth/login");
            pedido.Headers.Add("Origin", origem);
            pedido.Headers.Add("Access-Control-Request-Method", "POST");
            return await cliente.SendAsync(pedido);
        }

        // Nos testes vale o padrão de fora de produção (Vite local).
        (await PreflightAsync("http://localhost:5173")).Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(new[] { "http://localhost:5173" });
        (await PreflightAsync("https://outro-site.exemplo")).Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();

        // D33: o preview de branch do front passa; quase iguais, não.
        const string preview = "https://medicao-sollo-web-git-feat-3c-c-joaogabriel-stars-projects.vercel.app";
        (await PreflightAsync(preview)).Headers.GetValues("Access-Control-Allow-Origin").ShouldBe(new[] { preview });
        (await PreflightAsync("https://medicao-sollo-web-git-feat-3c-c-outra-equipe.vercel.app")).Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
        (await PreflightAsync(preview + ".exemplo")).Headers.Contains("Access-Control-Allow-Origin").ShouldBeFalse();
    }

    [FactSkipSemBanco]
    public async Task Cors_expoe_o_content_disposition_dos_downloads()
    {
        // docs/04 4-B (14/12): sem isso o navegador esconde o nome do arquivo do front.
        using var cliente = fixture.CriarCliente();
        var pedido = new HttpRequestMessage(HttpMethod.Get, "/health");
        pedido.Headers.Add("Origin", "http://localhost:5173");

        var resposta = await cliente.SendAsync(pedido);

        resposta.Headers.GetValues("Access-Control-Expose-Headers").ShouldContain(v => v.Contains("Content-Disposition"));
    }

    [FactSkipSemBanco]
    public async Task Login_estoura_o_limite_por_email_com_429_mesmo_com_a_senha_certa()
    {
        await using var api = ApiCom(("LimiteLogin:PorEmail", "3"));
        using var cliente = api.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            var erro = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = "fiscal@teste.local", senha = "senha-errada" });
            erro.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var bloqueado = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = " FISCAL@teste.local ", senha = ApiFixture.SenhaSeed });
        bloqueado.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await bloqueado.Content.ReadAsStringAsync()).ShouldContain("Muitas tentativas");

        // Outro e-mail não é afetado pelo limite deste.
        (await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = "gestor@teste.local", senha = ApiFixture.SenhaSeed }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Login_estoura_o_limite_por_IP_com_429_mesmo_trocando_de_email()
    {
        await using var api = ApiCom(("LimiteLogin:PorIp", "3"));
        using var cliente = api.CreateClient();

        for (var i = 0; i < 3; i++)
        {
            (await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = EmailFicticio(), senha = "senha-errada" }))
                .StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var bloqueado = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = EmailFicticio(), senha = "senha-errada" });
        bloqueado.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        bloqueado.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");

        // O limite é só do login: as outras rotas seguem.
        (await cliente.GetAsync("/health")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Atras_do_proxy_o_LogAcesso_grava_o_IP_do_X_Forwarded_For()
    {
        await using var api = ApiCom(("ForwardedHeaders:Habilitar", "true"));
        using var cliente = api.CreateClient();
        var ip = $"203.0.113.{Random.Shared.Next(1, 255)}";

        var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email = "leitura@teste.local", senha = ApiFixture.SenhaSeed }),
        };
        pedido.Headers.Add("X-Forwarded-For", $"198.51.100.9, {ip}"); // o 1º veio do cliente; vale o último (do proxy)
        (await cliente.SendAsync(pedido)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var ips = await fixture.NoBancoAsync(db => db.LogsAcesso
            .Where(l => l.Finalidade == "Login" && (l.Ip == ip || l.Ip == "198.51.100.9"))
            .Select(l => l.Ip)
            .ToListAsync());
        ips.ShouldContain(ip);
        ips.ShouldNotContain("198.51.100.9");
    }

    [FactSkipSemBanco]
    public async Task Sem_proxy_configurado_o_X_Forwarded_For_e_ignorado()
    {
        using var cliente = fixture.CriarCliente();
        var ip = $"192.0.2.{Random.Shared.Next(1, 255)}";

        var pedido = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new { email = "leitura@teste.local", senha = ApiFixture.SenhaSeed }),
        };
        pedido.Headers.Add("X-Forwarded-For", ip);
        (await cliente.SendAsync(pedido)).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await fixture.NoBancoAsync(db => db.LogsAcesso.AnyAsync(l => l.Ip == ip))).ShouldBeFalse();
    }
}
