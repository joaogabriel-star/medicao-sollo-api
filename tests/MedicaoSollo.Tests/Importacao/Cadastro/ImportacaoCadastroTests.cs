using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Infrastructure.Importacao.Cadastro;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Tests.Importacao.Cadastro;

/// <summary>D35 (docs/04 seção 4): importação do cadastro pela planilha sem CPF. Dados fictícios.</summary>
public class ImportacaoCadastroTests
{
    private static readonly Guid Contrato = Guid.NewGuid();
    private static readonly DateOnly Hoje = new(2026, 12, 15);
    private static readonly Cargo Recepcionista = new(Contrato, "Recepcionista", null, null);
    private static readonly Cargo Tecnico = new(Contrato, "Técnico em Secretariado", ["TEC SECRETARIADO"], null);
    private static readonly Cargo[] Cargos = [Recepcionista, Tecnico];

    private static readonly ValoresCalculadosSollo SemCalculados =
        new(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);

    private static LinhaPlanilhaLida Linha(
        int numero, string nome, string? matricula = null, string? cargo = null, DateOnly? admissao = null, DateOnly? demissao = null) =>
        new(numero, nome, matricula, cargo, null, null, admissao, demissao, null, null, null, null, null, null, null, SemCalculados);

    private static Colaborador Novo(string nome, string cpf, string? matricula = null, Cargo? cargo = null, DateOnly? admissao = null)
    {
        var c = new Colaborador(Contrato, cpf, nome, admissao ?? new DateOnly(2025, 1, 10));
        if (matricula is not null)
        {
            c.RegistrarMatricula(matricula);
        }

        c.DefinirCargo(cargo?.Id);
        return c;
    }

    [Fact]
    public void Acha_pela_matricula_antes_do_nome()
    {
        var ana = Novo("Ana Ficticia", CpfFicticio.Gerar("813000001"), "100");
        var bia = Novo("Bia Ficticia", CpfFicticio.Gerar("813000002"), "200");

        // Nome de uma, matrícula da outra: vale a matrícula.
        ImportacaoCadastro.Achar(Linha(4, "ANA FICTICIA", "200"), [ana, bia]).ShouldBe(bia);
    }

    [Fact]
    public void Acha_pela_matricula_antiga_e_sem_diferenca_de_maiusculas()
    {
        var ana = Novo("Ana Ficticia", CpfFicticio.Gerar("813000003"), "a-10");
        ana.RegistrarMatricula("a-20");

        ImportacaoCadastro.Achar(Linha(4, "OUTRO NOME", "A-10"), [ana]).ShouldBe(ana);
    }

    [Fact]
    public void Sem_matricula_que_case_acha_pelo_nome_ou_nome_alternativo()
    {
        var ana = Novo("Ána Fictícia da Silva", CpfFicticio.Gerar("813000004"));
        var bia = Novo("Bia Ficticia", CpfFicticio.Gerar("813000005"));
        bia.RegistrarNomeAlternativo("BIA F. DA PLANILHA");

        ImportacaoCadastro.Achar(Linha(4, "ANA FICTICIA DA SILVA", "999"), [ana, bia]).ShouldBe(ana);
        ImportacaoCadastro.Achar(Linha(5, "Bia F. da Planilha"), [ana, bia]).ShouldBe(bia);
    }

    [Fact]
    public void Mais_de_um_candidato_e_ninguem()
    {
        var a = Novo("Caio Ficticio", CpfFicticio.Gerar("813000006"), "300");
        var b = Novo("Caio Ficticio", CpfFicticio.Gerar("813000007"), "300");

        ImportacaoCadastro.Achar(Linha(4, "CAIO FICTICIO", "300"), [a, b]).ShouldBeNull();
    }

    [Fact]
    public void Atualiza_cargo_matricula_e_datas_e_lista_os_campos()
    {
        var ana = Novo("Ana Ficticia", CpfFicticio.Gerar("813000008"), "100", Recepcionista);

        var resultado = ImportacaoCadastro.Aplicar(
            [Linha(4, "ANA FICTICIA", "100", "TEC SECRETARIADO", new DateOnly(2025, 2, 1), new DateOnly(2026, 12, 20))],
            [ana], Cargos, Hoje);

        var atualizado = resultado.Atualizados.ShouldHaveSingleItem();
        atualizado.Linha.ShouldBe(4);
        atualizado.Campos.ShouldBe(["cargo", "admissao", "desligamento"]);
        ana.CargoAtualId.ShouldBe(Tecnico.Id);
        ana.Admissao.ShouldBe(new DateOnly(2025, 2, 1));
        ana.Demissao.ShouldBe(new DateOnly(2026, 12, 20));
        ana.Nome.ShouldBe("Ana Ficticia"); // o nome não muda
    }

