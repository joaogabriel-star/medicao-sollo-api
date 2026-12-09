using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>
/// v0.8 (docs/02 seção 3.7, <c>AusenciaDiaDto</c>): um dia de ausência de um titular com linha na medição, como o
/// processamento o viu (dia útil dentro do vínculo). Guarda só os FATOS do dia; o <c>resultado</c>, o documento, a
/// explicação e o valor são calculados na leitura, a partir do estado atual das páginas e das pendências.
/// Recriada a cada processamento, junto com as ocorrências e as coberturas (por isso <see cref="OcorrenciaId"/> e
/// <see cref="CoberturaId"/> são colunas simples, sem chave estrangeira).
/// </summary>
public sealed class AusenciaDia : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public Guid ColaboradorId { get; set; }
    public DateOnly Data { get; set; }

    public OrigemAusenciaDia Origem { get; set; }

    /// <summary>O tipo reconhecido no ponto. Nulo quando não há (sem registro, sem marcação, motivo não reconhecido).</summary>
    public TipoOcorrencia? Motivo { get; set; }

    /// <summary>1 = dia inteiro; 0,5 = meio período.</summary>
    public decimal Fracao { get; set; } = 1m;

    public Tratamento Tratamento { get; set; }

    /// <summary>Nulo = o dia conta como falta na linha (a não ser que tenha cobertura efetiva).</summary>
    public IsencaoAusencia? Isencao { get; set; }

    /// <summary>A ocorrência do ponto do dia (para o documento). Nula nos dias sem ocorrência.</summary>
    public Guid? OcorrenciaId { get; set; }

    /// <summary>A cobertura do titular no dia (a efetiva, se houver mais de uma).</summary>
    public Guid? CoberturaId { get; set; }

    /// <summary>docs/02: false para meio período (R10), férias isentas (R17) e compensação.</summary>
    public bool ExigeCobertura =>
        Isencao is not (IsencaoAusencia.MeioPeriodo or IsencaoAusencia.FeriasR17) && Tratamento != Tratamento.Compensacao;
}
