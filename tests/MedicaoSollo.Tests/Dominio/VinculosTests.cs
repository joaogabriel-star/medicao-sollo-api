using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>Vínculos da seção 3.5-A do docs/02: linha da planilha, página anexa e nomes alternativos. Dados fictícios.</summary>
public sealed class VinculosTests
{
    private static readonly Guid Fiscal = Guid.NewGuid();
    private static readonly DateTimeOffset Agora = new(2026, 12, 4, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Linha_nova_comeca_sem_sugestao()
    {
        var linha = new LancamentoPlanilha();

        linha.StatusVinculo.ShouldBe(StatusVinculo.SemSugestao);
        linha.ColaboradorId.ShouldBeNull();
        linha.Sugestoes.ShouldBeEmpty();
    }

    [Fact]
    public void Sugestoes_ficam_ordenadas_e_limitadas_a_tres()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var linha = new LancamentoPlanilha();

        linha.Sugerir([
            new SugestaoVinculo { ColaboradorId = Guid.NewGuid(), Similaridade = 0.86m },
            new SugestaoVinculo { ColaboradorId = a, Similaridade = 0.97m },
            new SugestaoVinculo { ColaboradorId = Guid.NewGuid(), Similaridade = 0.85m },
            new SugestaoVinculo { ColaboradorId = b, Similaridade = 0.90m },
        ]);

        linha.StatusVinculo.ShouldBe(StatusVinculo.Sugerido);
        linha.ColaboradorId.ShouldBe(a); // o mais parecido
        linha.Sugestoes.Select(s => s.Similaridade).ToArray().ShouldBe(new[] { 0.97m, 0.90m, 0.86m });
    }

    [Fact]
    public void Sem_candidatos_fica_sem_sugestao()
    {
        var linha = new LancamentoPlanilha();
        linha.Sugerir([]);

        linha.StatusVinculo.ShouldBe(StatusVinculo.SemSugestao);
        linha.ColaboradorId.ShouldBeNull();
    }

    [Fact]
    public void Similaridade_fora_de_0_a_1_e_recusada() =>
        Should.Throw<ExcecaoDominio>(() =>
            new LancamentoPlanilha().Sugerir([new SugestaoVinculo { ColaboradorId = Guid.NewGuid(), Similaridade = 1.2m }]));

    [Fact]
    public void Vinculo_automatico_confirma_sem_autor()
    {
        var colaborador = Guid.NewGuid();
        var linha = new LancamentoPlanilha();
        linha.Sugerir([new SugestaoVinculo { ColaboradorId = Guid.NewGuid(), Similaridade = 0.9m }]);

        linha.VincularAutomaticamente(colaborador);

        linha.StatusVinculo.ShouldBe(StatusVinculo.Confirmado);
        linha.ColaboradorId.ShouldBe(colaborador);
        linha.Sugestoes.ShouldBeEmpty();
        linha.ConfirmadoPorId.ShouldBeNull();
    }

    [Fact]
    public void Confirmacao_da_fiscalizacao_guarda_autor_e_data()
    {
        var colaborador = Guid.NewGuid();
        var linha = new LancamentoPlanilha();

        linha.Confirmar(colaborador, Fiscal, Agora);

        linha.StatusVinculo.ShouldBe(StatusVinculo.Confirmado);
        linha.ColaboradorId.ShouldBe(colaborador);
        linha.ConfirmadoPorId.ShouldBe(Fiscal);
        linha.ConfirmadoEm.ShouldBe(Agora);
    }

    [Fact]
    public void Nome_alternativo_e_normalizado_e_nao_repete()
    {
        var colaborador = new Colaborador(Guid.NewGuid(), "111.222.333-XX", "Alfa Fictícia de Teste M.", new DateOnly(2025, 1, 10));

        colaborador.RegistrarNomeAlternativo("  alfa  ficticia teste m ");
        colaborador.RegistrarNomeAlternativo("ALFA FICTICIA TESTE M");     // repetido
        colaborador.RegistrarNomeAlternativo("ALFA FICTÍCIA DE TESTE M."); // é o próprio nome
        colaborador.RegistrarNomeAlternativo("   ");                       // vazio

        colaborador.NomesAlternativos.ToArray().ShouldBe(new[] { "ALFA FICTICIA TESTE M" });
        colaborador.TemNome("Alfa Ficticia Teste M").ShouldBeTrue();
        colaborador.TemNome("alfa fictícia de teste m.").ShouldBeTrue();
        colaborador.TemNome("BETA EXEMPLAR").ShouldBeFalse();
    }

