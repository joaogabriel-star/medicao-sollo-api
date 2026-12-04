using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using static MedicaoSollo.Tests.Importacao.Planilha.GeradorPlanilhaFicticia;

namespace MedicaoSollo.Tests.Importacao.Planilha;

public sealed class LeitorPlanilhaTests
{
    private static readonly MesCompetencia Agosto = MesCompetencia.De(2026, 8);

    private static ResultadoLeituraPlanilha Ler(bool comCabecalho = true, string? semColuna = null)
    {
        using var xlsx = Gerar(comCabecalho, semColuna);
        return LeitorPlanilha.Ler(xlsx, Agosto);
    }

    private static LinhaPlanilhaLida Linha(ResultadoLeituraPlanilha r, int linha) => r.Linhas.Single(l => l.Linha == linha);

    [Fact]
    public void Acha_aba_cabecalho_e_linhas_de_colaborador_pelos_titulos()
    {
        var r = Ler();

        r.Sucesso.ShouldBeTrue();
        r.Aba.ShouldBe("Medição Teste");
        r.LinhaCabecalho.ShouldBe(3);
        r.Linhas.Select(l => l.Linha).ToArray().ShouldBe(new[] { 4, 5, 6, 8 }); // 7 vazia e 9 de totais ficam fora
    }

    [Fact]
    public void Le_cadastro_e_lancamentos_como_vieram()
    {
        var beta = Linha(Ler(), 5);

        beta.Nome.ShouldBe(NomeBeta);
        beta.Cargo.ShouldBe("TEC SECRETARIADO");
        beta.Matricula.ShouldBe("A-77");
        beta.Admissao.ShouldBe(new DateOnly(2026, 8, 5)); // veio como texto "05/08/2026"
        beta.Demissao.ShouldBeNull();
        beta.FaltaDias.ShouldBe(2m);
        beta.FaltaHoras.ShouldBeNull();
        beta.Cobertura.ShouldBe(1m);
        beta.Observacao.ShouldBe(ObservacaoBeta);
        beta.MesReferencia.ShouldBe(new DateOnly(2026, 8, 1));
    }

    [Fact]
    public void Matricula_numerica_vira_texto_sem_casas_decimais() =>
        Linha(Ler(), 4).Matricula.ShouldBe("123");

    [Fact]
    public void Colunas_calculadas_pela_sollo_sao_guardadas_para_comparar()
    {
        var alfa = Linha(Ler(), 4).Calculados;

        alfa.ValorVaDia.ShouldBe(46.38m);
        alfa.TotalVa.ShouldBe(1020.36m); // "VALOR TOTAL DO VA" não se confunde com "VALOR DO VA (DIA)"
        alfa.TotalPosto.ShouldBe(5000.5m);
        alfa.SalarioBruto.ShouldBeNull(); // coluna opcional ausente nesta planilha
    }

    [Theory]
    [InlineData(4, false, null)]  // "NÃO OPTANTE " (com espaço no fim, como em agosto)
    [InlineData(5, true, "12.34")] // texto "12,34": valor do VT por dia (Q23)
    [InlineData(6, true, "15.5")]  // número 15,5
    [InlineData(8, null, null)]   // "SIM": inválido, gera aviso
    public void Optante_de_vt_segue_a_q23(int linha, bool? optante, string? valorDia)
    {
        var l = Linha(Ler(), linha);

        l.OptanteVt.ShouldBe(optante);
        l.ValorVtDia.ShouldBe(valorDia is null ? null : (decimal?)decimal.Parse(valorDia, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Valor_invalido_gera_aviso_e_a_linha_segue_sem_ele()
    {
        var r = Ler();

        Linha(r, 6).FaltaDias.ShouldBeNull();
        var aviso = r.Avisos.Single(a => a.Codigo == CodigosAvisoPlanilha.ValorInvalido && a.Linha == 6);
        aviso.Coluna.ShouldBe("FALTA (DIA)");
        aviso.Mensagem.ShouldBe("Linha 6, coluna FALTA (DIA): o valor não é número. A linha foi lida sem esse valor.");

        var vt = r.Avisos.Single(a => a.Codigo == CodigosAvisoPlanilha.ValorInvalido && a.Linha == 8);
        vt.Coluna.ShouldBe("OPTANTE DE VT (SIM OU NAO)");
    }

    [Fact]
    public void Nome_repetido_gera_aviso_com_as_linhas()
    {
        var aviso = Ler().Avisos.Single(a => a.Codigo == CodigosAvisoPlanilha.NomeDuplicado);

        aviso.Linha.ShouldBe(4);
        aviso.Mensagem.ShouldBe("Linhas 4 e 8 têm o mesmo nome. Confira o vínculo de cada uma.");
    }

    [Fact]
    public void Demissao_fora_da_competencia_gera_aviso()
    {
        var aviso = Ler().Avisos.Single(a => a.Codigo == CodigosAvisoPlanilha.DataForaCompetencia);

        aviso.Linha.ShouldBe(6);
        aviso.Mensagem.ShouldBe("Linha 6: demissão em 05/09/2026, fora de 08/2026.");
    }

    [Fact]
    public void Avisos_nao_citam_conteudo_das_celulas()
    {
        var r = Ler();

        r.Avisos.Count.ShouldBe(4);
        foreach (var aviso in r.Avisos)
        {
            // "SIM" e "um" aparecem entre aspas só se o conteúdo da célula vazasse ("SIM" sozinho está no título da coluna).
            foreach (var proibido in new[] { "ALFA", "BETA", "GAMA", "A-77", "FICTICI", "'SIM'", "'um'", "\"um\"" })
            {
                aviso.Mensagem.ShouldNotContain(proibido, Case.Sensitive);
            }
        }
    }

    [Fact]
    public void Coluna_obrigatoria_ausente_interrompe()
    {
        var r = Ler(semColuna: "COBERTURA");

        r.Sucesso.ShouldBeFalse();
        r.Linhas.ShouldBeEmpty();
        var erro = r.Erros.ShouldHaveSingleItem();
        erro.Codigo.ShouldBe(CodigosAvisoPlanilha.ColunaAusente);
        erro.Mensagem.ShouldBe("Coluna obrigatória 'COBERTURA' não encontrada no cabeçalho da linha 3.");
    }

    [Fact]
    public void Planilha_sem_cabecalho_interrompe()
    {
        var r = Ler(comCabecalho: false);

        r.Sucesso.ShouldBeFalse();
        var erro = r.Erros.ShouldHaveSingleItem();
        erro.Codigo.ShouldBe(CodigosAvisoPlanilha.CabecalhoNaoEncontrado);
        erro.Mensagem.ShouldBe("Não encontrei a linha de cabeçalho (com 'NOME' e 'FALTA (DIA)') em nenhuma aba.");
    }

    [Theory]
    [InlineData("12,34", "12.34")]
    [InlineData("1.234,56", "1234.56")]
    [InlineData("R$ 9,90", "9.90")]
    [InlineData("10", "10")]
    [InlineData("12.34", null)] // ponto decimal: ambíguo em pt-BR, então avisa em vez de ler 1234
    [InlineData("abc", null)]
    public void Numero_em_texto_no_formato_brasileiro(string texto, string? esperado) =>
        LeitorPlanilha.NumeroPtBr(texto).ShouldBe(esperado is null ? null : (decimal?)decimal.Parse(esperado, System.Globalization.CultureInfo.InvariantCulture));
}
