using Shouldly;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>A trava do TESTS_DB nunca repete a connection string (com a senha) na mensagem de erro (10/12). Sem banco.</summary>
public class BancoDeTestesTests
{
    [Fact]
    public void Url_postgresql_e_recusada_sem_repetir_a_senha_nem_o_servidor()
    {
        const string url = "postgresql://usuario_ficticio:senha-ficticia-123@servidor-ficticio.exemplo/banco?sslmode=require";

        var erro = Should.Throw<InvalidOperationException>(() => BancoDeTestes.ExigirDiferenteDoDesenvolvimento(url));

        erro.Message.ShouldContain("não é uma connection string válida");
        erro.Message.ShouldNotContain("senha-ficticia-123");
        erro.Message.ShouldNotContain("servidor-ficticio");
        erro.InnerException.ShouldBeNull(); // a do Npgsql traria o texto inteiro
    }
}
