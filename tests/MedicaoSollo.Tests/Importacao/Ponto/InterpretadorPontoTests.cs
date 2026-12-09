using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Importacao.Ponto.GeradorFixturePonto;

namespace MedicaoSollo.Tests.Importacao.Ponto;

/// <summary>Camada 2 do leitor do ponto, com a fixture JSON fictícia (ver <see cref="GeradorFixturePonto"/>).</summary>
public sealed class InterpretadorPontoTests
{
    private static ResultadoLeituraPonto Ler() => InterpretadorPonto.Interpretar(FixturePonto.Carregar());

    private static CartaoLido Cartao(int pagina) => Ler().Cartoes.Single(c => c.Pagina == pagina);

    private static DiaLido Dia(int pagina, int dia) => Cartao(pagina).Dias.Single(d => d.Data == new DateOnly(2026, 8, dia));

    [Fact]
    public void Fixture_json_corresponde_ao_gerador()
    {
        var esperado = FixturePonto.Serializar(Gerar());
        if (Environment.GetEnvironmentVariable(FixturePonto.VariavelGerar) == "1")
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FixturePonto.Caminho)!);
            File.WriteAllText(FixturePonto.Caminho, esperado);
        }

        File.Exists(FixturePonto.Caminho).ShouldBeTrue($"Gere a fixture com $env:{FixturePonto.VariavelGerar} = \"1\".");
        var gravado = File.ReadAllText(FixturePonto.Caminho).Replace("\r\n", "\n", StringComparison.Ordinal);
        (gravado == esperado).ShouldBeTrue("A fixture JSON está desatualizada em relação ao GeradorFixturePonto; regere e revise o diff.");
    }

    [Fact]
    public void Separa_cartoes_de_paginas_anexas()
    {
        var resultado = Ler();

        resultado.TotalPaginas.ShouldBe(4);
        resultado.Cartoes.Select(c => c.Pagina).ToArray().ShouldBe(new[] { 1, 2 });
        resultado.PaginasNaoCartao.Select(p => p.Pagina).ToArray().ShouldBe(new[] { 3, 4 });
        resultado.DiasLidos.ShouldBe(62);
        resultado.CartoesSemAssinatura.ShouldBe(1);
    }

    [Fact]
    public void Le_o_cabecalho_do_cartao_estendido()
    {
        var c = Cartao(1);

        c.Layout.ShouldBe(LayoutCartao.Estendido);
        c.Nome.ShouldBe(NomeAlfa);
        c.Matricula.ShouldBe("00123");
        c.Cargo.ShouldBe("ASSISTENTE ADMINISTRATIVO II");
        c.Cpf.ShouldBe(CpfAlfa);
        c.Admissao.ShouldBe(new DateOnly(2026, 2, 1));
        c.Lotacao.ShouldBe("MINISTERIO DAS CIDADES");
        c.Jornada.ShouldBe("MCID - 08h00 AS 17h00");
        c.PeriodoInicio.ShouldBe(new DateOnly(2026, 8, 1));
        c.PeriodoFim.ShouldBe(new DateOnly(2026, 8, 31));
        c.Assinado.ShouldBeTrue();
        c.Dias.Count.ShouldBe(31);
        c.Dias.Select(d => d.Linha).ToArray().ShouldBe(Enumerable.Range(1, 31).ToArray());
    }

    [Fact]
    public void Dia_normal_tem_quatro_batidas_carga_e_saldo()
    {
        var d = Dia(1, 3);

        d.DiaSemana.ShouldBe("SEG");
        d.Posto.ShouldBe("MCID");
        d.CargaMinutos.ShouldBe(480);
        d.Batidas.Select(b => b.Hora).ToArray()
            .ShouldBe(new[] { new TimeOnly(8, 0), new TimeOnly(12, 0), new TimeOnly(13, 0), new TimeOnly(17, 0) });
        d.Batidas.ShouldAllBe(b => !b.Ajustada);
        d.BancoSaldoMinutos.ShouldBe(0);
        d.SaldoNegativoMinutos.ShouldBeNull();
        d.HoraExtraMinutos.ShouldBeNull();
        d.ObservacaoBruta.ShouldBeNull();
        d.TipoDia.ShouldBe(TipoDiaPonto.Normal);
    }

    [Fact]
    public void Folga_de_escala()
    {
        var d = Dia(1, 1);

        d.DiaSemana.ShouldBe("SAB");
        d.Batidas.ShouldBeEmpty();
        d.ObservacaoBruta.ShouldBe("FOLGA ESCALA");
        d.TipoDia.ShouldBe(TipoDiaPonto.FolgaEscala);
        d.TipoOcorrencia.ShouldBeNull();
    }

    [Fact]
    public void Atestado_com_cobertura_separa_motivo_e_nome_truncado()
    {
        var d = Dia(1, 4);

        d.ObservacaoBruta.ShouldBe($"ATESTADO MEDICO >> COB.: {NomeGamaTruncado}");
        d.Motivo.ShouldBe("ATESTADO MEDICO");
        d.CoberturaTipo.ShouldBe(TipoCoberturaPonto.Cob);
        d.CoberturaNome.ShouldBe(NomeGamaTruncado);
        d.TipoDia.ShouldBe(TipoDiaPonto.Ocorrencia);
        d.TipoOcorrencia.ShouldBe(TipoOcorrencia.AtestadoMedico);
    }

    [Theory]
    [InlineData(5, TipoOcorrencia.Compensacao)]
    [InlineData(10, TipoOcorrencia.AtestadoObito)]
    [InlineData(11, TipoOcorrencia.AbonoSemCompensacao)]
    public void Reconhece_motivos_conhecidos(int dia, TipoOcorrencia esperado)
    {
        var d = Dia(1, dia);

        d.TipoDia.ShouldBe(TipoDiaPonto.Ocorrencia);
        d.TipoOcorrencia.ShouldBe(esperado);
        d.CoberturaTipo.ShouldBeNull();
    }

    [Fact]
    public void Batidas_impares_sao_so_guardadas()
    {
        var resultado = Ler();
        var d = resultado.Cartoes.Single(c => c.Pagina == 1).Dias.Single(x => x.Data.Day == 6);

        d.Batidas.Count.ShouldBe(3);
        d.TipoDia.ShouldBe(TipoDiaPonto.Normal);
        d.SaldoNegativoMinutos.ShouldBe(-240);
        resultado.Avisos.ShouldNotContain(a => a.Pagina == 1 && a.Linha == 6);
    }

    [Fact]
    public void Motivo_desconhecido_gera_aviso_e_guarda_o_texto_bruto()
    {
        var resultado = Ler();
        var d = resultado.Cartoes.Single(c => c.Pagina == 1).Dias.Single(x => x.Data.Day == 7);

        d.ObservacaoBruta.ShouldBe(MotivoInventado);
        d.Motivo.ShouldBe(MotivoInventado);
        d.TipoOcorrencia.ShouldBeNull();
        d.TipoDia.ShouldBe(TipoDiaPonto.SemRegistro);

        var aviso = resultado.Avisos.Single(a => a.Codigo == CodigosAvisoPonto.OcorrenciaDesconhecida);
        aviso.Pagina.ShouldBe(1);
        aviso.Linha.ShouldBe(7);
        aviso.Mensagem.ShouldBe("Pág. 1, dia 07/08/2026: motivo da observação não reconhecido; guardado como veio no PDF.");
    }

    [Fact]
    public void Rodape_lido_por_rotulo_mesmo_com_valor_na_linha_de_baixo()
    {
        var r = Cartao(1).Rodape;

        r.DiasTrabalhados.ShouldBe(17);
        r.SaldoMesMinutos.ShouldBe(-30);
        r.Faltas.ShouldBe(2);
        r.FaltasInjustificadas.ShouldBe(1);
        r.FaltasJustificadas.ShouldBe(1);
    }

    [Fact]
    public void Cartao_simples_com_ajustes_substituicao_e_sem_assinatura()
    {
        var resultado = Ler();
        var c = resultado.Cartoes.Single(x => x.Pagina == 2);

        c.Layout.ShouldBe(LayoutCartao.Simples);
        c.Nome.ShouldBe(NomeBeta);
        c.Matricula.ShouldBe("4567");
        c.Cpf.ShouldBe(CpfBeta);
        c.Assinado.ShouldBeFalse();
        resultado.Avisos.Single(a => a.Codigo == CodigosAvisoPonto.SemAssinatura).Pagina.ShouldBe(2);

        var ajustes = c.Dias.Single(d => d.Data.Day == 3);
        ajustes.Posto.ShouldBe(PostoFerista);
        ajustes.CargaMinutos.ShouldBeNull();
        ajustes.Batidas.Select(b => b.Ajustada).ToArray().ShouldBe(new[] { true, false, false, true });
        ajustes.Batidas[0].Hora.ShouldBe(new TimeOnly(8, 0));

        var cobrindo = c.Dias.Single(d => d.Data.Day == 4);
        cobrindo.Posto.ShouldBe("MCID");
        cobrindo.Motivo.ShouldBeNull();
        cobrindo.CoberturaTipo.ShouldBe(TipoCoberturaPonto.Sub);
        cobrindo.CoberturaNome.ShouldBe(NomeAlfa);
        cobrindo.TipoDia.ShouldBe(TipoDiaPonto.Normal);

        c.Dias.Single(d => d.Data.Day == 5).TipoOcorrencia.ShouldBe(TipoOcorrencia.Ferias);
        c.Dias.Single(d => d.Data.Day == 6).TipoDia.ShouldBe(TipoDiaPonto.SemRegistro);
        c.Dias.Single(d => d.Data.Day == 7).TipoOcorrencia.ShouldBe(TipoOcorrencia.Suspensao);

        c.Rodape.DiasTrabalhados.ShouldBe(18);
        c.Rodape.SaldoMesMinutos.ShouldBe(-120);
        c.Rodape.Faltas.ShouldBe(3);
        c.Rodape.FaltasInjustificadas.ShouldBe(2);
        c.Rodape.FaltasJustificadas.ShouldBe(1);
    }

    [Fact]
    public void Paginas_anexas_trazem_cpf_e_texto_so_para_sugerir_o_dono()
    {
        var resultado = Ler();
        var atestado = resultado.PaginasNaoCartao.Single(p => p.Pagina == 3);
        var escaneada = resultado.PaginasNaoCartao.Single(p => p.Pagina == 4);

        atestado.TemTexto.ShouldBeTrue();
        atestado.Cpfs.ToArray().ShouldBe(new[] { CpfAlfa });
        atestado.TextoLimpo.ShouldContain(" ALFA FICTICIA DE TESTE M ");
        escaneada.TemTexto.ShouldBeFalse();
        escaneada.Cpfs.ShouldBeEmpty();

        // 3c-B: a data completa do texto; página imagem não tem nenhuma.
        atestado.DatasCompletasNaPagina.ToArray().ShouldBe(new[] { new DateOnly(2026, 8, 4) });
        escaneada.DatasCompletasNaPagina.ShouldBeEmpty();
    }

    [Fact]
    public void Avisos_citam_so_pagina_linha_e_data()
    {
        var resultado = Ler();

        resultado.Avisos.Count.ShouldBe(2); // motivo desconhecido (pág. 1) e sem assinatura (pág. 2)
        foreach (var aviso in resultado.Avisos)
        {
            aviso.Mensagem.ShouldNotContain("FICTICIA");
            aviso.Mensagem.ShouldNotContain("EXEMPLAR");
            aviso.Mensagem.ShouldNotContain("111.222");
            aviso.Mensagem.ShouldNotContain("444.555");
            aviso.Mensagem.ShouldNotContain(MotivoInventado);
        }
    }

    [Fact]
    public void Pdf_sem_texto_gera_erro_de_pdf_escaneado()
    {
        var resultado = InterpretadorPonto.Interpretar([new PaginaPdf(1, 595.3, 841.9, [], [])]);

        resultado.Cartoes.ShouldBeEmpty();
        resultado.Avisos.Single().Codigo.ShouldBe(CodigosAvisoPonto.NaoPdfTexto);
    }

    [Theory]
    [InlineData("FOLGA ESCALA", "FOLGA ESCALA", null, null)]
    [InlineData("ATESTADO MEDICO >> COB.: FULANO DE T", "ATESTADO MEDICO", TipoCoberturaPonto.Cob, "FULANO DE T")]
    [InlineData("SUB.: FULANO FICTICIO", null, TipoCoberturaPonto.Sub, "FULANO FICTICIO")]
    [InlineData("Sub. : FULANO", null, TipoCoberturaPonto.Sub, "FULANO")]
    [InlineData("FALTA>> COB.:FULANO", "FALTA", TipoCoberturaPonto.Cob, "FULANO")]
    public void Separa_a_observacao(string texto, string? motivo, TipoCoberturaPonto? tipo, string? nome)
    {
        var (m, t, n) = InterpretadorPonto.SepararObservacao(texto.Split(' '));

        m.ShouldBe(motivo);
        t.ShouldBe(tipo);
        n.ShouldBe(nome);
    }

    [Theory]
    [InlineData("08:00", 480)]
    [InlineData("-04:30", -270)]
    [InlineData("+00:15", 15)]
    [InlineData("-176:00:00", -10560)]
    [InlineData("-", null)]
    [InlineData("8h", null)]
    public void Converte_duracao_em_minutos(string texto, int? minutos) =>
        InterpretadorPonto.Minutos(texto).ShouldBe(minutos);

    [Theory]
    [InlineData("Atestado médico", TipoOcorrencia.AtestadoMedico)]
    [InlineData("ATESTADO DE OBITO", TipoOcorrencia.AtestadoObito)]
    [InlineData("Licença-casamento", TipoOcorrencia.LicencaCasamento)]
    [InlineData("DECLARACAO DE COMPARECIMENTO", TipoOcorrencia.DeclaracaoComparecimento)]
    [InlineData("TRABALHO EXTERNO", TipoOcorrencia.TrabalhoExterno)]
    [InlineData("Afastamento INSS", TipoOcorrencia.AfastamentoInss)]
    [InlineData("ATEST. ACOMP.", TipoOcorrencia.AtestadoAcompanhamento)]
    [InlineData("TRAB. EXTERNO", TipoOcorrencia.TrabalhoExterno)]
    [InlineData("LIC. CASAMENTO", TipoOcorrencia.LicencaCasamento)]
    [InlineData("DECLARACAO COMP.", TipoOcorrencia.DeclaracaoComparecimento)]
    [InlineData("INSS", TipoOcorrencia.AfastamentoInss)]
    [InlineData("FALTA", TipoOcorrencia.FaltaInjustificada)]
    [InlineData("COMPARECIMENTO DP", TipoOcorrencia.ComparecimentoDp)]
    public void Reconhece_os_tipos_do_docs_01(string motivo, TipoOcorrencia esperado) =>
        OcorrenciasPonto.Reconhecer(motivo).ShouldBe(esperado);

    [Theory]
    [InlineData("CCCPPPFFF:::", "CPF:")]
    [InlineData("NNNOOOMMMEEE", "NOME")]
    [InlineData("08:00", "08:00")]
    [InlineData("AAB", "AAB")]
    public void Desfaz_o_negrito_do_tirvu(string texto, string esperado) =>
        TextoPdf.Destriplicar(texto).ShouldBe(esperado);
}
