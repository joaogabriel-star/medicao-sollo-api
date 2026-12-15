using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.PontoExcel;

/// <summary>
/// docs/04 4-E (M3-b): a decisão da fiscalização sobre um dia da conferência, pela chave colaborador + data. Guarda o
/// <see cref="ResultadoNaDecisao"/>: se o resultado do dia mudar (reimportação do ponto, tradução, registro excluído), a
/// decisão continua gravada mas volta a <c>Pendente</c> na leitura (<see cref="ConferenciaDiaPonto.StatusDecisao"/>).
/// Editar um registro de ausência apaga as decisões dos dias dele. A anotação é texto livre: nunca vai para log.
/// </summary>
public sealed class DecisaoConferencia : EntidadeBase
{
    public const int TamanhoMaximoAnotacao = 2000;

    private DecisaoConferencia()
    {
        // Usado pelo EF Core.
    }

    public DecisaoConferencia(Guid contratoId, Guid colaboradorId, DateOnly data)
    {
        ContratoId = contratoId;
        ColaboradorId = colaboradorId;
        Data = data;
    }

    public Guid ContratoId { get; private set; }
    public Guid ColaboradorId { get; private set; }
    public DateOnly Data { get; private set; }

    /// <summary>Só <c>Confirmado</c> ou <c>Devolvido</c> são gravados.</summary>
    public StatusConferencia Status { get; private set; }

    public string? Anotacao { get; private set; }
    public bool ParaOficio { get; private set; }
    public ResultadoConferencia ResultadoNaDecisao { get; private set; }
    public Guid DecididoPorId { get; private set; }
    public DateTimeOffset DecididoEm { get; private set; }

    public void Decidir(
        StatusConferencia status, string? anotacao, bool paraOficio, ResultadoConferencia resultado, Guid usuarioId, DateTimeOffset em)
    {
        if (status == StatusConferencia.Pendente)
        {
            throw new ExcecaoDominio("A decisão é Confirmado ou Devolvido.");
        }

        Status = status;
        Anotacao = anotacao;
        ParaOficio = paraOficio;
        ResultadoNaDecisao = resultado;
        DecididoPorId = usuarioId;
        DecididoEm = em;
    }
}
