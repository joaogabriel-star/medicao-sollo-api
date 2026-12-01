namespace MedicaoSollo.Api.Autenticacao;

/// <summary>
/// Configuração do JWT (seção "Jwt"). A <see cref="Chave"/> é segredo: só por
/// dotnet user-secrets ou variável de ambiente Jwt__Chave, nunca no appsettings.json.
/// </summary>
public sealed class OpcoesJwt
{
    public const string Secao = "Jwt";
    public const int TamanhoMinimoChaveBytes = 32; // HS256 exige ao menos 256 bits.

    public string Emissor { get; set; } = "medicao-sollo-api";
    public string Audiencia { get; set; } = "medicao-sollo-web";
    public string Chave { get; set; } = string.Empty;
    public int ExpiracaoMinutos { get; set; } = 480;
}

/// <summary>Nomes das claims do token (docs/02 seção 1).</summary>
public static class ClaimsJwt
{
    public const string Sub = "sub";
    public const string Perfil = "perfil";
    public const string ContratoIds = "contratoIds";
    public const string Nome = "nome";
    public const string Email = "email";
}
