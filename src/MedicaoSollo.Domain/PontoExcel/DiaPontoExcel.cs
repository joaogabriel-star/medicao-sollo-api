using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.PontoExcel;

/// <summary>
/// docs/04 4-D (M3-a): um dia de um colaborador, como veio no Excel do ponto. Não confundir com <c>DiaPonto</c>, que é
/// do cartão em PDF (fluxo da competência). Horas em minutos: batidas a partir da meia-noite; carga, normais, saldo
/// (com sinal) e total extra como duração. <see cref="CargaTexto"/> e <see cref="Observacao"/> ficam BRUTOS (só sem
/// espaços nas pontas). Observação é dado pessoal: nunca vai para log.
/// </summary>
public sealed class DiaPontoExcel : EntidadeBase
{
    private DiaPontoExcel()
    {
        // Usado pelo EF Core.
    }

    public DiaPontoExcel(Guid contratoId, Guid importacaoId, Guid colaboradorId, DadosDiaPontoExcel dados, SituacaoDiaPonto situacao)
    {
        Situacao = situacao;
        ContratoId = contratoId;
        ImportacaoId = importacaoId;
        ColaboradorId = colaboradorId;
        Data = dados.Data;
        Jornada = dados.Jornada;
        Origem = dados.Origem;
        Entrada1 = dados.Entrada1;
        Saida1 = dados.Saida1;
        Entrada2 = dados.Entrada2;
        Saida2 = dados.Saida2;
        CargaMinutos = dados.CargaMinutos;
        CargaTexto = dados.CargaTexto;
        NormaisMinutos = dados.NormaisMinutos;
        SaldoMinutos = dados.SaldoMinutos;
        TotalExtraMinutos = dados.TotalExtraMinutos;
        Observacao = dados.Observacao;
    }

    public Guid ContratoId { get; private set; }

    /// <summary>A importação que gravou o dia (a <c>dataCorte</c> dele é a dela).</summary>
    public Guid ImportacaoId { get; private set; }

    public Guid ColaboradorId { get; private set; }
    public DateOnly Data { get; private set; }
    public string? Jornada { get; private set; }
    public string? Origem { get; private set; }
    public int? Entrada1 { get; private set; }
    public int? Saida1 { get; private set; }
    public int? Entrada2 { get; private set; }
    public int? Saida2 { get; private set; }
    public int? CargaMinutos { get; private set; }
    public string? CargaTexto { get; private set; }
    public int? NormaisMinutos { get; private set; }
    public int? SaldoMinutos { get; private set; }
    public int? TotalExtraMinutos { get; private set; }
    public string? Observacao { get; private set; }

    /// <summary>
    /// <see cref="ClassificacaoDiaPonto"/> com a <c>dataCorte</c> da importação que gravou o dia e as traduções do
    /// contrato. Recalculada quando a tabela de traduções muda.
    /// </summary>
    public SituacaoDiaPonto Situacao { get; private set; }

    public void DefinirSituacao(SituacaoDiaPonto situacao) => Situacao = situacao;

    /// <summary>O que veio do Excel, para reclassificar.</summary>
    public DadosDiaPontoExcel ParaDados() => new(
        Data, Jornada, Origem, Entrada1, Saida1, Entrada2, Saida2, CargaMinutos, CargaTexto, NormaisMinutos, SaldoMinutos,
        TotalExtraMinutos, Observacao);
}

/// <summary>O que o Excel traz para um dia (já convertido; batidas e durações em minutos).</summary>
public sealed record DadosDiaPontoExcel(
    DateOnly Data,
    string? Jornada,
    string? Origem,
    int? Entrada1,
    int? Saida1,
    int? Entrada2,
    int? Saida2,
    int? CargaMinutos,
    string? CargaTexto,
    int? NormaisMinutos,
    int? SaldoMinutos,
    int? TotalExtraMinutos,
    string? Observacao)
{
    /// <summary>Alguma das quatro batidas preenchida.</summary>
    public bool TemBatida => Entrada1 is not null || Saida1 is not null || Entrada2 is not null || Saida2 is not null;
}
