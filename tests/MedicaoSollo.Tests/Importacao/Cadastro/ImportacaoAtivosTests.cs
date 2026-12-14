using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Infrastructure.Importacao.Cadastro;

namespace MedicaoSollo.Tests.Importacao.Cadastro;

/// <summary>docs/04 4-B (Q41): regra da importação ATIVOS. Dados fictícios.</summary>
public class ImportacaoAtivosTests
{
    private static readonly Guid Contrato = Guid.NewGuid();
    private static readonly DateOnly Hoje = new(2026, 12, 15);
    private static readonly Cargo Recepcionista = new(Contrato, "Recepcionista", null, null);
    private static readonly Cargo Tecnico = new(Contrato, "Técnico em Secretariado", ["TEC SECRETARIADO"], null);
    private static readonly Cargo[] Cargos = [Recepcionista, Tecnico];

    private static string Cpf(int n) => CpfFicticio.Gerar($"8169{n:00}000");

    private static LinhaAtivos Linha(int linha, string? cpf, string? cargo = "Recepcionista", string? nome = "Nome Ficticio",
        string? matricula = null, DateOnly? admissao = null, bool ilegivel = false) =>
        new(linha, matricula, nome, cargo, admissao ?? (ilegivel ? (DateOnly?)null : new DateOnly(2025, 2, 3)), ilegivel, cpf);

    private static Colaborador Existente(string cpf, string? matricula = null, Cargo? cargo = null, DateOnly? demissao = null)
    {
        var c = new Colaborador(Contrato, cpf, "Existente Ficticio", new DateOnly(2025, 2, 3));
        if (matricula is not null)
        {
            c.RegistrarMatricula(matricula);
        }

        c.DefinirCargo((cargo ?? Recepcionista).Id);
        c.DefinirAdmissaoEDemissao(c.Admissao, demissao);
        return c;
    }

    private static ResultadoImportacaoAtivos Aplicar(IReadOnlyList<LinhaAtivos> linhas, params Colaborador[] colaboradores) =>
        ImportacaoAtivos.Aplicar(linhas, colaboradores, Cargos, Contrato, Hoje);

    [Fact]
    public void Cria_por_cpf_novo_com_cargo_sem_diferenciar_maiusculas_e_espacos()
    {
        var r = Aplicar([Linha(2, Cpf(1), cargo: "  tec   secretariado ", nome: "Gil Ativos Ficticio", matricula: "77")]);

        var criado = r.Criados.Single();
        criado.Linha.ShouldBe(2);
        criado.Colaborador.Cpf.ShouldBe(Cpf(1));
        criado.Colaborador.Nome.ShouldBe("Gil Ativos Ficticio");
        criado.Colaborador.CargoAtualId.ShouldBe(Tecnico.Id);
        criado.Colaborador.Matriculas.ShouldBe(["77"]);
        criado.Colaborador.Admissao.ShouldBe(new DateOnly(2025, 2, 3));
        criado.Colaborador.Demissao.ShouldBeNull();
        r.Rejeitadas.ShouldBeEmpty();
    }

