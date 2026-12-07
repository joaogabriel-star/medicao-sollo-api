using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using static MedicaoSollo.Tests.Conferencia.CenarioPonto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>Docs/02 seção 3.6, passo 4: cada dia útil com motivo reconhecido vira uma ocorrência. Dados fictícios.</summary>
public sealed class GeradorOcorrenciasTests
{
    private static readonly Guid Competencia = Guid.NewGuid();
    private static readonly Guid Colaborador = Guid.NewGuid();

    private static List<Ocorrencia> Gerar(Func<DateOnly, DiaLido?> trocar, bool meioPeriodoEhAusencia = true)
    {
        var cartao = Cartao(7, trocar);
        var calendario = CalendarioCompetencia.Montar(Novembro, [cartao], []);
        var dias = AvaliadorDias.Avaliar(cartao, calendario, meioPeriodoEhAusencia);
        var ids = cartao.Dias.ToDictionary(d => d.Data, _ => Guid.NewGuid());
        return GeradorOcorrencias.Gerar(Competencia, Colaborador, cartao.Pagina, dias, ids);
    }

    [Fact]
    public void Gera_uma_ocorrencia_por_dia_util_com_motivo_reconhecido()
    {
        var ocorrencias = Gerar(d => d.Day switch
        {
            3 => Dia(d, "ATESTADO MEDICO", 0, cobertura: TipoCoberturaPonto.Cob, nomeCobertura: "SUBSTITUTO FICT", linha: 3),
            4 => Dia(d, "ATESTADO MEDICO", 0),
            5 => Dia(d, "COMPENSACAO", 0),
            6 => Dia(d, "DECLARACAO DE COMPARECIMENTO", 2),
            7 => Dia(d, "FALTA", 0, carga: null),           // sábado: fora
            9 => Dia(d, "OCORRENCIA NAO MAPEADA", 0),       // desconhecido: fora (vai pelo DiaPonto)
            10 => Dia(d, "FERIADO", 0),                     // feriado só deste cartão... que é o único: vira feriado
            11 => Dia(d, "TRAB. EXTERNO", 0),
            _ => null,
        });

        ocorrencias.Select(o => (o.DataInicio.Day, o.Tipo)).ToArray().ShouldBe(new[]
        {
            (3, TipoOcorrencia.AtestadoMedico),
            (4, TipoOcorrencia.AtestadoMedico),
            (5, TipoOcorrencia.Compensacao),
            (6, TipoOcorrencia.DeclaracaoComparecimento),
            (11, TipoOcorrencia.TrabalhoExterno),
        });
        ocorrencias.ShouldAllBe(o => o.CompetenciaId == Competencia && o.ColaboradorId == Colaborador
                                     && o.Origem == OrigemOcorrencia.Ponto && o.DataFim == o.DataInicio
                                     && o.DiaPontoId != null && o.Horas == 0 && o.Minutos == 0);

        var comCobertura = ocorrencias[0];
        comCobertura.Tratamento.ShouldBe(Tratamento.Cobertura);
        comCobertura.ContaComoAusencia.ShouldBeTrue();
        comCobertura.DocumentoExigido.ShouldBe(TipoAnexo.AtestadoMedico);
        comCobertura.LocalOrigem.ShouldBe("Ponto pág. 7, linha 3"); // sem nome nem texto do PDF

        ocorrencias[1].Tratamento.ShouldBe(Tratamento.SemCobertura);

        var compensacao = ocorrencias[2];
        compensacao.Tratamento.ShouldBe(Tratamento.Compensacao);
        compensacao.ContaComoAusencia.ShouldBeFalse();
        compensacao.DocumentoExigido.ShouldBe(TipoAnexo.AcordoCompensacao);

        var meioPeriodo = ocorrencias[3];
        meioPeriodo.Fracao.ShouldBe(0.5m);
        meioPeriodo.ContaComoAusencia.ShouldBeFalse(); // D14
        meioPeriodo.DocumentoExigido.ShouldBe(TipoAnexo.DeclaracaoComparecimento);

        var externo = ocorrencias[4];
        externo.ContaComoAusencia.ShouldBeFalse();
        externo.DocumentoExigido.ShouldBeNull();
    }

    [Theory]
    [InlineData(true, 1.0, true)]    // Q27.2: sem batida, vale o dia todo
    [InlineData(false, 0.5, false)]  // parâmetro desligado: meio período, sem ausência
    public void Meio_periodo_sem_batida(bool parametro, double fracao, bool ausencia)
    {
        var o = Gerar(d => d.Day == 4 ? Dia(d, "ATESTADO COMPARECIMENTO", 0) : null, parametro).Single();

        o.Fracao.ShouldBe((decimal)fracao);
        o.ContaComoAusencia.ShouldBe(ausencia);
    }

    [Fact]
    public void Ferias_em_dias_seguidos_geram_um_registro_por_dia_util()
    {
        var ocorrencias = Gerar(d => d.Day is >= 16 and <= 29 ? Dia(d, "FERIAS", 0, carga: FimDeSemana(d) ? null : 480) : null);

        ocorrencias.Count.ShouldBe(10); // 16 a 27/11, sem os dois fins de semana
        ocorrencias.ShouldAllBe(o => o.Tipo == TipoOcorrencia.Ferias && o.ContaComoAusencia && o.DocumentoExigido == null);
    }
}
