using MedicaoSollo.Api.Comum;
using MedicaoSollo.Domain.Cadastros;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>D35 (docs/04 seção 4): busca e filtro de ativos dos colaboradores. Dados fictícios.</summary>
public class BuscaColaboradoresTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 15);

    private static Colaborador Novo(string nome, string cpf, string? matricula = null, DateOnly? desligamento = null)
    {
        var c = new Colaborador(Guid.NewGuid(), cpf, nome, new DateOnly(2025, 1, 10));
        if (matricula is not null)
        {
            c.RegistrarMatricula(matricula);
        }

        c.DefinirAdmissaoEDemissao(c.Admissao, desligamento);
        return c;
    }

    [Theory]
    [InlineData("joão", true)]           // sem acento e sem diferença de maiúsculas
    [InlineData("FICTICIO", true)]
    [InlineData("812.345", true)]        // começo do CPF, com pontuação
    [InlineData("34567", true)]          // meio do CPF
    [InlineData("M-77", true)]           // parte da matrícula
    [InlineData("99999", false)]
    [InlineData("12", false)]            // menos de 3 dígitos não busca no CPF
    [InlineData("MARIA", false)]
    public void Busca_por_nome_cpf_ou_matricula(string q, bool acha)
    {
        var c = Novo("João Ficticio da Silva E.", CpfFicticio.Gerar("812345678"), "M-770");

        BuscaColaboradores.Corresponde(c, q).ShouldBe(acha);
    }

    [Fact]
    public void Nome_alternativo_confirmado_tambem_e_achado()
    {
        var c = Novo("Ana Exemplar", CpfFicticio.Gerar("812000001"));
        c.RegistrarNomeAlternativo("ANA E. DA PLANILHA");

        BuscaColaboradores.Corresponde(c, "da planilha").ShouldBeTrue();
    }

    [Fact]
    public void Ativo_e_sem_desligamento_ou_com_desligamento_de_hoje_em_diante()
    {
        BuscaColaboradores.Ativo(Novo("A", CpfFicticio.Gerar("812000002")), Hoje).ShouldBeTrue();
        BuscaColaboradores.Ativo(Novo("B", CpfFicticio.Gerar("812000003"), desligamento: Hoje), Hoje).ShouldBeTrue();
        BuscaColaboradores.Ativo(Novo("C", CpfFicticio.Gerar("812000004"), desligamento: Hoje.AddDays(-1)), Hoje).ShouldBeFalse();
    }

    [Fact]
    public void Filtra_por_ativo_e_ordena_por_nome_sem_acento()
    {
        var todos = new[]
        {
            Novo("Bruno Ficticio", CpfFicticio.Gerar("812000005")),
            Novo("Álvaro Ficticio", CpfFicticio.Gerar("812000006")),
            Novo("Carla Ficticia", CpfFicticio.Gerar("812000007"), desligamento: Hoje.AddDays(-10)),
        };

        BuscaColaboradores.Filtrar(todos, null, null, Hoje).Select(c => c.Nome)
            .ShouldBe(["Álvaro Ficticio", "Bruno Ficticio", "Carla Ficticia"]);
        BuscaColaboradores.Filtrar(todos, "ficticio", true, Hoje).Select(c => c.Nome)
            .ShouldBe(["Álvaro Ficticio", "Bruno Ficticio"]);
        BuscaColaboradores.Filtrar(todos, null, false, Hoje).Single().Nome.ShouldBe("Carla Ficticia");
    }

    [Fact]
    public void Matricula_informada_vira_a_atual_sem_apagar_o_historico()
    {
        var c = Novo("D", CpfFicticio.Gerar("812000008"), "100");
        c.RegistrarMatricula("200");

        c.DefinirMatriculaAtual("100");

        c.Matriculas.ShouldBe(["100", "200"]);
    }
}
