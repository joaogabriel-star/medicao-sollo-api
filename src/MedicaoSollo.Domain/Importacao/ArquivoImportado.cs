using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Importacao;

/// <summary>
/// Arquivo recebido ou gerado (planilha, PDF de ponto, anexo, NF, saída).
/// O original é guardado sem alteração, com SHA-256 (D1). Etapa 2.
/// </summary>
public sealed class ArquivoImportado : EntidadeBase
{
    /// <summary>Nulo para arquivos fora de uma competência (ex.: comprovante de qualificação).</summary>
    public Guid? CompetenciaId { get; set; }

    public TipoArquivo Tipo { get; set; }
    public TipoAnexo? TipoAnexo { get; set; }
    public string NomeOriginal { get; set; } = string.Empty;

    /// <summary>
    /// Caminho relativo no armazenamento (pasta local no desenvolvimento; bucket privado no deploy, D23).
    /// Formato "{contratoId}/{competenciaId}/{arquivoId}.{ext}": o nome original nunca entra no caminho,
    /// porque nomes de anexo costumam carregar dados pessoais.
    /// </summary>
    public string CaminhoStorage { get; set; } = string.Empty;

    public long TamanhoBytes { get; set; }

    /// <summary>Hash SHA-256 em hexadecimal minúsculo (64 caracteres).</summary>
    public string Sha256 { get; set; } = string.Empty;

    public int Versao { get; set; } = 1;
    public bool Vigente { get; set; } = true;

    /// <summary>Informados no envio do anexo (docs/02 v0.7, seção 3.5). Opcionais.</summary>
    public Guid? ColaboradorId { get; set; }
    public DateOnly? Data { get; set; }

    /// <summary>
    /// D35 (M1): documento ou e-mail de dispensa de um registro de ausência. Esses arquivos não têm competência
    /// (<see cref="CompetenciaId"/> nulo); são os únicos que a preposta pode baixar.
    /// </summary>
    public Guid? RegistroAusenciaId { get; set; }

    /// <summary>
    /// docs/04 4-C (14/12): o ponto de quem cobriu, um por registro. Não é documento da ausência: fica fora dos
    /// <c>arquivos</c>, do limite de documentos, do <c>semDocumento</c> e do PDF do dia 28. O <c>TipoAnexo</c> fica
    /// <c>Outro</c> (o enum é do contrato da docs/02).
    /// </summary>
    public bool PontoCobertura { get; set; }

    public Guid EnviadoPorId { get; set; }
    public DateTimeOffset EnviadoEm { get; set; }

    /// <summary>
    /// Exclusão lógica (só em Rascunho). Excluir a versão vigente não reativa outra: a competência fica sem
    /// aquele arquivo até um novo envio. Reenviar o mesmo SHA-256 restaura o registro existente.
    /// </summary>
    public bool Excluido { get; set; }
    public DateTimeOffset? ExcluidoEm { get; set; }
    public Guid? ExcluidoPorId { get; set; }
}
