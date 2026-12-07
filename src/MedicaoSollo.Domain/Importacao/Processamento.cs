using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Importacao;

/// <summary>
/// Uma execução de POST /competencias/{id}/processar (docs/02 seção 3.6; D1 de 04/12: todas as execuções ficam
/// guardadas e o Detalhe da competência mostra a última). Com erro de layout (<see cref="Sucesso"/> = false), os dados
/// do processamento anterior continuam valendo e só este registro é gravado (D9).
/// </summary>
public sealed class Processamento : EntidadeBase
{
    public Guid CompetenciaId { get; set; }

    /// <summary>As versões vigentes usadas nesta execução.</summary>
    public Guid ArquivoPlanilhaId { get; set; }
    public Guid ArquivoPontoId { get; set; }

    public Guid ExecutadoPorId { get; set; }
    public DateTimeOffset ExecutadoEm { get; set; }
    public long DuracaoMs { get; set; }

    /// <summary>false = erro de layout bloqueante.</summary>
    public bool Sucesso { get; set; }

    /// <summary>Bloqueiam o envio. Mensagens sem dados pessoais: só página, linha e coluna.</summary>
    public List<ErroImportacao> ErrosLayout { get; set; } = new();

    public List<ErroImportacao> Avisos { get; set; } = new();

    public ContagensProcessamento Contagens { get; set; } = new();
}

/// <summary>Erro ou aviso de importação (ErroImportacaoDto). Guardado em jsonb no <see cref="Processamento"/>.</summary>
public sealed class ErroImportacao
{
    public ArquivoErroImportacao Arquivo { get; set; }

    /// <summary>"Planilha linha 37, coluna FALTA (DIA)", "Ponto pág. 42".</summary>
    public string Local { get; set; } = string.Empty;

    public string Codigo { get; set; } = string.Empty;
    public string Mensagem { get; set; } = string.Empty;
}

/// <summary>Contagens do ResultadoProcessamentoDto (docs/02 seção 3.6, v0.7). Guardadas em jsonb.</summary>
public sealed class ContagensProcessamento
{
    public int ColaboradoresPlanilha { get; set; }
    public int CartoesLidos { get; set; }
    public int DiasLidos { get; set; }

    /// <summary>Na etapa 2: dias do ponto interpretados como ocorrência (D7 de 04/12).</summary>
    public int Ocorrencias { get; set; }

    /// <summary>Na etapa 2: dias do ponto com "Cob.:" ou "Sub.:" (D7).</summary>
    public int Coberturas { get; set; }

    /// <summary>Passo 4 da seção 3.6 (etapa 3): zero na etapa 2 (D7).</summary>
    public int AnexosVinculados { get; set; }
    public int AnexosSemVinculo { get; set; }

    public int PaginasPdf { get; set; }
    public int LinhasPlanilhaConfirmadas { get; set; }

    /// <summary>Sugerido + SemSugestao.</summary>
    public int LinhasPlanilhaPendentes { get; set; }

    public int PaginasAnexasConfirmadas { get; set; }

    /// <summary>Sugerido + SemSugestao (as descartadas não contam como pendentes).</summary>
    public int PaginasAnexasPendentes { get; set; }

    public int CartoesSemAssinatura { get; set; }

    /// <summary>Passo 7 da seção 3.6 (etapa 3a, passo 5). Execuções antigas, gravadas sem o campo, leem zero.</summary>
    public ContagemPendencias Pendencias { get; set; } = new();
}

/// <summary>
/// <c>pendencias</c> do ResultadoProcessamentoDto: o que a reconciliação da seção 3.8 fez nesta execução.
/// <see cref="PorRegra"/> conta as pendências e avisos automáticos que a execução gerou (novas + mantidas).
/// </summary>
public sealed class ContagemPendencias
{
    public int Novas { get; set; }
    public int Mantidas { get; set; }
    public int ResolvidasPorReprocessamento { get; set; }
    public Dictionary<RegraId, int> PorRegra { get; set; } = new();
}
