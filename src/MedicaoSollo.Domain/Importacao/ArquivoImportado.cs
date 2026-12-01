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

    /// <summary>Caminho no bucket privado do Supabase Storage.</summary>
    public string CaminhoStorage { get; set; } = string.Empty;

    public long TamanhoBytes { get; set; }

    /// <summary>Hash SHA-256 em hexadecimal minúsculo (64 caracteres).</summary>
    public string Sha256 { get; set; } = string.Empty;

    public int Versao { get; set; } = 1;
    public bool Vigente { get; set; } = true;

    /// <summary>Extraídos do nome padronizado do anexo (CPF_AAAAMMDD_TIPO.ext).</summary>
    public Guid? ColaboradorId { get; set; }
    public DateOnly? Data { get; set; }

    public Guid EnviadoPorId { get; set; }
    public DateTimeOffset EnviadoEm { get; set; }

    /// <summary>Exclusão lógica (só em Rascunho).</summary>
    public bool Excluido { get; set; }
    public DateTimeOffset? ExcluidoEm { get; set; }
    public Guid? ExcluidoPorId { get; set; }
}
