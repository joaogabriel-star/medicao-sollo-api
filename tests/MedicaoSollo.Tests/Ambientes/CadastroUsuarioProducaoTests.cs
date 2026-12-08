using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Seed;

namespace MedicaoSollo.Tests.Ambientes;

/// <summary>D31: o arquivo local de usuários de produção e a senha (o banco fica em ProducaoIntegracaoTests). Pessoas fictícias.</summary>
public sealed class CadastroUsuarioProducaoTests
{
    private const string Valido = """
        [
          { "nome": "Fulana Ficticia", "email": " Fulana@Exemplo.invalid ", "perfil": "Fiscal" },
          { "nome": "Beltrano Ficticio", "email": "beltrano@exemplo.invalid", "perfil": "gestor" }
        ]
        """;

    [Fact]
    public void Arquivo_valido_vira_lista_com_email_normalizado()
    {
        var usuarios = CadastroUsuarioProducao.LerArquivo(Valido);

        usuarios.Count.ShouldBe(2);
        usuarios[0].ShouldBe(new UsuarioProducao("Fulana Ficticia", "fulana@exemplo.invalid", Perfil.Fiscal));
        usuarios[1].Perfil.ShouldBe(Perfil.Gestor);
    }

    [Fact]
    public void O_exemplo_versionado_e_um_arquivo_valido()
    {
        var exemplo = File.ReadAllText(Path.Combine(Repositorio.Raiz, "usuarios-producao.example.json"));

        CadastroUsuarioProducao.LerArquivo(exemplo).Count.ShouldBeGreaterThan(0);
    }

    [Theory]
    [InlineData("[]", "vazio")]
    [InlineData("null", "vazio")]
    [InlineData("isto não é json", "não é um JSON válido")]
    [InlineData("""[{ "nome": "Fulana", "email": "a@exemplo.invalid" }]""", "Usuário 1: informe o perfil.")]
    [InlineData("""[{ "nome": "Fulana", "email": "a@exemplo.invalid", "perfil": 2 }]""", "não é um JSON válido")]
    [InlineData("""[{ "nome": "Fulana", "email": "a@exemplo.invalid", "perfil": "Admin" }]""", "não é um JSON válido")]
    [InlineData("""[{ "nome": "Fulana", "email": "a@exemplo.invalid", "perfil": "Fiscal", "senha": "x" }]""", "não é um JSON válido")]
    [InlineData("""[{ "email": "a@exemplo.invalid", "perfil": "Fiscal" }]""", "Usuário 1: informe o nome.")]
    [InlineData("""[{ "nome": "Fulana", "email": "sem-arroba", "perfil": "Fiscal" }]""", "Usuário 1: e-mail inválido.")]
    [InlineData("""[{ "nome": "Fulana", "email": "fiscal@teste.local", "perfil": "Fiscal" }]""", "@teste.local")]
    [InlineData("""[null]""", "Usuário 1: item vazio.")]
    public void Arquivo_invalido_e_recusado_inteiro_sem_repetir_o_conteudo(string json, string trecho)
    {
        var erro = Should.Throw<InvalidOperationException>(() => CadastroUsuarioProducao.LerArquivo(json));

        erro.Message.ShouldContain(trecho);
        erro.Message.ShouldNotContain("Fulana");
    }

    [Fact]
    public void Json_invalido_diz_linha_e_campo_sem_mostrar_o_conteudo()
    {
        const string json = """
            [
              { "nome": "Fulana Ficticia", "email": "a@exemplo.invalid", "perfil": "Fiscal" },
              { "nome": "Beltrano Ficticio", "email": "b@exemplo.invalid", "perfil": "Fiscalizacao" }
            ]
            """;

        var erro = Should.Throw<InvalidOperationException>(() => CadastroUsuarioProducao.LerArquivo(json));

        erro.Message.ShouldContain("linha 3");
        erro.Message.ShouldContain("$[1].perfil");
        erro.Message.ShouldContain("Perfis aceitos: Sollo, Operador, Fiscal, Gestor, Leitura");
        erro.Message.ShouldNotContain("Fiscalizacao");
        erro.Message.ShouldNotContain("Beltrano");
    }

    [Fact]
    public void Virgula_sobrando_e_comentario_sao_aceitos()
    {
        const string json = """
            [
              // equipe da fiscalização
              { "nome": "Fulana Ficticia", "email": "a@exemplo.invalid", "perfil": "Fiscal", },
            ]
            """;

        CadastroUsuarioProducao.LerArquivo(json).Count.ShouldBe(1);
    }

    [Fact]
    public void Falta_de_virgula_entre_itens_diz_a_linha()
    {
        const string json = """
            [
              { "nome": "Fulana Ficticia", "email": "a@exemplo.invalid", "perfil": "Fiscal" }
              { "nome": "Beltrano Ficticio", "email": "b@exemplo.invalid", "perfil": "Gestor" }
            ]
            """;

        Should.Throw<InvalidOperationException>(() => CadastroUsuarioProducao.LerArquivo(json))
            .Message.ShouldContain("linha 3");
    }

    [Fact]
    public void Email_repetido_no_arquivo_e_recusado()
    {
        const string json = """
            [
              { "nome": "Fulana Ficticia", "email": "a@exemplo.invalid", "perfil": "Fiscal" },
              { "nome": "Outra Ficticia", "email": "A@EXEMPLO.INVALID", "perfil": "Gestor" }
            ]
            """;

        Should.Throw<InvalidOperationException>(() => CadastroUsuarioProducao.LerArquivo(json))
            .Message.ShouldContain("repete 1 e-mail");
    }

    [Theory]
    [InlineData("")]
    [InlineData("curta-11ccc")]
    public void Senha_com_menos_de_12_caracteres_e_recusada(string senha)
    {
        senha.Length.ShouldBeLessThan(CadastroUsuarioProducao.TamanhoMinimoSenha);

        Should.Throw<InvalidOperationException>(() => CadastroUsuarioProducao.ExigirSenhaValida(senha))
            .Message.ShouldContain("12 caracteres");
        Should.NotThrow(() => CadastroUsuarioProducao.ExigirSenhaValida("Senha-ficticia-12"));
    }
}
