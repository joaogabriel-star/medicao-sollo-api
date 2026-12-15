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

    public DiaPontoExcel(
        Guid contratoId, Guid importacaoId, Guid colaboradorId, DadosDiaPontoExcel dados, SituacaoDiaPonto situacao,
        TipoTraducaoPonto? ocorrenciaTipo = null)
    {
        DefinirClassificacao(new ClassificacaoDia(situacao, ocorrenciaTipo));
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
        Entrada3 = dados.Entrada3;
        Saida3 = dados.Saida3;
        BatidaEditada = dados.BatidaEditada;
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

    /// <summary>4-D bis, regra 1: o terceiro par (opcional no arquivo; quase sempre vazio).</summary>
    public int? Entrada3 { get; private set; }

    public int? Saida3 { get; private set; }

    /// <summary>4-D bis, regra 2: alguma hora do dia veio com <c>*</c> (batida editada; "*" sozinho também conta).</summary>
    public bool BatidaEditada { get; private set; }

    /// <summary>
    /// <see cref="ClassificacaoDiaPonto"/> com a <c>dataCorte</c> da importação que gravou o dia e as traduções do
    /// contrato. Recalculada quando a tabela de traduções muda.
    /// </summary>
    public SituacaoDiaPonto Situacao { get; private set; }

    /// <summary>
    /// 4-E (M3-b): o tipo da tradução que definiu a <see cref="SituacaoDiaPonto.Ocorrencia"/> (da observação ou, sem ela,
    /// da <c>Carga</c>). Null em qualquer outra situação. Recalculado junto com a situação.
    /// </summary>
    public TipoTraducaoPonto? OcorrenciaTipo { get; private set; }

    /// <summary>Grava a situação e o tipo; o tipo só fica com <see cref="SituacaoDiaPonto.Ocorrencia"/>.</summary>
    public void DefinirClassificacao(ClassificacaoDia classificacao)
    {
        Situacao = classificacao.Situacao;
        OcorrenciaTipo = classificacao.Situacao == SituacaoDiaPonto.Ocorrencia ? classificacao.OcorrenciaTipo : null;
    }

    /// <summary>O que veio do Excel, para reclassificar.</summary>
    public DadosDiaPontoExcel ParaDados() => new(
        Data, Jornada, Origem, Entrada1, Saida1, Entrada2, Saida2, CargaMinutos, CargaTexto, NormaisMinutos, SaldoMinutos,
        TotalExtraMinutos, Observacao, Entrada3, Saida3, BatidaEditada);
}

/// <summary>
/// O que o Excel traz para um dia (já convertido; batidas e durações em minutos). O terceiro par e a marca de batida
/// editada (4-D bis) vêm no fim, com padrão, porque o layout da Q37 (25 colunas) não os tem.
/// </summary>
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
    string? Observacao,
    int? Entrada3 = null,
    int? Saida3 = null,
    bool BatidaEditada = false)
{
    /// <summary>Alguma das seis batidas preenchida.</summary>
    public bool TemBatida => Batidas.Any(b => b is not null);

    /// <summary>As seis batidas na ordem do dia (entrada1, saída1, …, saída3).</summary>
    public IReadOnlyList<int?> Batidas => [Entrada1, Saida1, Entrada2, Saida2, Entrada3, Saida3];
}
