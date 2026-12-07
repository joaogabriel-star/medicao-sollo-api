using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;

namespace MedicaoSollo.Tests.Importacao.Vinculos;

/// <summary>Vínculo linha da planilha → colaborador (docs/02 seção 3.5-A). Nomes e CPFs fictícios (D8).</summary>
public sealed class VinculadorPlanilhaTests
{
    private static readonly CandidatoColaborador Alfa = new(Guid.NewGuid(), "ALFA FICTICIA DE TESTE M.", "111.222.333-XX", ["00123"], []);
    private static readonly CandidatoColaborador Beta = new(Guid.NewGuid(), "BETA EXEMPLAR DOS TESTES R.", "444.555.666-XX", ["456"], ["BETA E. DOS TESTES"]);
    private static readonly CandidatoColaborador Gama = new(Guid.NewGuid(), "GAMA FICTICIO DE TESTE S.", "777.888.999-XX", [], []);

    private static readonly Cargo[] Cargos =
    [
        new(Guid.Empty, "Recepcionista", ["RECEPCIONISTA"], null),
        new(Guid.Empty, "Assistente Administrativo I", ["ASSISTENTE ADMINISTRATIVO I", "ASS. ADMINISTRATIVO"], null),
    ];

    private static LinhaPlanilhaLida Linha(int linha, string nome, string? matricula = null, string? cargo = "RECEPCIONISTA") =>
        new(linha, nome, matricula, cargo, null, null, null, null, null, null, null, null, null, null, null,
            new ValoresCalculadosSollo(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null));

    private static ResultadoVinculoPlanilha Vincular(params LinhaPlanilhaLida[] linhas) =>
        VinculadorPlanilha.Vincular(linhas, [Alfa, Beta, Gama], Cargos);

    [Fact]
    public void Nome_identico_confirma_sozinho()
    {
        var v = Vincular(Linha(2, "alfa  fictícia de teste m.")).Vinculos.Single();

        v.Status.ShouldBe(StatusVinculo.Confirmado);
        v.ColaboradorId.ShouldBe(Alfa.Id);
        v.Criterio.ShouldBe(CriterioVinculo.NomeIdentico);
    }

    [Theory]
    [InlineData("ALFA FICTICIA DE TESTE M")]   // sem o ponto da inicial
    [InlineData("ALFA FICTICIA-DE TESTE M.")]  // hífen
    [InlineData("ALFA, FICTICIA DE TESTE M")]  // vírgula
    [InlineData("ALFA FICTICIA DE TES'TE M")]  // apóstrofo
    public void Pontuacao_e_ignorada_na_comparacao_do_nome(string nome)
    {
        var v = Vincular(Linha(2, nome)).Vinculos.Single();

        v.Status.ShouldBe(StatusVinculo.Confirmado);
        v.ColaboradorId.ShouldBe(Alfa.Id);
    }

    [Fact]
    public void Homonimos_que_so_diferem_na_pontuacao_continuam_protegidos()
    {
        var outraAlfa = Alfa with { Id = Guid.NewGuid(), Nome = "ALFA FICTICIA DE TESTE M", Cpf = "999.000.111-XX" };
        var v = VinculadorPlanilha.Vincular([Linha(2, "ALFA FICTICIA DE TESTE M.")], [Alfa, outraAlfa], Cargos).Vinculos.Single();

        v.Status.ShouldBe(StatusVinculo.Sugerido);
        v.Sugestoes.Count.ShouldBe(2);
    }

    [Fact]
    public void Corte_de_similaridade_e_parametro()
    {
        var linha = Linha(2, "ALFA FICTICIA DE T.");

        VinculadorPlanilha.Vincular([linha], [Alfa], Cargos).Vinculos.Single().Status.ShouldBe(StatusVinculo.Sugerido);
        VinculadorPlanilha.Vincular([linha], [Alfa], Cargos, corteSimilaridade: 0.99).Vinculos.Single().Status
            .ShouldBe(StatusVinculo.SemSugestao);
    }

    [Fact]
    public void Nome_alternativo_confirmado_confirma_sozinho() =>
        Vincular(Linha(2, "BETA E. DOS TESTES")).Vinculos.Single().ColaboradorId.ShouldBe(Beta.Id);

    [Fact]
    public void Matricula_igual_so_sugere_mesmo_sem_zeros_a_esquerda()
    {
        var v = Vincular(Linha(2, "NOME BEM DIFERENTE", matricula: "123")).Vinculos.Single();

        v.Status.ShouldBe(StatusVinculo.Sugerido);
        v.Criterio.ShouldBe(CriterioVinculo.Matricula);
        v.ColaboradorId.ShouldBe(Alfa.Id);
    }

