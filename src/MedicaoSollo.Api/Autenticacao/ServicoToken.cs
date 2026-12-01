using System.Text;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace MedicaoSollo.Api.Autenticacao;

/// <summary>Gera o JWT com sub, perfil e contratoIds (mais nome e e-mail, para exibição).</summary>
public sealed class ServicoToken(IOptions<OpcoesJwt> opcoes, TimeProvider tempo)
{
    public (string Token, DateTimeOffset ExpiraEm) Gerar(Usuario usuario, IEnumerable<Guid> contratoIds)
    {
        var config = opcoes.Value;
        var agora = tempo.GetUtcNow();
        var expiraEm = agora.AddMinutes(config.ExpiracaoMinutos);

        var descritor = new SecurityTokenDescriptor
        {
            Issuer = config.Emissor,
            Audience = config.Audiencia,
            IssuedAt = agora.UtcDateTime,
            NotBefore = agora.UtcDateTime,
            Expires = expiraEm.UtcDateTime,
            Claims = new Dictionary<string, object>
            {
                [ClaimsJwt.Sub] = usuario.Id.ToString(),
                [ClaimsJwt.Perfil] = usuario.Perfil.ToString(),
                // Array no JSON do token; ao validar, vira uma claim "contratoIds" por item.
                [ClaimsJwt.ContratoIds] = contratoIds.Select(id => id.ToString()).ToArray(),
                [ClaimsJwt.Nome] = usuario.Nome,
                [ClaimsJwt.Email] = usuario.Email,
            },
            SigningCredentials = new SigningCredentials(CriarChave(config.Chave), SecurityAlgorithms.HmacSha256),
        };

        var token = new JsonWebTokenHandler().CreateToken(descritor);
        return (token, expiraEm);
    }

    internal static SymmetricSecurityKey CriarChave(string chave) => new(Encoding.UTF8.GetBytes(chave));
}
