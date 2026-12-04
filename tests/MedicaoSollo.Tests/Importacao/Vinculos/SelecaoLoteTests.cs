using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;

namespace MedicaoSollo.Tests.Importacao.Vinculos;

/// <summary>Regra de seleção da confirmação em lote (docs/02 seção 3.5-A): um candidato, sem disputa, sem colaborador já confirmado.</summary>
public sealed class SelecaoLoteTests
{
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();
    private static readonly Guid C = Guid.NewGuid();

    private static LancamentoPlanilha Sugerida(int numero, params (Guid Colaborador, decimal Similaridade)[] sugestoes)
    {
        var linha = new LancamentoPlanilha { LinhaPlanilha = numero, NomeNaPlanilha = $"LINHA {numero}", NomeNormalizado = $"LINHA {numero}" };
        linha.Sugerir(sugestoes.Select(s => new SugestaoVinculo { ColaboradorId = s.Colaborador, Similaridade = s.Similaridade }));
        return linha;
    }

    private static int[] Numeros(IEnumerable<(LancamentoPlanilha Linha, Guid ColaboradorId)> confirmar) =>
        confirmar.Select(c => c.Linha.LinhaPlanilha).OrderBy(n => n).ToArray();

    [Fact]
    public void Confirma_so_as_linhas_com_similaridade_igual_ou_acima_do_minimo()
    {
        var linhas = new[] { Sugerida(1, (A, 0.85m)), Sugerida(2, (B, 0.84m)) };

        var (confirmar, ignorados) = SelecaoLote.Selecionar(linhas, 0.85m, new HashSet<Guid>());

        Numeros(confirmar).ShouldBe(new[] { 1 });
        confirmar.Single().ColaboradorId.ShouldBe(A);
        ignorados.ShouldBe(1);
    }

    [Fact]
    public void Duas_sugestoes_acima_do_minimo_deixam_a_linha_ambigua()
    {
        var linhas = new[] { Sugerida(1, (A, 0.95m), (B, 0.90m)) };

        var (confirmar, ignorados) = SelecaoLote.Selecionar(linhas, 0.85m, new HashSet<Guid>());

        confirmar.ShouldBeEmpty();
        ignorados.ShouldBe(1);
    }

    [Fact]
    public void Segunda_sugestao_abaixo_do_minimo_nao_atrapalha()
    {
        var linhas = new[] { Sugerida(1, (A, 0.95m), (B, 0.50m)) };

        var (confirmar, _) = SelecaoLote.Selecionar(linhas, 0.85m, new HashSet<Guid>());

        Numeros(confirmar).ShouldBe(new[] { 1 });
    }

    [Fact]
    public void Disputa_pelo_mesmo_colaborador_ignora_as_duas_linhas()
    {
        var linhas = new[] { Sugerida(1, (A, 0.95m)), Sugerida(2, (A, 0.90m)), Sugerida(3, (B, 0.95m)) };

        var (confirmar, ignorados) = SelecaoLote.Selecionar(linhas, 0.85m, new HashSet<Guid>());

        Numeros(confirmar).ShouldBe(new[] { 3 });
        ignorados.ShouldBe(2);
    }

    [Fact]
    public void Candidato_de_outra_linha_ambigua_tambem_conta_como_disputa()
    {
        // A linha 2 tem dois candidatos (A e C); mesmo sem ser confirmada, ela disputa A com a linha 1.
        var linhas = new[] { Sugerida(1, (A, 0.95m)), Sugerida(2, (A, 0.90m), (C, 0.90m)) };

        var (confirmar, ignorados) = SelecaoLote.Selecionar(linhas, 0.85m, new HashSet<Guid>());

        confirmar.ShouldBeEmpty();
        ignorados.ShouldBe(2);
    }

    [Fact]
    public void Colaborador_ja_confirmado_em_outra_linha_e_ignorado()
    {
        var linhas = new[] { Sugerida(1, (A, 0.99m)), Sugerida(2, (B, 0.99m)) };

        var (confirmar, ignorados) = SelecaoLote.Selecionar(linhas, 0.85m, new HashSet<Guid> { A });

        Numeros(confirmar).ShouldBe(new[] { 2 });
        ignorados.ShouldBe(1);
    }

    [Fact]
    public void Linhas_que_nao_sao_sugeridas_nao_entram_na_conta()
    {
        var confirmada = new LancamentoPlanilha { LinhaPlanilha = 9, NomeNaPlanilha = "X", NomeNormalizado = "X" };
        confirmada.VincularAutomaticamente(C);
        var semSugestao = Sugerida(8);

        var (confirmar, ignorados) = SelecaoLote.Selecionar(new[] { confirmada, semSugestao }, 0.85m, new HashSet<Guid>());

        confirmar.ShouldBeEmpty();
        ignorados.ShouldBe(0);
    }
}