    [Fact]
    public void Nome_parecido_sugere_com_a_similaridade()
    {
        var v = Vincular(Linha(2, "ALFA FICTICIA DE T.")).Vinculos.Single();

        v.Status.ShouldBe(StatusVinculo.Sugerido);
        v.Criterio.ShouldBe(CriterioVinculo.Similaridade);
        v.ColaboradorId.ShouldBe(Alfa.Id);
        v.Sugestoes[0].Similaridade.ShouldBeGreaterThanOrEqualTo(0.85m);
        v.Sugestoes[0].Similaridade.ShouldBeLessThan(1m);
    }

    [Fact]
    public void Nome_sem_parecido_fica_sem_sugestao()
    {
        var v = Vincular(Linha(2, "ZETA OUTRA PESSOA K.")).Vinculos.Single();

        v.Status.ShouldBe(StatusVinculo.SemSugestao);
        v.ColaboradorId.ShouldBeNull();
        v.Sugestoes.ShouldBeEmpty();
    }

    [Fact]
    public void Nome_repetido_na_planilha_nao_confirma_nenhuma_das_linhas()
    {
        var r = Vincular(Linha(2, Alfa.Nome), Linha(3, Alfa.Nome));

        r.Vinculos.ShouldAllBe(v => v.Status == StatusVinculo.Sugerido && v.ColaboradorId == Alfa.Id);
    }

    [Fact]
    public void Homonimos_viram_sugestao_com_os_dois()
    {
        var outraAlfa = Alfa with { Id = Guid.NewGuid(), Cpf = "999.000.111-XX" };
        var v = VinculadorPlanilha.Vincular([Linha(2, Alfa.Nome)], [Alfa, outraAlfa], Cargos).Vinculos.Single();

        v.Status.ShouldBe(StatusVinculo.Sugerido);
        v.Sugestoes.Select(s => s.ColaboradorId).ToHashSet().SetEquals([Alfa.Id, outraAlfa.Id]).ShouldBeTrue();
    }

    [Fact]
    public void Cargo_sem_correspondencia_gera_aviso_com_a_grafia()
    {
        var r = Vincular(Linha(20, Alfa.Nome, cargo: "ASS. ADM"), Linha(21, Beta.Nome, cargo: "ass. administrativo"));

        r.Vinculos.Select(v => v.CargoReconhecido).ToArray().ShouldBe(new[] { false, true });
        var aviso = r.Avisos.Single(a => a.Codigo == CodigosAvisoPlanilha.CargoDesconhecido);
        aviso.Linha.ShouldBe(20);
        aviso.Mensagem.ShouldBe("Linha 20: o cargo 'ASS. ADM' não corresponde a nenhum cargo nem alias. A linha fica fora do cálculo até ser corrigida.");
    }

    [Fact]
    public void Linhas_nao_confirmadas_geram_aviso_sem_o_nome()
    {
        var r = Vincular(Linha(2, Alfa.Nome), Linha(3, "ALFA FICTICIA DE T."), Linha(4, "ZETA OUTRA PESSOA K."));

        var avisos = r.Avisos.Where(a => a.Codigo == CodigosAvisoPlanilha.NomeSemVinculo).ToList();
        avisos.Select(a => a.Linha).ToArray().ShouldBe(new int?[] { 3, 4 });
        avisos[0].Mensagem.ShouldBe("Linha 3: nome sem correspondência exata no ponto; há sugestão. Confirme o vínculo na T03. " +
                                    "A linha fica fora do cálculo até o vínculo ser confirmado.");
        avisos[1].Mensagem.ShouldBe("Linha 4: sem colaborador correspondente no ponto. Escolha o colaborador na T03. " +
                                    "A linha fica fora do cálculo até o vínculo ser confirmado.");
        r.Avisos.ShouldAllBe(a => !a.Mensagem.Contains("ALFA") && !a.Mensagem.Contains("ZETA"));
    }

    [Fact]
    public void Resultado_e_aplicado_na_entidade()
    {
        var r = Vincular(Linha(2, Alfa.Nome), Linha(3, "ALFA FICTICIA DE T."));
        var confirmada = new LancamentoPlanilha();
        var sugerida = new LancamentoPlanilha();

        r.Vinculos[0].AplicarEm(confirmada);
        r.Vinculos[1].AplicarEm(sugerida);

        confirmada.StatusVinculo.ShouldBe(StatusVinculo.Confirmado);
        sugerida.StatusVinculo.ShouldBe(StatusVinculo.Sugerido);
        sugerida.Sugestoes.ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("00123", "123")]
    [InlineData("123", "123")]
    [InlineData("A-77", "77")]
    [InlineData("000", "0")]
    [InlineData("ABC", "ABC")]
    [InlineData("  ", null)]
    public void Chave_da_matricula(string matricula, string? chave) =>
        VinculadorPlanilha.ChaveMatricula(matricula).ShouldBe(chave);
}
