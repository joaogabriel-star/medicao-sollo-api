using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Etapa 3a, passo 2: tabela de códigos do ponto (CODIGOS_PADRAO e HEUR do Conferidor, docs/03).</summary>
public sealed class TabelaCodigosPontoTests
{
    [Theory]
    // (1) exatos
    [InlineData("ATESTADO MEDICO", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoMedico, TipoAnexo.AtestadoMedico)]
    [InlineData("Atestado de óbito", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoObito, TipoAnexo.AtestadoObito)]
    [InlineData("ATEST. ACOMP.", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoAcompanhamento, TipoAnexo.AtestadoAcompanhamento)]
    [InlineData("ATESTADO COMPARECIMENTO", CategoriaMotivo.Parcial, TipoOcorrencia.AtestadoComparecimento, TipoAnexo.AtestadoComparecimento)]
    [InlineData("DECLARACAO COMP.", CategoriaMotivo.Parcial, TipoOcorrencia.DeclaracaoComparecimento, TipoAnexo.DeclaracaoComparecimento)]
    [InlineData("COMPARECIMENTO DP", CategoriaMotivo.Parcial, TipoOcorrencia.ComparecimentoDp, null)]
    [InlineData("FALTA", CategoriaMotivo.Falta, TipoOcorrencia.FaltaInjustificada, null)]
    [InlineData("FALTA JUSTIFICADA", CategoriaMotivo.Falta, TipoOcorrencia.FaltaJustificada, null)]
    [InlineData("SUSPENSAO", CategoriaMotivo.Falta, TipoOcorrencia.Suspensao, null)]
    [InlineData("FERIAS", CategoriaMotivo.Ferias, TipoOcorrencia.Ferias, null)]
    [InlineData("INSS", CategoriaMotivo.Licenca, TipoOcorrencia.AfastamentoInss, null)]
    [InlineData("LIC. CASAMENTO", CategoriaMotivo.Licenca, TipoOcorrencia.LicencaCasamento, null)]
    [InlineData("ABONO", CategoriaMotivo.Ausencia, TipoOcorrencia.Abono, TipoAnexo.EmailDispensa)]
    [InlineData("ABONO SEM COMPENSACAO", CategoriaMotivo.Ausencia, TipoOcorrencia.AbonoSemCompensacao, TipoAnexo.EmailDispensa)]
    [InlineData("COMPENSACAO", CategoriaMotivo.Compensacao, TipoOcorrencia.Compensacao, TipoAnexo.AcordoCompensacao)]
    [InlineData("TRAB. EXTERNO", CategoriaMotivo.Trabalhado, TipoOcorrencia.TrabalhoExterno, null)]
    [InlineData("DESLIGAMENTO", CategoriaMotivo.Desligamento, TipoOcorrencia.Desligamento, null)]
    [InlineData("RESSALVA JUDICIAL", CategoriaMotivo.Ausencia, TipoOcorrencia.RessalvaJudicial, null)]
    [InlineData("DOAÇÃO DE SANGUE", CategoriaMotivo.Ausencia, TipoOcorrencia.DoacaoSangue, TipoAnexo.Outro)]
    // (2) começo do texto, o código mais longo vence
    [InlineData("ATESTADO MEDICO 2 DIAS", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoMedico, TipoAnexo.AtestadoMedico)]
    [InlineData("ATESTADO ODONTOLOGICO", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoMedico, TipoAnexo.AtestadoMedico)]
    [InlineData("DEC. COMPAR.", CategoriaMotivo.Parcial, TipoOcorrencia.DeclaracaoComparecimento, TipoAnexo.DeclaracaoComparecimento)]
    [InlineData("FOLGA TSE", CategoriaMotivo.Ausencia, TipoOcorrencia.ConvocacaoOficial, TipoAnexo.Outro)]
    [InlineData("L. MATERNIDADE", CategoriaMotivo.Licenca, TipoOcorrencia.LicencaMaternidade, null)]
    [InlineData("DESLIGAMENTO 15/08", CategoriaMotivo.Desligamento, TipoOcorrencia.Desligamento, null)]
    [InlineData("FALTAS", CategoriaMotivo.Falta, TipoOcorrencia.FaltaInjustificada, null)]
    // (3) palavras-chave
    [InlineData("CONSULTA MEDICA", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoMedico, TipoAnexo.AtestadoMedico)]
    [InlineData("JURI POPULAR", CategoriaMotivo.Ausencia, TipoOcorrencia.ConvocacaoOficial, TipoAnexo.Outro)]
    [InlineData("AUDIENCIA TRABALHISTA", CategoriaMotivo.Ausencia, TipoOcorrencia.ConvocacaoOficial, TipoAnexo.Outro)]
    [InlineData("LUTO", CategoriaMotivo.Ausencia, TipoOcorrencia.AtestadoObito, TipoAnexo.AtestadoObito)]
    [InlineData("GALA", CategoriaMotivo.Licenca, TipoOcorrencia.LicencaCasamento, null)]
    [InlineData("BANCO DE HORAS", CategoriaMotivo.Compensacao, TipoOcorrencia.Compensacao, TipoAnexo.AcordoCompensacao)]
    [InlineData("DISPENSADO PELA CHEFIA", CategoriaMotivo.Ausencia, TipoOcorrencia.Abono, TipoAnexo.EmailDispensa)]
    [InlineData("CURSO DE CAPACITACAO", CategoriaMotivo.Trabalhado, TipoOcorrencia.TrabalhoExterno, null)]
    [InlineData("PRE-NATAL", CategoriaMotivo.Desconhecido, null, null)] // não é feriado (diferença do Conferidor)
    public void Classifica_o_motivo(string motivo, CategoriaMotivo categoria, TipoOcorrencia? tipo, TipoAnexo? documento)
    {
        var c = OcorrenciasPonto.Classificar(motivo).ShouldNotBeNull();

        c.Categoria.ShouldBe(categoria);
        c.Tipo.ShouldBe(tipo);
        c.Documento.ShouldBe(documento);
    }

