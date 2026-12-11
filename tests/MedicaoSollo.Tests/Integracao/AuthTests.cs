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
        login.Usuario.Papel.ShouldBe(Papel.Admin); // D35
        login.Usuario.ContratoIds.Count.ShouldBe(1);
    }

    // ---------- D35: papel e trava da preposta nas rotas antigas ----------

    [TheorySkipSemBanco]
    [InlineData("gestor@teste.local", "Admin")]
    [InlineData("fiscal@teste.local", "Fiscalizacao")]
    [InlineData("operador@teste.local", "Fiscalizacao")]
    [InlineData("preposta@teste.local", "Preposta")]
    [InlineData("leitura@teste.local", "Leitura")]
    [InlineData("sollo@teste.local", "Sollo")]
    public async Task Me_traz_o_papel_ao_lado_do_perfil(string email, string papel)
    {
        using var cliente = await fixture.CriarClienteAutenticadoAsync(email);

        var json = await cliente.GetStringAsync("/api/v1/auth/me");

        json.ShouldContain($"\"papel\":\"{papel}\"");
        json.ShouldContain("\"perfil\":"); // o campo antigo continua (D33: o front publicado não quebra)
    }

    [FactSkipSemBanco]
    public async Task Preposta_nao_entra_nas_rotas_antigas_de_competencia()
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");

        (await preposta.GetAsync($"/api/v1/contratos/{contratoId}/competencias")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"/api/v1/competencias/{Guid.NewGuid()}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await preposta.GetAsync($"/api/v1/contratos/{contratoId}/colaboradores")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        // Download (item 5): arquivo inexistente é 404 para todos; o 403 da preposta em arquivo de competência que
        // existe está em RegistrosAusenciaApiTests.
        (await preposta.GetAsync($"/api/v1/arquivos/{Guid.NewGuid()}/download")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Liberadas de propósito: o próprio usuário e o contrato (sem dado de colaborador).
        (await preposta.GetAsync("/api/v1/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await preposta.GetAsync("/api/v1/contratos")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await preposta.GetAsync($"/api/v1/contratos/{contratoId}")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Os outros perfis seguem como antes.
        (await leitura.GetAsync($"/api/v1/contratos/{contratoId}/competencias")).StatusCode.ShouldBe(HttpStatusCode.OK);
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
