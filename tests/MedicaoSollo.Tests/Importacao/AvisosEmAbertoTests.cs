using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao;

namespace MedicaoSollo.Tests.Importacao;

/// <summary>B2 (3c-C): avisos cujo alvo já foi resolvido saem da leitura. Puros, com locais no formato do processador.</summary>
public class AvisosEmAbertoTests
{
    private static ErroImportacao Aviso(string codigo, string local) =>
        new() { Arquivo = ArquivoErroImportacao.Ponto, Local = local, Codigo = codigo, Mensagem = "Fictício." };

    private static EstadoAlvosAvisos Estado(
        int[]? linhas = null, PaginaAlvoAviso[]? paginas = null, int[]? cartoes = null) =>
        new((linhas ?? []).ToHashSet(), paginas ?? [], (cartoes ?? []).ToHashSet());

    [Fact]
    public void Nome_sem_vinculo_sai_com_a_linha_resolvida_e_fica_com_as_outras()
    {
        var avisos = new[]
        {
            Aviso("PLAN_NOME_SEM_VINCULO", "Planilha linha 11, coluna NOME"),
            Aviso("PLAN_NOME_SEM_VINCULO", "Planilha linha 12, coluna NOME"),
            Aviso("PLAN_NOME_SEM_VINCULO", "Planilha linha 110, coluna NOME"), // 11 não é 110
        };

        AvisosEmAberto.Filtrar(avisos, Estado(linhas: [11])).Select(a => a.Local).ToArray()
            .ShouldBe(new[] { "Planilha linha 12, coluna NOME", "Planilha linha 110, coluna NOME" });
    }

    [Theory]
    [InlineData(StatusVinculo.Confirmado, true)]
    [InlineData(StatusVinculo.Descartado, true)]
    [InlineData(StatusVinculo.Sugerido, false)]
    [InlineData(StatusVinculo.SemSugestao, false)]
    public void Pagina_sem_dono_sai_quando_a_pagina_foi_confirmada_ou_descartada(StatusVinculo status, bool resolvido)
    {
        // A página 302 está no meio do item 301-303.
        AvisosEmAberto.Resolvido(Aviso("PONTO_PAGINA_SEM_DONO", "Ponto pág. 302"),
            Estado(paginas: [new PaginaAlvoAviso(301, 303, status, false)])).ShouldBe(resolvido);
    }

    [Fact]
    public void Cpf_sem_posto_sai_quando_o_dono_do_cartao_foi_confirmado_numa_linha()
    {
        var aviso = Aviso("PONTO_CPF_SEM_POSTO", "Ponto pág. 40");

        AvisosEmAberto.Resolvido(aviso, Estado(cartoes: [40])).ShouldBeTrue();
        AvisosEmAberto.Resolvido(aviso, Estado(cartoes: [41])).ShouldBeFalse();
    }

    [Theory]
    [InlineData(StatusVinculo.Confirmado, false, false)] // continua confirmada e sem dia
    [InlineData(StatusVinculo.Confirmado, true, true)]   // ligada a um dia (PUT da T03)
    [InlineData(StatusVinculo.Descartado, false, true)]
    [InlineData(StatusVinculo.SemSugestao, false, true)] // devolvida (B6)
    public void Anexo_sem_ocorrencia_sai_quando_a_pagina_foi_ligada_ou_deixou_de_ser_confirmada(
        StatusVinculo status, bool ligada, bool resolvido)
    {
        AvisosEmAberto.Resolvido(Aviso("ANEXO_SEM_OCORRENCIA", "Ponto pág. 50"),
            Estado(paginas: [new PaginaAlvoAviso(50, 50, status, ligada)])).ShouldBe(resolvido);
    }

    [Fact]
    public void Na_duvida_o_aviso_fica()
    {
        var estado = Estado(linhas: [11], paginas: [new PaginaAlvoAviso(300, 300, StatusVinculo.Descartado, false)], cartoes: [300]);

        AvisosEmAberto.Resolvido(Aviso("PONTO_PAGINA_SEM_DONO", "Ponto pág. 999"), estado).ShouldBeFalse(); // página que não existe mais
        AvisosEmAberto.Resolvido(Aviso("PLAN_NOME_SEM_VINCULO", "Planilha"), estado).ShouldBeFalse();       // local fora do formato
        AvisosEmAberto.Resolvido(Aviso("PLAN_CARGO_DESCONHECIDO", "Planilha linha 11, coluna CARGO"), estado).ShouldBeFalse();
        AvisosEmAberto.Resolvido(Aviso("PONTO_SEM_ASSINATURA", "Ponto pág. 300"), estado).ShouldBeFalse();
    }
}
