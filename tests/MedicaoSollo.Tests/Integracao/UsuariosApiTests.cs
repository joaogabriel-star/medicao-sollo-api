using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// D35 (docs/04 seção 4, item 4): usuários, senha temporária e troca de senha. E-mails <c>m1-usuario-NN@usuarios-m1.invalid</c>
/// (o banco é compartilhado pela coleção). Nunca troca a senha dos usuários do seed: os outros testes dependem dela.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class UsuariosApiTests(ApiFixture fixture)
{
    private const string Rota = "/api/v1/usuarios";

    // Fora de "@teste.local": o SeedTests conta os usuários do seed por esse domínio.
    private static string Email(int n) => $"m1-usuario-{n:00}@usuarios-m1.invalid";

    private async Task<UsuarioComSenhaTemporariaDto> CriarAsync(HttpClient gestor, int n, string papel)
    {
        var resposta = await gestor.PostAsJsonAsync(Rota, new { nome = $"Pessoa M1 Usuario {n}", email = Email(n), papel });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<UsuarioComSenhaTemporariaDto>(ApiFixture.Json))!;
    }

    private async Task<HttpResponseMessage> LoginAsync(string email, string senha) =>
        await fixture.CriarCliente().PostAsJsonAsync("/api/v1/auth/login", new { email, senha });

    private async Task<HttpClient> ClienteAsync(string email, string senha)
    {
        var resposta = await LoginAsync(email, senha);
        resposta.EnsureSuccessStatusCode();
        var login = (await resposta.Content.ReadFromJsonAsync<LoginResponse>(ApiFixture.Json))!;
        var cliente = fixture.CriarCliente();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return cliente;
    }

    [FactSkipSemBanco]
    public async Task Criar_devolve_a_senha_temporaria_uma_vez_e_o_usuario_troca()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        var resposta = await gestor.PostAsJsonAsync(Rota, new { nome = "Pessoa M1 Usuario 1", email = "  M1-USUARIO-01@Usuarios-M1.invalid ", papel = "Preposta" });

        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        resposta.Headers.CacheControl!.NoStore.ShouldBeTrue();
        // Item 8 (coordenação 11/12): senhaTemporaria no mesmo nível dos campos do usuário.
        var json = await resposta.Content.ReadAsStringAsync();
        json.ShouldNotContain("\"usuario\"");
        json.ShouldContain("\"senhaTemporaria\":");
        var criado = (await resposta.Content.ReadFromJsonAsync<UsuarioComSenhaTemporariaDto>(ApiFixture.Json))!;
        criado.Email.ShouldBe(Email(1));
        criado.Papel.ShouldBe(Papel.Preposta);
        criado.Ativo.ShouldBeTrue();
        criado.DeveTrocarSenha.ShouldBeTrue();
        var temporaria = criado.SenhaTemporaria;
        temporaria.Length.ShouldBe(14);

        // Entra com a temporária, no contrato do admin; login e /auth/me avisam que precisa trocar.
        var login = (await (await LoginAsync(Email(1), temporaria)).Content.ReadFromJsonAsync<LoginResponse>(ApiFixture.Json))!;
        login.Usuario.DeveTrocarSenha.ShouldBeTrue();
        using var novo = await ClienteAsync(Email(1), temporaria);
        var me = (await novo.GetFromJsonAsync<UsuarioDto>("/api/v1/auth/me", ApiFixture.Json))!;
        me.Papel.ShouldBe(Papel.Preposta);
        me.DeveTrocarSenha.ShouldBeTrue();
        me.ContratoIds.ShouldContain(await fixture.ContratoSeedIdAsync());

        // Antes da troca, as outras rotas dão 403 TROCA_SENHA_OBRIGATORIA.
        var barrada = await novo.GetAsync("/api/v1/colaboradores");
        barrada.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await barrada.Content.ReadAsStringAsync()).ShouldContain("\"codigo\":\"TROCA_SENHA_OBRIGATORIA\"");

        // Troca: senha atual errada, nova curta ou igual → 400.
        (await novo.PostAsJsonAsync("/api/v1/auth/trocar-senha", new { senhaAtual = "errada-0000", novaSenha = "nova-senha-M1-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await novo.PostAsJsonAsync("/api/v1/auth/trocar-senha", new { senhaAtual = temporaria, novaSenha = "curta" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await novo.PostAsJsonAsync("/api/v1/auth/trocar-senha", new { senhaAtual = temporaria, novaSenha = temporaria }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await novo.PostAsJsonAsync("/api/v1/auth/trocar-senha", new { senhaAtual = temporaria, novaSenha = "nova-senha-M1-01" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // A temporária deixa de valer; a nova vale; o admin vê deveTrocarSenha = false.
        (await LoginAsync(Email(1), temporaria)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAsync(Email(1), "nova-senha-M1-01")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var lista = (await gestor.GetFromJsonAsync<List<UsuarioAdminDto>>(Rota, ApiFixture.Json))!;
        lista.Single(u => u.Id == criado.Id).DeveTrocarSenha.ShouldBeFalse();

        // Com o mesmo token, a trava sai na hora (o flag é lido do banco, não do token).
        (await novo.GetFromJsonAsync<UsuarioDto>("/api/v1/auth/me", ApiFixture.Json))!.DeveTrocarSenha.ShouldBeFalse();
        (await novo.GetAsync("/api/v1/colaboradores")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Nenhuma senha no log.
        var detalhes = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.Detalhes != null)
            .Select(l => l.Detalhes!)
            .ToListAsync());
        detalhes.ShouldAllBe(d => !d.Contains(temporaria) && !d.Contains("nova-senha-M1-01"));
    }

    [FactSkipSemBanco]
    public async Task Criar_valida_o_corpo_e_o_email_repetido()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        await CriarAsync(gestor, 2, "Fiscalizacao");

        (await gestor.PostAsJsonAsync(Rota, new { nome = "", email = Email(3), papel = "Preposta" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await gestor.PostAsJsonAsync(Rota, new { nome = "X", email = "sem-arroba", papel = "Preposta" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await gestor.PostAsJsonAsync(Rota, new { nome = "X", email = Email(3) }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest); // sem papel
        (await gestor.PostAsJsonAsync(Rota, new { nome = "X", email = Email(3), papel = "Leitura" }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var repetido = await gestor.PostAsJsonAsync(Rota, new { nome = "X", email = Email(2).ToUpperInvariant(), papel = "Preposta" });
        repetido.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await repetido.Content.ReadAsStringAsync()).ShouldContain("\"codigo\":\"EMAIL_EXISTENTE\"");
        (await repetido.Content.ReadAsStringAsync()).ShouldNotContain("senhaTemporaria");
    }

    [FactSkipSemBanco]
    public async Task Put_muda_nome_papel_e_ativo()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var criado = await CriarAsync(gestor, 4, "Fiscalizacao");
        var rota = $"{Rota}/{criado.Id}";

        var dto = (await (await gestor.PutAsJsonAsync(rota, new { nome = "Pessoa M1 Usuario 4 Corrigida", papel = "Preposta" }))
            .Content.ReadFromJsonAsync<UsuarioAdminDto>(ApiFixture.Json))!;
        dto.Nome.ShouldBe("Pessoa M1 Usuario 4 Corrigida");
        dto.Papel.ShouldBe(Papel.Preposta);
        dto.Ativo.ShouldBeTrue();

        // Desativado não entra; reativado volta a entrar.
        (await gestor.PutAsJsonAsync(rota, new { ativo = false })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(Email(4), criado.SenhaTemporaria)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await gestor.PutAsJsonAsync(rota, new { ativo = true })).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(Email(4), criado.SenhaTemporaria)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // O log leva os nomes dos campos, não o nome da pessoa.
        var logs = await fixture.NoBancoAsync(db => db.LogsAcesso.AsNoTracking()
            .Where(l => l.EntidadeId == criado.Id.ToString() && l.Acao.Contains("(PUT /"))
            .Select(l => l.Detalhes) // o ?? fica fora do SQL: COALESCE(jsonb, '') não é JSON válido
            .ToListAsync());
        logs.Count.ShouldBe(3);
        logs.ShouldAllBe(d => d == null || !d.Contains("Corrigida"));

        // 400 e 404 (Leitura não é gerenciado pela tela; id inexistente).
        (await gestor.PutAsJsonAsync(rota, new { nome = " " })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await gestor.PutAsJsonAsync(rota, new { papel = "Sollo" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var leituraId = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == "leitura@teste.local").Select(u => u.Id).SingleAsync());
        (await gestor.PutAsJsonAsync($"{Rota}/{leituraId}", new { ativo = false })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await gestor.PutAsJsonAsync($"{Rota}/{Guid.NewGuid()}", new { ativo = false })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [FactSkipSemBanco]
    public async Task Mesmo_papel_nao_troca_o_perfil_do_operador()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var operadorId = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == "operador@teste.local").Select(u => u.Id).SingleAsync());

        var dto = (await (await gestor.PutAsJsonAsync($"{Rota}/{operadorId}", new { papel = "Fiscalizacao" }))
            .Content.ReadFromJsonAsync<UsuarioAdminDto>(ApiFixture.Json))!;

        dto.Papel.ShouldBe(Papel.Fiscalizacao);
        (await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Id == operadorId).Select(u => u.Perfil).SingleAsync()))
            .ShouldBe(Perfil.Operador);
    }

    [FactSkipSemBanco]
    public async Task Redefinir_senha_gera_outra_temporaria()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var criado = await CriarAsync(gestor, 5, "Preposta");
        using (var novo = await ClienteAsync(Email(5), criado.SenhaTemporaria))
        {
            (await novo.PostAsJsonAsync("/api/v1/auth/trocar-senha", new { senhaAtual = criado.SenhaTemporaria, novaSenha = "escolhida-M1-05" }))
                .StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var logado = await ClienteAsync(Email(5), "escolhida-M1-05");
        (await logado.GetAsync("/api/v1/colaboradores")).StatusCode.ShouldBe(HttpStatusCode.OK);

        var resposta = await gestor.PostAsync($"{Rota}/{criado.Id}/redefinir-senha", null);

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        resposta.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var redefinido = (await resposta.Content.ReadFromJsonAsync<UsuarioComSenhaTemporariaDto>(ApiFixture.Json))!;
        redefinido.Id.ShouldBe(criado.Id);
        redefinido.DeveTrocarSenha.ShouldBeTrue();

        // Quem já estava logado fica travado na hora, mas ainda vê o /auth/me.
        (await logado.GetAsync("/api/v1/colaboradores")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await logado.GetAsync("/api/v1/auth/me")).StatusCode.ShouldBe(HttpStatusCode.OK);
        redefinido.SenhaTemporaria.ShouldNotBe(criado.SenhaTemporaria);
        (await LoginAsync(Email(5), "escolhida-M1-05")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginAsync(Email(5), redefinido.SenhaTemporaria)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await gestor.PostAsync($"{Rota}/{Guid.NewGuid()}/redefinir-senha", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [FactSkipSemBanco]
    public async Task O_contrato_nao_fica_sem_admin_ativo()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var gestorId = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == "gestor@teste.local").Select(u => u.Id).SingleAsync());

        // Outro admin pode ser desativado enquanto o gestor do seed continua.
        var outro = await CriarAsync(gestor, 6, "Admin");
        (await gestor.PutAsJsonAsync($"{Rota}/{outro.Id}", new { ativo = false })).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Deixa o gestor do seed como o único admin ativo (outros testes desta classe podem ter criado admins).
        var admins = (await gestor.GetFromJsonAsync<List<UsuarioAdminDto>>(Rota, ApiFixture.Json))!
            .Where(u => u.Papel == Papel.Admin && u.Ativo && u.Id != gestorId);
        foreach (var admin in admins)
        {
            (await gestor.PutAsJsonAsync($"{Rota}/{admin.Id}", new { ativo = false })).StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        var desativar = await gestor.PutAsJsonAsync($"{Rota}/{gestorId}", new { ativo = false });
        desativar.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await desativar.Content.ReadAsStringAsync()).ShouldContain("\"codigo\":\"ULTIMO_ADMIN\"");
        (await gestor.PutAsJsonAsync($"{Rota}/{gestorId}", new { papel = "Fiscalizacao" })).StatusCode.ShouldBe(HttpStatusCode.Conflict);

        // Nada mudou no gestor do seed.
        var depois = (await gestor.GetFromJsonAsync<List<UsuarioAdminDto>>(Rota, ApiFixture.Json))!.Single(u => u.Id == gestorId);
        depois.Ativo.ShouldBeTrue();
        depois.Papel.ShouldBe(Papel.Admin);
    }

    [FactSkipSemBanco]
    public async Task So_o_admin_gerencia_usuarios()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        (await gestor.GetAsync(Rota)).StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var email in new[] { "fiscal@teste.local", "operador@teste.local", "preposta@teste.local", "leitura@teste.local", "sollo@teste.local" })
        {
            using var cliente = await fixture.CriarClienteAutenticadoAsync(email);
            (await cliente.GetAsync(Rota)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await cliente.PostAsJsonAsync(Rota, new { nome = "X", email = Email(7), papel = "Admin" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // A lista só tem os papéis da tela.
        var lista = (await gestor.GetFromJsonAsync<List<UsuarioAdminDto>>(Rota, ApiFixture.Json))!;
        lista.ShouldAllBe(u => u.Papel == Papel.Admin || u.Papel == Papel.Fiscalizacao || u.Papel == Papel.Preposta);
        lista.ShouldNotContain(u => u.Email == "leitura@teste.local" || u.Email == "sollo@teste.local");
    }
}
