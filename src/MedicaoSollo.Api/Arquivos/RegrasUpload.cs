using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Arquivos;

/// <summary>
/// Regras de upload da docs/02 seção 3.5: extensões aceitas, limite de tamanho e a assinatura
/// (primeiros bytes) que o conteúdo precisa ter. A extensão sozinha não basta: um arquivo renomeado é recusado.
/// </summary>
public static class RegrasUpload
{
    public const long Megabyte = 1024 * 1024;
    public const long LimitePlanilha = 20 * Megabyte;
    /// <summary>docs/02 3.5 (08/12): 300 MB (era 100). Vale para a validação e, com a folga, para o Kestrel e o multipart.</summary>
    public const long LimitePonto = 300 * Megabyte;
    /// <summary>Anexo do fluxo antigo (competência, <c>POST /competencias/{id}/arquivos</c>). Não muda com a 17/12.</summary>
    public const long LimiteAnexo = 10 * Megabyte;

    /// <summary>
    /// Pedido de 17/12 (atestados escaneados): cada arquivo do registro de ausência (documentos, e-mail de dispensa e
    /// ponto de quem cobriu) até 100 MB. Único lugar do limite do fluxo da preposta: validação, mensagem e Kestrel.
    /// </summary>
    public const long LimiteAnexoRegistro = 100 * Megabyte;

    /// <summary>Teto da requisição inteira do registro de ausência (vários arquivos): 500 MB (17/12).</summary>
    public const long LimiteRequisicaoRegistro = 500 * Megabyte;

    /// <summary>Folga para os cabeçalhos do multipart, no limite da requisição inteira.</summary>
    public const long FolgaMultipart = 1 * Megabyte;

    /// <summary>O PDF pode ter alguns bytes antes de "%PDF-"; a especificação tolera até 1024.</summary>
    public const int BytesCabecalho = 1024;

    private static ReadOnlySpan<byte> Zip => [0x50, 0x4B, 0x03, 0x04]; // xlsx é um zip
    private static ReadOnlySpan<byte> Pdf => "%PDF-"u8;
    private static ReadOnlySpan<byte> Png => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static ReadOnlySpan<byte> Jpeg => [0xFF, 0xD8, 0xFF];

    public static long Limite(TipoArquivo tipo) => tipo switch
    {
        TipoArquivo.PlanilhaMedicao => LimitePlanilha,
        TipoArquivo.PontoPdf => LimitePonto,
        TipoArquivo.Anexo => LimiteAnexo,
        _ => throw new ArgumentOutOfRangeException(nameof(tipo), tipo, "Tipo sem upload."),
    };

    public static IReadOnlyList<string> Extensoes(TipoArquivo tipo) => tipo switch
    {
        TipoArquivo.PlanilhaMedicao => [".xlsx"],
        TipoArquivo.PontoPdf => [".pdf"],
        TipoArquivo.Anexo => [".pdf", ".jpg", ".jpeg", ".png"],
        _ => [],
    };

    /// <summary>Confere se o início do conteúdo corresponde à extensão.</summary>
    public static bool AssinaturaConfere(string extensao, ReadOnlySpan<byte> cabecalho) => extensao switch
    {
        ".xlsx" => cabecalho.StartsWith(Zip),
        ".pdf" => cabecalho.IndexOf(Pdf) >= 0,
        ".png" => cabecalho.StartsWith(Png),
        ".jpg" or ".jpeg" => cabecalho.StartsWith(Jpeg),
        _ => false,
    };

    public static string ContentType(string extensao) => extensao switch
    {
        ".pdf" => "application/pdf",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document", // 4-G: ofício e relatório
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        _ => "application/octet-stream",
    };

    /// <summary>Planilha e ponto têm uma só versão vigente por competência; anexos convivem.</summary>
    public static bool TemVersaoUnica(TipoArquivo tipo) => tipo is TipoArquivo.PlanilhaMedicao or TipoArquivo.PontoPdf;
}
