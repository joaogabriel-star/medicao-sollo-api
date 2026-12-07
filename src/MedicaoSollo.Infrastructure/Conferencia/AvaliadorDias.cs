using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>Por que o dia útil conta como ausência.</summary>
public enum MotivoAusencia
{
    /// <summary>Motivo reconhecido (atestado, falta, férias, licença, desligamento...).</summary>
    Ocorrencia,

    /// <summary>Motivo fora da tabela (PONTO_OCORRENCIA_DESCONHECIDA): "tratei como ausência", como o Conferidor.</summary>
    MotivoDesconhecido,

    /// <summary>Dia com carga e sem batida nem motivo ("SEM MARCAÇÃO" do Conferidor).</summary>
    SemMarcacao,

    /// <summary>O cartão não tem a linha do dia ("SEM REGISTRO" do Conferidor).</summary>
    SemRegistro,
}

/// <summary>
/// Um dia do mês na visão de um cartão. <see cref="Dia"/> é nulo quando o cartão não tem a linha do dia.
/// Ausência, VA e compensação só se avaliam em dia útil; fora dele os três ficam falsos.
/// </summary>
public sealed record DiaAvaliado(
    DateOnly Data,
    bool Util,
    DiaLido? Dia,
    ClassificacaoMotivo? Classificacao,
    bool Ausente,
    MotivoAusencia? Motivo,
    bool SemVa,
    bool Compensado)
{
    public bool TemBatida => Dia is { Batidas.Count: > 0 };
}

/// <summary>
/// Regras do dia, traduzidas do <c>confere</c> do Conferidor (docs/03) com as decisões da coordenação:
/// <list type="bullet">
/// <item>ausência = dia útil com motivo de ausência, falta, licença, férias ou desconhecido e SEM batida;</item>
/// <item>meio período sem batida é ausência (Q27.2, parâmetro <c>meioPeriodoSemBatidaEhAusencia</c>); com batida, não (D14);</item>
/// <item>desligamento é sempre ausência; compensação sem batida é dia pago (sem glosa);</item>
/// <item>sem motivo, com carga e sem batida = ausência "sem marcação"; o ferista sem carga não (Q8);</item>
/// <item>linha do dia ausente no cartão = ausência "sem registro";</item>
/// <item>sem VA: falta, licença, férias ou desligamento sem batida, sem marcação e sem registro.</item>
/// </list>
/// O vínculo (admissão e demissão da planilha) entra no passo 4: aqui o mês inteiro é avaliado.
/// </summary>
public static class AvaliadorDias
{
    public static IReadOnlyList<DiaAvaliado> Avaliar(CartaoLido cartao, CalendarioCompetencia calendario, bool meioPeriodoSemBatidaEhAusencia)
    {
        var porData = cartao.Dias.GroupBy(d => d.Data).ToDictionary(g => g.Key, g => g.First());
        return calendario.Dias
            .Select(data => Avaliar(data, calendario.EhUtil(data), porData.GetValueOrDefault(data), meioPeriodoSemBatidaEhAusencia))
            .ToList();
    }

    public static DiaAvaliado Avaliar(DateOnly data, bool util, DiaLido? dia, bool meioPeriodoSemBatidaEhAusencia)
    {
        if (dia is null)
        {
            return util
                ? new DiaAvaliado(data, true, null, null, true, MotivoAusencia.SemRegistro, true, false)
                : new DiaAvaliado(data, false, null, null, false, null, false, false);
        }

        var classificacao = OcorrenciasPonto.Classificar(dia.Motivo);
        if (!util)
        {
            return new DiaAvaliado(data, false, dia, classificacao, false, null, false, false);
        }

        var semBatida = dia.Batidas.Count == 0;
        if (classificacao is null)
        {
            var semMarcacao = semBatida && dia.CargaMinutos is > 0;
            return new DiaAvaliado(data, true, dia, null, semMarcacao, semMarcacao ? MotivoAusencia.SemMarcacao : null, semMarcacao, false);
        }

        var ausente = classificacao.Categoria switch
        {
            CategoriaMotivo.Desligamento => true,
            CategoriaMotivo.Ausencia or CategoriaMotivo.Falta or CategoriaMotivo.Licenca or CategoriaMotivo.Ferias
                or CategoriaMotivo.Desconhecido => semBatida,
            CategoriaMotivo.Parcial => semBatida && meioPeriodoSemBatidaEhAusencia,
            _ => false,
        };
        var motivo = !ausente ? (MotivoAusencia?)null
            : classificacao.Categoria == CategoriaMotivo.Desconhecido || classificacao.Tipo is null ? MotivoAusencia.MotivoDesconhecido
            : MotivoAusencia.Ocorrencia;
        var semVa = classificacao.TiraVa && semBatida;
        var compensado = classificacao.Categoria == CategoriaMotivo.Compensacao && semBatida;

        return new DiaAvaliado(data, true, dia, classificacao, ausente, motivo, semVa, compensado);
    }
}
