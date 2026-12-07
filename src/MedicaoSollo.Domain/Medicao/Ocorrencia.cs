using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>
/// Ocorrência de um colaborador no mês (docs/01 seção 10; docs/02 OcorrenciaDto).
/// As de origem <see cref="OrigemOcorrencia.Ponto"/> são recriadas a cada processamento (seção 3.6, passo 4).
/// </summary>
public sealed class Ocorrencia : EntidadeBase
{
    public Guid CompetenciaId { get; set; }
    public Guid ColaboradorId { get; set; }
    public DateOnly DataInicio { get; set; }
    public DateOnly DataFim { get; set; }

    /// <summary>
    /// Sempre preenchido (OcorrenciaDto.tipo não aceita nulo). Motivo desconhecido e dia sem registro não viram
    /// Ocorrencia: a conta do ponto os trata direto pelo DiaPonto, como ausência.
    /// </summary>
    public TipoOcorrencia Tipo { get; set; }

    /// <summary>1 = dia inteiro; 0,5 = meio período.</summary>
    public decimal Fracao { get; set; } = 1m;

    public int Horas { get; set; }
    public int Minutos { get; set; }
    public Tratamento Tratamento { get; set; }
    public Guid? SubstitutoId { get; set; }

    /// <summary>Página anexa (do PDF único) ligada a esta ocorrência, quando o documento exigido foi achado.</summary>
    public Guid? PaginaAnexaId { get; set; }

    public OrigemOcorrencia Origem { get; set; }

    /// <summary>Local na fonte (ex.: "Ponto pág. 42"). Sem nome nem texto do PDF.</summary>
    public string? LocalOrigem { get; set; }

    /// <summary>Dia do cartão de onde veio (origem Ponto). Some com o cartão no reprocessamento.</summary>
    public Guid? DiaPontoId { get; set; }

    /// <summary>Documento que a ocorrência exige (tabela de códigos do passo 2). Nulo = nenhum.</summary>
    public TipoAnexo? DocumentoExigido { get; set; }

    /// <summary>
    /// O dia conta como ausência no posto (entra na conta do ponto, R01/R09). Ex.: atestado de dia inteiro, falta,
    /// meio período sem batida (Q27.2). Compensação e meio período com batida não contam.
    /// </summary>
    public bool ContaComoAusencia { get; set; }
}