    [Fact]
    public void Atualiza_matricula_cargo_e_admissao_sem_mudar_nome_nem_status()
    {
        var existente = Existente(Cpf(2), matricula: "10", demissao: new DateOnly(2026, 12, 31));
        var semMudanca = Existente(Cpf(3), matricula: "30");

        // CPF sem pontuação também acha o cadastro.
        var r = Aplicar(
            [
                Linha(2, CpfFicticio.SoDigitos(Cpf(2)), cargo: "Técnico em Secretariado", nome: "Outro Nome", matricula: "11", admissao: new DateOnly(2025, 1, 1)),
                Linha(3, Cpf(3), matricula: "30"),
            ],
            existente, semMudanca);

        r.Criados.ShouldBeEmpty();
        r.SemMudanca.ShouldBe(1);
        var atualizado = r.Atualizados.Single();
        atualizado.Campos.ShouldBe(["matricula", "cargo", "admissao"]);
        existente.Nome.ShouldBe("Existente Ficticio");
        existente.Matriculas.ShouldBe(["11", "10"]);
        existente.CargoAtualId.ShouldBe(Tecnico.Id);
        existente.Admissao.ShouldBe(new DateOnly(2025, 1, 1));
        existente.Demissao.ShouldBe(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public void Rejeita_cpf_invalido_cargo_desconhecido_repetida_admissao_e_nome_sem_dados_pessoais()
    {
        var r = Aplicar(
        [
            Linha(2, null),
            Linha(3, CpfFicticio.ComDigitoErrado(Cpf(4))),
            Linha(4, "111.111.111-11"),
            Linha(5, Cpf(5), cargo: "Astronauta"),
            Linha(6, Cpf(6), cargo: null),
            Linha(7, Cpf(7)),
            Linha(8, Cpf(7), nome: "Repetida"),
            Linha(9, Cpf(8), ilegivel: true),
            Linha(10, Cpf(9), nome: "  "),
            Linha(11, Cpf(10), nome: new string('x', 201)),
        ]);

        r.Rejeitadas.ShouldBe(
        [
            new LinhaRejeitada(2, MotivosRejeicaoAtivos.CpfInvalido),
            new LinhaRejeitada(3, MotivosRejeicaoAtivos.CpfInvalido),
            new LinhaRejeitada(4, MotivosRejeicaoAtivos.CpfInvalido),
            new LinhaRejeitada(5, MotivosRejeicaoAtivos.CargoDesconhecido),
            new LinhaRejeitada(6, MotivosRejeicaoAtivos.CargoDesconhecido),
            new LinhaRejeitada(8, MotivosRejeicaoAtivos.LinhaRepetida),
            new LinhaRejeitada(9, MotivosRejeicaoAtivos.AdmissaoInvalida),
            new LinhaRejeitada(10, MotivosRejeicaoAtivos.NomeInvalido),
            new LinhaRejeitada(11, MotivosRejeicaoAtivos.NomeInvalido),
        ]);
        r.Criados.Select(c => c.Linha).ShouldBe([7]); // a primeira das repetidas vale
    }

    [Fact]
    public void Novo_sem_admissao_e_rejeitado_mas_existente_sem_admissao_so_nao_muda_a_data()
    {
        var existente = Existente(Cpf(11), matricula: "5");
        var linhas = new[]
        {
            new LinhaAtivos(2, "5", "X", "Recepcionista", null, false, Cpf(11)),
            new LinhaAtivos(3, "6", "Novo Ficticio", "Recepcionista", null, false, Cpf(12)),
        };

        var r = Aplicar(linhas, existente);

        r.SemMudanca.ShouldBe(1);
        existente.Admissao.ShouldBe(new DateOnly(2025, 2, 3));
        r.Rejeitadas.ShouldBe([new LinhaRejeitada(3, MotivosRejeicaoAtivos.AdmissaoInvalida)]);
    }

    [Fact]
    public void Admissao_depois_do_desligamento_fica_como_estava()
    {
        var existente = Existente(Cpf(13), demissao: new DateOnly(2025, 6, 30));
        var r = Aplicar([Linha(2, Cpf(13), admissao: new DateOnly(2025, 7, 1))], existente);

        r.SemMudanca.ShouldBe(1);
        existente.Admissao.ShouldBe(new DateOnly(2025, 2, 3));
    }

    [Fact]
    public void Ausentes_sao_os_ativos_fora_da_planilha_e_ninguem_e_desligado()
    {
        var naPlanilhaRejeitado = Existente(Cpf(14));
        var ausente = Existente(Cpf(15));
        var desligadoAntes = Existente(Cpf(16), demissao: new DateOnly(2026, 11, 30));
        var desligaDepois = Existente(Cpf(17), demissao: new DateOnly(2026, 12, 20));

        var r = Aplicar([Linha(2, Cpf(14), cargo: "Astronauta")], naPlanilhaRejeitado, ausente, desligadoAntes, desligaDepois);

        r.AusentesDaPlanilha.ShouldBe([ausente, desligaDepois], ignoreOrder: true);
        ausente.Demissao.ShouldBeNull();
        desligaDepois.Demissao.ShouldBe(new DateOnly(2026, 12, 20));
    }

    [Fact]
    public void Colaborador_de_outro_contrato_nao_e_achado_nem_ausente()
    {
        var deOutro = new Colaborador(Guid.NewGuid(), Cpf(18), "Outro Contrato Ficticio", new DateOnly(2025, 1, 1));
        var r = Aplicar([Linha(2, Cpf(18))], deOutro);

        r.Criados.Single().Colaborador.ContratoId.ShouldBe(Contrato);
        r.AusentesDaPlanilha.ShouldBeEmpty();
    }
}