    [Fact]
    public void Matricula_nova_vira_a_atual_sem_apagar_o_historico()
    {
        var ana = Novo("Ana Ficticia", CpfFicticio.Gerar("813000009"), "100");

        var resultado = ImportacaoCadastro.Aplicar([Linha(4, "ANA FICTICIA", "101")], [ana], Cargos, Hoje);

        resultado.Atualizados.Single().Campos.ShouldBe(["matricula"]);
        ana.Matriculas.ShouldBe(["101", "100"]);
    }

    [Fact]
    public void Celula_vazia_e_cargo_desconhecido_nao_apagam_o_cadastro()
    {
        var ana = Novo("Ana Ficticia", CpfFicticio.Gerar("813000010"), "100", Recepcionista);
        ana.DefinirAdmissaoEDemissao(ana.Admissao, new DateOnly(2027, 1, 31));

        var resultado = ImportacaoCadastro.Aplicar([Linha(4, "ANA FICTICIA", cargo: "CARGO INEXISTENTE")], [ana], Cargos, Hoje);

        resultado.Atualizados.ShouldBeEmpty();
        ana.CargoAtualId.ShouldBe(Recepcionista.Id);
        ana.Matriculas.ShouldBe(["100"]);
        ana.Admissao.ShouldBe(new DateOnly(2025, 1, 10));
        ana.Demissao.ShouldBe(new DateOnly(2027, 1, 31));
    }

    [Fact]
    public void Demissao_antes_da_admissao_deixa_as_datas_como_estavam()
    {
        var ana = Novo("Ana Ficticia", CpfFicticio.Gerar("813000011"), admissao: new DateOnly(2025, 6, 1));

        var resultado = ImportacaoCadastro.Aplicar(
            [Linha(4, "ANA FICTICIA", demissao: new DateOnly(2025, 5, 1))], [ana], Cargos, Hoje);

        resultado.Atualizados.ShouldBeEmpty();
        ana.Demissao.ShouldBeNull();
    }

    [Fact]
    public void Sem_ninguem_e_linha_repetida_vao_para_sem_cpf()
    {
        var ana = Novo("Ana Ficticia", CpfFicticio.Gerar("813000012"), "100");

        var resultado = ImportacaoCadastro.Aplicar(
            [Linha(6, "ANA FICTICIA"), Linha(4, "ANA FICTICIA", "100"), Linha(5, "NOVA PESSOA FICTICIA", "777", "RECEPCIONISTA")],
            [ana], Cargos, Hoje);

        resultado.SemCadastro.ShouldBe(
        [
            new LinhaSemCadastro(5, "NOVA PESSOA FICTICIA", "777", "RECEPCIONISTA"),
            new LinhaSemCadastro(6, "ANA FICTICIA", null, null), // a linha 4 chegou primeiro
        ]);
    }

    [Fact]
    public void Ausentes_sao_os_ativos_que_nenhuma_linha_achou_e_ninguem_e_desligado()
    {
        var presente = Novo("Ana Ficticia", CpfFicticio.Gerar("813000013"));
        var ausente = Novo("Bruno Ficticio", CpfFicticio.Gerar("813000014"));
        var desligado = Novo("Carla Ficticia", CpfFicticio.Gerar("813000015"));
        desligado.DefinirAdmissaoEDemissao(desligado.Admissao, Hoje.AddDays(-1));
        var desligaHoje = Novo("Duda Ficticia", CpfFicticio.Gerar("813000016"));
        desligaHoje.DefinirAdmissaoEDemissao(desligaHoje.Admissao, Hoje);

        var resultado = ImportacaoCadastro.Aplicar([Linha(4, "ANA FICTICIA")], [presente, ausente, desligado, desligaHoje], Cargos, Hoje);

        resultado.AusentesDaPlanilha.ShouldBe([ausente, desligaHoje]);
        ausente.Demissao.ShouldBeNull();
    }
}
