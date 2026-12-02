using System.Buffers.Binary;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using MedicaoSollo.Infrastructure.Armazenamento;
using Microsoft.Extensions.Options;

namespace MedicaoSollo.Api.Arquivos;

/// <summary>
/// Token das URLs temporárias de download (docs/02 seção 3.5). Faz com a pasta local o papel que a URL
/// assinada do bucket fará no deploy: quem tem a URL abre o arquivo sem cabeçalho Authorization, por pouco tempo.
/// <para>
/// Formato: base64url(arquivoId | usuarioId | expiraEm em segundos Unix) + "." + base64url(HMAC-SHA256).
/// A autorização e o LogAcesso acontecem antes, em GET /arquivos/{id}/download, que exige login.
/// </para>
/// </summary>
public sealed class AssinadorUrlDownload(IOptions<OpcoesArmazenamento> opcoes)
{
    private const int TamanhoPayload = 16 + 16 + 8;
    private const int TamanhoMaximoToken = 200;

    private byte[] Chave => Encoding.UTF8.GetBytes(opcoes.Value.ChaveUrl);

    public string Gerar(Guid arquivoId, Guid usuarioId, DateTimeOffset expiraEm)
    {
        Span<byte> payload = stackalloc byte[TamanhoPayload];
        arquivoId.TryWriteBytes(payload[..16]);
        usuarioId.TryWriteBytes(payload[16..32]);
        BinaryPrimitives.WriteInt64BigEndian(payload[32..], expiraEm.ToUnixTimeSeconds());

        var assinatura = HMACSHA256.HashData(Chave, payload);
        return $"{Base64Url.EncodeToString(payload)}.{Base64Url.EncodeToString(assinatura)}";
    }

    /// <summary>Verdadeiro se o token foi gerado com a chave atual e ainda não venceu.</summary>
    public bool TentarValidar(string? token, DateTimeOffset agora, out Guid arquivoId, out Guid usuarioId)
    {
        arquivoId = Guid.Empty;
        usuarioId = Guid.Empty;

        if (string.IsNullOrEmpty(token) || token.Length > TamanhoMaximoToken)
        {
            return false;
        }

        var partes = token.Split('.');
        if (partes.Length != 2)
        {
            return false;
        }

        byte[] payload;
        byte[] assinatura;
        try
        {
            payload = Base64Url.DecodeFromChars(partes[0]);
            assinatura = Base64Url.DecodeFromChars(partes[1]);
        }
        catch (FormatException)
        {
            return false;
        }

        if (payload.Length != TamanhoPayload)
        {
            return false;
        }

        // Comparação em tempo constante: não revela quantos bytes da assinatura estavam certos.
        var esperada = HMACSHA256.HashData(Chave, payload);
        if (!CryptographicOperations.FixedTimeEquals(esperada, assinatura))
        {
            return false;
        }

        var expiraEm = DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64BigEndian(payload.AsSpan(32)));
        if (agora >= expiraEm)
        {
            return false;
        }

        arquivoId = new Guid(payload.AsSpan(0, 16));
        usuarioId = new Guid(payload.AsSpan(16, 16));
        return true;
    }
}
