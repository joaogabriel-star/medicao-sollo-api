using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MedicaoSollo.Tests.Integracao;

[Collection(ColecaoApi.Nome)]
public sealed class AuthTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Login_valido_devolve_token_e_usuario()
    {
        using var cliente = fixture.CriarCliente();

        var resposta = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = "gestor@teste.local", senha = ApiFixture.SenhaSeed });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        var login = await resposta.Content.ReadFromJsonAsync<LoginResponse>(ApiFixture.Json);
        login.ShouldNotBeNull();
        login.Token.ShouldNotBeNullOrWhiteSpace();
        login.ExpiraEm.ShouldBeGreaterThan(DateTimeOffset.UtcNow);
        login.Usuario.Email.ShouldBe("gestor@teste.local");
        login.Usuario.Perfil.ShouldBe(Perfil.Gestor);
        login.Usuario.ContratoIds.Count.ShouldBe(1);
    }

    [FactSkipSemBanco]
    public async Task Login_aceita_email_com_maiusculas_e_espacos()
    {
        using var cliente = fixture.CriarCliente();

        var resposta = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = " Sollo@Teste.Local ", senha = ApiFixture.SenhaSeed });

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [TheorySkipSemBanco]
    [InlineData("gestor@teste.local", "senha-errada")]
    [InlineData("ninguem@teste.local", ApiFixture.SenhaSeed)]
    public async Task Login_invalido_devolve_401_problem_details(string email, string senha)
    {
        using var cliente = fixture.CriarCliente();

        var resposta = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email, senha });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [FactSkipSemBanco]
    public async Task Login_sem_campos_devolve_400_com_erros_de_validacao()
    {
        using var cliente = fixture.CriarCliente();

        var resposta = await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email = "" });

        resposta.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        var corpo = await resposta.Content.ReadAsStringAsync();
        corpo.ShouldContain("errors");
    }

    [FactSkipSemBanco]
    public async Task Me_com_token_valido_devolve_o_usuario()
    {
        using var cliente = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");

        var usuario = await cliente.GetFromJsonAsync<UsuarioDto>("/api/v1/auth/me", ApiFixture.Json);

        usuario!.Email.ShouldBe("fiscal@teste.local");
        usuario.Perfil.ShouldBe(Perfil.Fiscal);
    }

    [FactSkipSemBanco]
    public async Task Me_sem_token_devolve_401_problem_details()
    {
        using var cliente = fixture.CriarCliente();

        var resposta = await cliente.GetAsync("/api/v1/auth/me");

        resposta.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
    }

    [FactSkipSemBanco]
    public async Task Token_expirado_devolve_401()
    {
        // Gera um token "emitido há 10 horas" (expiração padrão: 8 horas) com a mesma chave da API.
        var usuario = await fixture.NoBancoAsync(db => db.Usuarios.Include(u => u.Contratos).SingleAsync(u => u.Email == "gestor@teste.local"));
        var opcoes = fixture.Fabrica.Services.GetRequiredService<IOptions<OpcoesJwt>>();
        var servico = new ServicoToken(opcoes, new RelogioFixo(DateTimeOffset.UtcNow.AddHours(-10)));
        var (token, expiraEm) = servico.Gerar(usuario, usuario.Contratos.Select(c => c.ContratoId));
        expiraEm.ShouldBeLessThan(DateTimeOffset.UtcNow);

        using var cliente = fixture.CriarCliente();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var resposta = await cliente.GetAsync("/api/v1/auth/me");

        resposta.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [FactSkipSemBanco]
    public async Task Token_com_assinatura_de_outra_chave_devolve_401()
    {
        var usuario = await fixture.NoBancoAsync(db => db.Usuarios.Include(u => u.Contratos).SingleAsync(u => u.Email == "gestor@teste.local"));
        var outraChave = Options.Create(new OpcoesJwt { Chave = "outra-chave-qualquer-com-mais-de-32-bytes-xyz" });
        var (token, _) = new ServicoToken(outraChave, TimeProvider.System).Gerar(usuario, []);

        using var cliente = fixture.CriarCliente();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var resposta = await cliente.GetAsync("/api/v1/auth/me");

        resposta.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }
}
