using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Tests.Importacao;

/// <summary>docs/04 4-H: atualização de colaboradores pelo ponto (regra pura). Nomes inventados, CPFs fictícios.</summary>
public sealed class AtualizacaoColaboradoresPontoTests
{
    private static readonly MesCompetencia Marco = MesCompetencia.De(2084, 3);

    private static Colaborador Colaborador(string nome, string? matricula = null, DateOnly? admissao = null, DateOnly? demissao = null)
    {
        var c = new Colaborador(Guid.NewGuid(), "000.000.000-XX", nome, admissao ?? new DateOnly(2083, 1, 2));
        if (matricula is not null)
        {
            c.DefinirMatriculaAtual(matricula);
        }

        if (demissao is not null)
        {
            c.DefinirAdmissaoEDemissao(c.Admissao, demissao);
        }

        return c;
    }

    private static ResultadoAtualizacaoColaboradores Calcular(
        IEnumerable<PessoaSemCadastro> naoVinculados, IReadOnlyCollection<Colaborador> cadastro, params Guid[] comPonto) =>
        AtualizacaoColaboradoresPonto.Calcular(naoVinculados, cadastro, comPonto.ToHashSet(), Marco);

    [Fact]
    public void Nao_vinculado_sem_candidato_no_cadastro_entra_em_sem_cadastro()
    {
        var resultado = Calcular([new PessoaSemCadastro("Zeca Inventado Teste", "4401")], [Colaborador("Outra Pessoa Teste", "4402")]);

        resultado.SemCadastro.ShouldBe([new PessoaSemCadastro("Zeca Inventado Teste", "4401")]);
    }

    [Fact]
    public void Quem_ja_foi_admitido_pela_matricula_ou_pelo_nome_sai_da_lista()
    {
        // Admitido depois da importação: a lista guardada ainda o traz, mas o cadastro de hoje já o tem.
        var pelaMatricula = Colaborador("Nome Diferente Teste", "004403");
        var peloNome = Colaborador("Lia Inventada Teste");

        var resultado = Calcular(
            [new PessoaSemCadastro("Fulano Teste", "4403"), new PessoaSemCadastro("LIA INVENTADA TESTE", null)],
            [pelaMatricula, peloNome],
            pelaMatricula.Id, peloNome.Id);

        resultado.SemCadastro.ShouldBeEmpty();
    }

    [Fact]
    public void Matricula_curta_nao_vincula_e_vale_o_nome()
    {
        // A regra do vínculo do ponto: "1" não vincula pela matrícula.
        var resultado = Calcular([new PessoaSemCadastro("Rui Inventado Teste", "1")], [Colaborador("Outra Pessoa Teste", "1")]);

        resultado.SemCadastro.Single().Nome.ShouldBe("Rui Inventado Teste");
    }

    [Fact]
    public void Sem_repeticao_entre_importacoes_e_por_nome_sem_acento()
    {
        var resultado = Calcular(
            [
                new PessoaSemCadastro("Érico Inventado Teste", "4410"),
                new PessoaSemCadastro("Ana Inventada Teste", null),
                new PessoaSemCadastro("erico inventado teste", "04410"), // a mesma pessoa, de outra importação
                new PessoaSemCadastro(" ", " "),
            ],
            []);

        resultado.SemCadastro.Select(p => p.Nome).ShouldBe(["Ana Inventada Teste", "Érico Inventado Teste"]);
    }

    [Fact]
    public void Ativos_sem_ponto_so_quem_tem_vinculo_no_mes()
    {
        var comPonto = Colaborador("Bia Teste", "4420");
        var semPonto = Colaborador("Caio Teste", "4421");
        var desligadoAntes = Colaborador("Dora Teste", "4422", demissao: new DateOnly(2084, 2, 28));
        var desligadoNoMes = Colaborador("Edu Teste", "4423", demissao: new DateOnly(2084, 3, 1));
        var admitidoDepois = Colaborador("Fabi Teste", "4424", admissao: new DateOnly(2084, 4, 1));

        var resultado = Calcular([], [comPonto, semPonto, desligadoAntes, desligadoNoMes, admitidoDepois], comPonto.Id);

        resultado.AtivosSemPonto.ShouldBe([new AtivoSemPonto(semPonto.Id, "Caio Teste", "4421"), new AtivoSemPonto(desligadoNoMes.Id, "Edu Teste", "4423")]);
    }
}