    [Theory]
    [InlineData("FERIADO")]
    [InlineData("FERIADO NACIONAL")]
    [InlineData("PONTO FACULTATIVO")]
    [InlineData("Finados")]
    [InlineData("CONSCIÊNCIA NEGRA")]
    [InlineData("DIA DO SERVIDOR PUBLICO")]
    [InlineData("ANIVERSARIO DE BRASILIA")]
    public void Feriados_e_pontos_facultativos(string motivo)
    {
        var c = OcorrenciasPonto.Classificar(motivo).ShouldNotBeNull();

        c.Categoria.ShouldBe(CategoriaMotivo.Feriado);
        c.Tipo.ShouldBeNull();
    }

    [Theory]
    [InlineData("FOLGA ESCALA", CategoriaMotivo.Folga)]
    [InlineData("DSR", CategoriaMotivo.Folga)]
    [InlineData("LICENCA PATERNIDADE", CategoriaMotivo.Licenca)] // sem tipo próprio no docs/02
    [InlineData("AFASTAMENTO", CategoriaMotivo.Licenca)]
    [InlineData("OCORRENCIA NAO MAPEADA", CategoriaMotivo.Desconhecido)]
    public void Sem_tipo_de_ocorrencia(string motivo, CategoriaMotivo categoria)
    {
        var c = OcorrenciasPonto.Classificar(motivo).ShouldNotBeNull();

        c.Categoria.ShouldBe(categoria);
        c.Tipo.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" - ")]
    public void Sem_motivo_nao_ha_classificacao(string? motivo) =>
        OcorrenciasPonto.Classificar(motivo).ShouldBeNull();

    [Fact]
    public void Palavra_chave_fica_marcada_e_tabela_nao()
    {
        OcorrenciasPonto.Classificar("CONSULTA MEDICA")!.PorPalavraChave.ShouldBeTrue();
        OcorrenciasPonto.Classificar("ATESTADO MEDICO")!.PorPalavraChave.ShouldBeFalse();
        OcorrenciasPonto.Classificar("ATESTADO MEDICO 2 DIAS")!.PorPalavraChave.ShouldBeFalse();
    }

    [Fact]
    public void Todo_tipo_de_ocorrencia_tem_categoria()
    {
        foreach (var tipo in Enum.GetValues<TipoOcorrencia>())
        {
            Should.NotThrow(() => OcorrenciasPonto.DoTipo(tipo));
        }
    }

    [Theory]
    [InlineData(TipoOcorrencia.FaltaInjustificada, true)]
    [InlineData(TipoOcorrencia.Ferias, true)]
    [InlineData(TipoOcorrencia.AfastamentoInss, true)]
    [InlineData(TipoOcorrencia.Desligamento, true)]
    [InlineData(TipoOcorrencia.AtestadoMedico, false)] // atestado não tira VA (Conferidor CAT_SEM_VA)
    [InlineData(TipoOcorrencia.Compensacao, false)]
    public void Tipos_que_tiram_o_va(TipoOcorrencia tipo, bool tira)
    {
        var (categoria, documento) = OcorrenciasPonto.DoTipo(tipo);
        new ClassificacaoMotivo(categoria, tipo, documento, false).TiraVa.ShouldBe(tira);
    }

    [Theory]
    [InlineData("Afastamento de 1 dia a partir de 04/08/2026", 4, 8)]
    [InlineData("data: 4.08", 4, 8)]
    [InlineData("em O5-O8-2026", 5, 8)] // O no lugar de zero
    [InlineData("dia l2/08", 12, 8)]    // l no lugar de 1
    public void Acha_a_data_escrita_na_pagina(string texto, int dia, int mes) =>
        InterpretadorPonto.DatasNoTexto(texto).ShouldContain(new DiaMes(dia, mes));

    [Theory]
    [InlineData("CPF 123.456.789-01")]
    [InlineData("valor 1.234,56")]
    [InlineData("32/08 e 05/13")]
    public void Nao_confunde_cpf_valor_e_data_invalida(string texto) =>
        InterpretadorPonto.DatasNoTexto(texto).ShouldBeEmpty();
}
