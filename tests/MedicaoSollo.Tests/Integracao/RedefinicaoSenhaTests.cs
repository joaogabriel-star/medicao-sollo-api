using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.Producao;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>D31: "-- redefinir-senha &lt;email&gt;" (troca sem tela, auditada). Pessoas fictícias, e-mails em exemplo.invalid.</summary>
[Collection(ColecaoApi.Nome)]
public sealed class RedefinicaoSenhaTests(ApiFixture fixture)
{
    private const string SenhaAntiga = "Senha-antiga-ficticia-1";
    private const string SenhaNova = "Senha-nova-ficticia-22";

    [Fact]
    public void Email_vem_do_argumento_depois_do_comando()
    {
        ComandoRedefinirSenha.EmailDosArgumentos(["redefinir-senha", "a@exemplo.invalid"]).ShouldBe("a@exemplo.invalid");
        ComandoRedefinirSenha.EmailDosArgumentos(["--x=1", "REDEFINIR-SENHA", "b@exemplo.invalid"]).ShouldBe("b@exemplo.invalid");
        ComandoRedefinirSenha.EmailDosArgumentos(["redefinir-senha"]).ShouldBeNull();
        ComandoRedefinirSenha.EmailDosArgumentos(["seed"]).ShouldBeNull();
    }

    [FactSkipSemBanco]
    public async Task Nova_senha_entra_a_antiga_nao_e_a_troca_fica_no_log_de_acesso()
    {
        var email = await CriarUsuarioAsync();

        await RedefinirAsync(email, SenhaNova, operador: "operador-ficticio");

        (await LoginAsync(email, SenhaNova)).ShouldBe(HttpStatusCode.OK);
        (await LoginAsync(email, SenhaAntiga)).ShouldBe(HttpStatusCode.Unauthorized);

        var usuarioId = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());
        var log = await fixture.NoBancoAsync(db => db.LogsAcesso
            .SingleAsync(l => l.UsuarioId == usuarioId && l.Finalidade == RedefinicaoSenha.Finalidade));
        log.Acao.ShouldBe(RedefinicaoSenha.Acao);
        log.Entidade.ShouldBe("Usuario");
        log.EntidadeId.ShouldBe(usuarioId.ToString());
        log.Ip.ShouldBe(RedefinicaoSenha.OrigemComandoLocal);
        log.Perfil.ShouldBe(Perfil.Fiscal);
        log.StatusHttp.ShouldBe(200);
        log.Detalhes.ShouldNotBeNull().ShouldContain("operador-ficticio");
        log.Detalhes.ShouldNotContain(SenhaNova);
    }

    [FactSkipSemBanco]
    public async Task Email_e_encontrado_sem_diferenca_de_maiusculas_e_espacos()
    {
        var email = await CriarUsuarioAsync();

        await using var escopo = fixture.Fabrica.Services.CreateAsyncScope();
        var usuario = await escopo.ServiceProvider.GetRequiredService<RedefinicaoSenha>().AcharAsync($"  {email.ToUpperInvariant()} ");

        usuario.ShouldNotBeNull().Email.ShouldBe(email);
    }

    [FactSkipSemBanco]
    public async Task Email_desconhecido_ou_usuario_desativado_nao_e_encontrado()
    {
        var email = await CriarUsuarioAsync();
        await fixture.NoBancoAsync(async db =>
        {
            (await db.Usuarios.SingleAsync(u => u.Email == email)).Desativar();
            return await db.SaveChangesAsync();
        });

        await using var escopo = fixture.Fabrica.Services.CreateAsyncScope();
        var redefinicao = escopo.ServiceProvider.GetRequiredService<RedefinicaoSenha>();

        (await redefinicao.AcharAsync($"ninguem.{Guid.NewGuid():N}@exemplo.invalid")).ShouldBeNull();
        (await redefinicao.AcharAsync(email)).ShouldBeNull();
    }

    [FactSkipSemBanco]
    public async Task Senha_curta_ou_igual_a_atual_e_recusada_sem_alterar_nem_auditar()
    {
        var email = await CriarUsuarioAsync();

        (await Should.ThrowAsync<InvalidOperationException>(() => RedefinirAsync(email, "curta-11ccc")))
            .Message.ShouldContain("12 caracteres");
        (await Should.ThrowAsync<InvalidOperationException>(() => RedefinirAsync(email, SenhaAntiga)))
            .Message.ShouldContain("diferente da atual");

        (await LoginAsync(email, SenhaAntiga)).ShouldBe(HttpStatusCode.OK);
        var usuarioId = await fixture.NoBancoAsync(db => db.Usuarios.Where(u => u.Email == email).Select(u => u.Id).SingleAsync());
        (await fixture.NoBancoAsync(db => db.LogsAcesso.AnyAsync(l => l.UsuarioId == usuarioId && l.Finalidade == RedefinicaoSenha.Finalidade)))
            .ShouldBeFalse();
    }

    private async Task<string> CriarUsuarioAsync()
    {
        var usuario = new UsuarioProducao("Fulana Redefinicao Ficticia", $"redefinicao.{Guid.NewGuid():N}@exemplo.invalid", Perfil.Fiscal);
        await using var escopo = fixture.Fabrica.Services.CreateAsyncScope();
        await escopo.ServiceProvider.GetRequiredService<CadastroUsuarioProducao>().CriarFaltantesAsync([usuario], _ => SenhaAntiga);
        return usuario.Email;
    }

    private async Task RedefinirAsync(string email, string senha, string operador = "teste")
    {
        await using var escopo = fixture.Fabrica.Services.CreateAsyncScope();
        var redefinicao = escopo.ServiceProvider.GetRequiredService<RedefinicaoSenha>();
        var usuario = (await redefinicao.AcharAsync(email)).ShouldNotBeNull();
        await redefinicao.RedefinirAsync(usuario, senha, operador);
    }

    private async Task<HttpStatusCode> LoginAsync(string email, string senha)
    {
        using var cliente = fixture.CriarCliente();
        return (await cliente.PostAsJsonAsync("/api/v1/auth/login", new { email, senha })).StatusCode;
    }
}