    [Theory]
    [InlineData("Alfa Fictícia-de Teste M.", "ALFA FICTICIA DE TESTE M")]
    [InlineData("  alfa,  d'ávila  ", "ALFA DAVILA")]
    [InlineData("ALFA F. DE TESTE", "ALFA F DE TESTE")]
    [InlineData("", "")]
    public void Nome_e_normalizado_sem_pontuacao(string nome, string esperado) =>
        TextoNormalizado.NormalizarNome(nome).ShouldBe(esperado);

    [Fact]
    public void Nome_alternativo_e_gravado_sem_pontuacao()
    {
        var colaborador = new Colaborador(Guid.NewGuid(), "111.222.333-XX", "Alfa Fictícia de Teste M.", new DateOnly(2025, 1, 10));

        colaborador.RegistrarNomeAlternativo("ALFA F. DE TESTE");
        colaborador.RegistrarNomeAlternativo("ALFA FICTICIA DE TESTE M"); // só difere do nome na pontuação: é o próprio nome

        colaborador.NomesAlternativos.ToArray().ShouldBe(new[] { "ALFA F DE TESTE" });
        colaborador.TemNome("alfa f de teste").ShouldBeTrue();
    }

    [Fact]
    public void Pagina_anexa_exige_intervalo_valido()
    {
        Should.Throw<ExcecaoDominio>(() => new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 0, 1));
        Should.Throw<ExcecaoDominio>(() => new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 5, 4));
        new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 274, 276).Paginas.ToArray().ShouldBe(new[] { 274, 275, 276 });
    }

    [Fact]
    public void Pagina_sugerida_e_confirmada_guarda_a_sugestao_e_a_decisao()
    {
        var sugerido = Guid.NewGuid();
        var escolhido = Guid.NewGuid();
        var pagina = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 300, 300);
        pagina.Status.ShouldBe(StatusVinculo.SemSugestao);

        pagina.Sugerir(sugerido, OrigemSugestao.Cpf);
        pagina.Status.ShouldBe(StatusVinculo.Sugerido);

        pagina.Confirmar(escolhido, TipoAnexo.AtestadoMedico, Fiscal, Agora); // troca o colaborador

        pagina.Status.ShouldBe(StatusVinculo.Confirmado);
        pagina.ColaboradorId.ShouldBe(escolhido);
        pagina.ColaboradorSugeridoId.ShouldBe(sugerido);
        pagina.OrigemSugestao.ShouldBe(OrigemSugestao.Cpf);
        pagina.TipoAnexo.ShouldBe(TipoAnexo.AtestadoMedico);
        pagina.DecididoPorId.ShouldBe(Fiscal);
    }

    [Fact]
    public void Decisao_sobrevive_ao_reprocessamento()
    {
        var colaborador = Guid.NewGuid();
        var antes = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 310, 310);
        antes.Confirmar(colaborador, TipoAnexo.AtestadoMedico, Fiscal, Agora);
        var decisao = new DecisaoPaginaAnexa(Guid.NewGuid(), new string('a', 64), 310);
        decisao.Registrar(antes);

        var depois = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 310, 310); // recriada pelo novo processamento
        depois.Reaplicar(decisao);

        depois.Status.ShouldBe(StatusVinculo.Confirmado);
        depois.ColaboradorId.ShouldBe(colaborador);
        depois.TipoAnexo.ShouldBe(TipoAnexo.AtestadoMedico);
        depois.DecididoEm.ShouldBe(Agora);
    }

    [Fact]
    public void Descarte_tambem_sobrevive_ao_reprocessamento()
    {
        var antes = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 320, 320);
        antes.Sugerir(Guid.NewGuid(), OrigemSugestao.NomeParcial);
        antes.Descartar(Fiscal, Agora);
        var decisao = new DecisaoPaginaAnexa(Guid.NewGuid(), new string('b', 64), 320);
        decisao.Registrar(antes);

        var depois = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 320, 320);
        depois.Reaplicar(decisao);

        decisao.Descartada.ShouldBeTrue();
        depois.Status.ShouldBe(StatusVinculo.Descartado);
        depois.ColaboradorId.ShouldBeNull();
    }

    [Fact]
    public void Nao_registra_decisao_de_pagina_pendente()
    {
        var pagina = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 330, 330);
        pagina.Sugerir(Guid.NewGuid(), OrigemSugestao.Nome);

        Should.Throw<ExcecaoDominio>(() => new DecisaoPaginaAnexa(Guid.NewGuid(), new string('c', 64), 330).Registrar(pagina));
    }
}
