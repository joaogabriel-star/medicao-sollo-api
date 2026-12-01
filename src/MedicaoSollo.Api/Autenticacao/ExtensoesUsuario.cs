using System.Security.Claims;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Autenticacao;

/// <summary>Leitura das claims do usuário autenticado.</summary>
public static class ExtensoesUsuario
{
    public static Guid ObterUsuarioId(this ClaimsPrincipal usuario)
    {
        var valor = usuario.FindFirst(ClaimsJwt.Sub)?.Value;
        return Guid.TryParse(valor, out var id)
            ? id
            : throw new InvalidOperationException("Token sem a claim 'sub' válida.");
    }

    public static Perfil ObterPerfil(this ClaimsPrincipal usuario)
    {
        var valor = usuario.FindFirst(ClaimsJwt.Perfil)?.Value;
        return Enum.TryParse<Perfil>(valor, ignoreCase: false, out var perfil)
            ? perfil
            : throw new InvalidOperationException("Token sem a claim 'perfil' válida.");
    }

    public static string ObterNome(this ClaimsPrincipal usuario) =>
        usuario.FindFirst(ClaimsJwt.Nome)?.Value ?? string.Empty;

    public static IReadOnlyList<Guid> ObterContratoIds(this ClaimsPrincipal usuario) =>
        usuario.FindAll(ClaimsJwt.ContratoIds)
            .Select(c => Guid.TryParse(c.Value, out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)
            .Distinct()
            .ToList();

    public static bool PodeAcessarContrato(this ClaimsPrincipal usuario, Guid contratoId) =>
        usuario.ObterContratoIds().Contains(contratoId);
}
