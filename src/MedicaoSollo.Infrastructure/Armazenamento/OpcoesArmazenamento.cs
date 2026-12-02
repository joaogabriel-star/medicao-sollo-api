namespace MedicaoSollo.Infrastructure.Armazenamento;

/// <summary>
/// Configuração do armazenamento (seção "Armazenamento"). Os dois valores são locais da máquina e
/// ficam só em user-secrets ou variáveis de ambiente (Armazenamento__Pasta, Armazenamento__ChaveUrl).
/// </summary>
public sealed class OpcoesArmazenamento
{
    public const string Secao = "Armazenamento";
    public const int TamanhoMinimoChaveBytes = 32;

    /// <summary>Pasta raiz dos arquivos, fora do repositório (ex.: C:\dev\medicao-sollo-arquivos).</summary>
    public string Pasta { get; set; } = string.Empty;

    /// <summary>Chave HMAC que assina as URLs temporárias de download. Segredo, com ao menos 32 bytes.</summary>
    public string ChaveUrl { get; set; } = string.Empty;

    /// <summary>Validade da URL de download (docs/02: 5 minutos).</summary>
    public int ValidadeUrlMinutos { get; set; } = 5;
}
