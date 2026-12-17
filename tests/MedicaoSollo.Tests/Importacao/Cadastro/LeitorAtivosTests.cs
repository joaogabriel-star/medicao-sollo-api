using ClosedXML.Excel;
using MedicaoSollo.Infrastructure.Importacao.Cadastro;

namespace MedicaoSollo.Tests.Importacao.Cadastro;

/// <summary>docs/04 4-B (Q41): leitura da aba ATIVOS. Planilhas sintéticas, geradas aqui; CPFs fictícios.</summary>
public class LeitorAtivosTests
{
    private const double SalarioFicticio = 87654.32;

    /// <summary>Monta um .xlsx com a aba e o cabeçalho dados (linha <paramref name="linhaCabecalho"/>).</summary>
    internal static byte[] Planilha(string aba, string[] titulos, object?[][] linhas, int linhaCabecalho = 1, string? outraAba = "VAGAS")
    {
        using var livro = new XLWorkbook();
        if (outraAba is not null)
        {
            livro.AddWorksheet(outraAba).Cell(1, 1).Value = "MAT";
        }

        var planilha = livro.AddWorksheet(aba);
        if (linhaCabecalho > 1)
        {
            planilha.Cell(1, 1).Value = "RELAÇÃO DE ATIVOS (FICTÍCIA)";
        }

        for (var c = 0; c < titulos.Length; c++)
        {
            planilha.Cell(linhaCabecalho, c + 1).Value = titulos[c];
        }

        for (var l = 0; l < linhas.Length; l++)
        {
            for (var c = 0; c < linhas[l].Length; c++)
            {
                var celula = planilha.Cell(linhaCabecalho + 1 + l, c + 1);
                switch (linhas[l][c])
                {
                    case null: break;
                    case string s: celula.Value = s; break;
                    case DateTime d: celula.Value = d; break;
                    case double n: celula.Value = n; break;
                    case int i: celula.Value = (double)i; break;
                    case long g: celula.Value = (double)g; break;
                    default: throw new ArgumentException("Tipo de célula não previsto no teste.");
                }
            }
        }

        using var fluxo = new MemoryStream();
        livro.SaveAs(fluxo);
        return fluxo.ToArray();
    }

    private static ResultadoLeituraAtivos Ler(byte[] xlsx) => LeitorAtivos.Ler(new MemoryStream(xlsx));

    [Fact]
    public void Le_por_nome_de_coluna_com_coluna_extra_e_ordem_trocada()
    {
        var cpf = CpfFicticio.Gerar("816000001");
        var xlsx = Planilha(
            "Ativos",
            ["CPF", "SALARIO", "Admissão", "OBS", "nome", "CARGO ", "MAT"],
            [
                [cpf, SalarioFicticio, new DateTime(2025, 3, 10), "qualquer", "Ana Ativos Ficticia", "Recepcionista", 1234],
                [null, null, null, null, null, null, null], // linha em branco: pulada
                [CpfFicticio.Gerar("816000002"), SalarioFicticio, "05/01/2024", null, "Bia Ativos Ficticia", "Recepcionista", "M-2"],
            ],
            linhaCabecalho: 3);

        var resultado = Ler(xlsx);

        resultado.Erro.ShouldBeNull();
        resultado.Linhas.Count.ShouldBe(2);
        resultado.Linhas[0].ShouldBe(new LinhaAtivos(4, "1234", "Ana Ativos Ficticia", "Recepcionista", new DateOnly(2025, 3, 10), false, cpf));
        resultado.Linhas[1].Linha.ShouldBe(6);
        resultado.Linhas[1].Admissao.ShouldBe(new DateOnly(2024, 1, 5));
        resultado.Linhas[1].Matricula.ShouldBe("M-2");
    }

    [Fact]
    public void Cpf_numerico_volta_com_os_zeros_e_admissao_ilegivel_e_marcada()
    {
        var cpf = CpfFicticio.SoDigitos(CpfFicticio.Gerar("016000003"));
        var xlsx = Planilha("ATIVOS", ["MAT", "NOME", "CARGO", "ADMISSAO", "SALARIO", "CPF"],
        [
            [1, "Caio Ativos Ficticio", "Recepcionista", "31/02/2024", SalarioFicticio, long.Parse(cpf)],
            [2, "Davi Ativos Ficticio", "Recepcionista", null, SalarioFicticio, null],
        ]);

        var linhas = Ler(xlsx).Linhas;

        linhas[0].Cpf.ShouldBe(cpf); // 11 dígitos, com o zero à esquerda
        linhas[0].Admissao.ShouldBeNull();
        linhas[0].AdmissaoIlegivel.ShouldBeTrue();
        linhas[1].Cpf.ShouldBeNull();
        linhas[1].AdmissaoIlegivel.ShouldBeFalse();
    }

    [Fact]
    public void Sem_a_aba_ou_sem_coluna_o_erro_diz_o_que_falta_sem_conteudo()
    {
        Ler(Planilha("Outra", ["MAT"], [], outraAba: null)).Erro!.ShouldContain("ATIVOS");

        var semCpf = Ler(Planilha("ATIVOS", ["MAT", "NOME", "CARGO", "SALARIO"], [[1, "Eva Ativos Ficticia", "Recepcionista", SalarioFicticio]]));
        semCpf.Erro!.ShouldContain("ADMISSÃO");
        semCpf.Erro!.ShouldContain("CPF");
        semCpf.Erro!.ShouldNotContain("Eva");
        semCpf.Linhas.ShouldBeEmpty();
    }

    [Fact]
    public void A_linha_lida_nao_tem_campo_de_salario()
    {
        typeof(LinhaAtivos).GetProperties().Select(p => p.Name.ToUpperInvariant())
            .ShouldNotContain(n => n.Contains("SALARIO") || n.Contains("REMUNERA") || n.Contains("VALOR"));
        LeitorAtivos.Colunas.ShouldNotContain("SALARIO");

        var linha = Ler(Planilha("ATIVOS", ["MAT", "NOME", "CARGO", "ADMISSÃO", "SALARIO", "CPF"],
            [[1, "Fábio Ativos Ficticio", "Recepcionista", new DateTime(2024, 1, 2), SalarioFicticio, CpfFicticio.Gerar("816000004")]]))
            .Linhas.Single();
        linha.ToString().ShouldNotContain("87654");
        linha.ToString().ShouldNotContain("87.654");
    }
}
