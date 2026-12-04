using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;

namespace MedicaoSollo.Tests.Importacao.Vinculos;

/// <summary>Dono sugerido das páginas anexas (docs/02 seção 3.5-A, revisão de 03/12). Textos e CPFs fictícios (D8).</summary>
public sealed class VinculadorPaginasTests
{
    private static readonly CandidatoColaborador Alfa = new(Guid.NewGuid(), "ALFA FICTICIA DE TESTE M.", "111.222.333-XX", [], []);
    private static readonly CandidatoColaborador Beta = new(Guid.NewGuid(), "BETA EXEMPLAR DOS TESTES R.", "444.555.666-XX", [], []);
    private static readonly CandidatoColaborador Gama = new(Guid.NewGuid(), "GAMA FICTICIO DE TESTE S.", "777.888.999-XX", [], []);
    private static readonly CandidatoColaborador[] Candidatos = [Alfa, Beta, Gama];

    // Cartões nas págs. 1 a 3, documentos depois (como em agosto): a regra da posição não se aplica.
    private static readonly CartaoComDono[] Cartoes = [new(1, Alfa.Id), new(2, Beta.Id), new(3, Gama.Id)];

    /// <summary>Texto como o leitor entrega: limpo (maiúsculas, sem pontuação) e com espaço nas pontas.</summary>
    private static PaginaNaoCartao Pagina(int numero, string texto, params string[] cpfs) =>
        new(numero, texto.Length > 0, cpfs, texto.Length > 0 ? $" {texto} " : " ");

    private static readonly PaginaNaoCartao[] Paginas =
    [
        Pagina(274, "ATESTADO MEDICO PACIENTE PORTADOR DO CPF 111 222 333 XX", "111.222.333-XX"),
        Pagina(275, "CONTINUACAO DO ATESTADO DE ALFA FICTICIA DE TESTE M REPOUSO DE DOIS DIAS"),
        Pagina(276, "DECLARO QUE BETA COMPARECEU A CONSULTA SOBRENOME TESTES"),
        Pagina(277, "LISTA COM ALFA FICTICIA DE TESTE M E GAMA FICTICIO DE TESTE S"),
        Pagina(278, ""),
        Pagina(279, "DOCUMENTO DE OUTRA PESSOA CPF 000 000 000 XX", "000.000.000-XX"),
    ];

    private static ResultadoVinculoPaginas Sugerir() => VinculadorPaginas.Sugerir(Paginas, Cartoes, Candidatos);

    private static SugestaoPagina Da(ResultadoVinculoPaginas r, int pagina) => r.Paginas.Single(p => p.Pagina == pagina);

    [Fact]
    public void Cpf_no_texto_vence()
    {
        var p = Da(Sugerir(), 274);

        p.ColaboradorId.ShouldBe(Alfa.Id);
        p.Origem.ShouldBe(OrigemSugestao.Cpf);
    }

    [Fact]
    public void Nome_completo_no_texto()
    {
        var p = Da(Sugerir(), 275);

        p.ColaboradorId.ShouldBe(Alfa.Id);
        p.Origem.ShouldBe(OrigemSugestao.Nome);
    }

    [Fact]
    public void Primeiro_e_ultimo_nome_como_palavras_inteiras()
    {
        var p = Da(Sugerir(), 276);

        p.ColaboradorId.ShouldBe(Beta.Id);
        p.Origem.ShouldBe(OrigemSugestao.NomeParcial);
    }

    [Fact]
    public void Dois_candidatos_ou_nenhum_ficam_sem_sugestao()
    {
        var r = Sugerir();

        Da(r, 277).ColaboradorId.ShouldBeNull();
        Da(r, 277).Ambigua.ShouldBeTrue();
        Da(r, 278).ColaboradorId.ShouldBeNull(); // sem texto (scan)
        Da(r, 278).TemTexto.ShouldBeFalse();
        Da(r, 279).ColaboradorId.ShouldBeNull(); // CPF de quem não tem cartão
        Da(r, 279).Ambigua.ShouldBeFalse();
    }

    [Fact]
    public void Paginas_seguidas_do_mesmo_dono_viram_um_item_com_a_origem_mais_confiavel()
    {
        var itens = Sugerir().Itens;

        itens.Select(i => (i.PaginaInicial, i.PaginaFinal)).ToArray()
            .ShouldBe(new[] { (274, 275), (276, 276), (277, 277), (278, 278), (279, 279) });
        itens[0].ColaboradorSugeridoId.ShouldBe(Alfa.Id);
        itens[0].Origem.ShouldBe(OrigemSugestao.Cpf);
    }

    [Fact]
    public void Pagina_sem_dono_gera_aviso_so_com_o_numero()
    {
        var avisos = Sugerir().Avisos;

        avisos.Select(a => a.Pagina).ToArray().ShouldBe(new int?[] { 277, 278, 279 });
        avisos.ShouldAllBe(a => a.Codigo == CodigosAvisoPonto.PaginaSemDono);
        avisos[0].Mensagem.ShouldBe("Pág. 277: página sem dono identificado; escolha o colaborador na T03.");
    }

    [Fact]
    public void Pagina_entre_dois_cartoes_fica_com_o_dono_do_anterior()
    {
        var r = VinculadorPaginas.Sugerir([Pagina(2, "")], [new(1, Alfa.Id), new(3, Beta.Id)], Candidatos);

        var p = r.Paginas.Single();
        p.ColaboradorId.ShouldBe(Alfa.Id);
        p.Origem.ShouldBe(OrigemSugestao.Posicao);
    }

    [Fact]
    public void Item_vira_pagina_anexa_sugerida()
    {
        var competencia = Guid.NewGuid();
        var arquivo = Guid.NewGuid();

        var entidade = Sugerir().Itens[0].Criar(competencia, arquivo);

        entidade.Status.ShouldBe(StatusVinculo.Sugerido);
        entidade.PaginaInicial.ShouldBe(274);
        entidade.PaginaFinal.ShouldBe(275);
        entidade.ColaboradorSugeridoId.ShouldBe(Alfa.Id);
        entidade.OrigemSugestao.ShouldBe(OrigemSugestao.Cpf);
    }
}
