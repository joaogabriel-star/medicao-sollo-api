using MedicaoSollo.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

namespace MedicaoSollo.Api.Autenticacao;

/// <summary>
/// Rota antiga que a preposta também usa (D35): <c>/auth/me</c>, download de arquivo. As rotas novas não precisam do
/// atributo: as políticas D35 (<see cref="Politicas.DoFluxoPreposta"/>) já liberam.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class AcessoPrepostaAttribute : Attribute;

/// <summary>Faz parte da política padrão (o <c>[Authorize]</c> da <c>ApiControllerBase</c>).</summary>
public sealed class RequisitoRotaDaPreposta : IAuthorizationRequirement;

/// <summary>
/// D35 (docs/04 seção 2): a preposta só pode colaboradores, ausências, Excel do ponto e o pacote do dia 28. As rotas
/// antigas "todos" (competências, medição, pendências...) passavam por qualquer usuário autenticado; sem esta trava,
/// ela as veria. Os outros perfis seguem como antes.
/// </summary>
public sealed class TravaRotasPreposta : AuthorizationHandler<RequisitoRotaDaPreposta>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, RequisitoRotaDaPreposta requirement)
    {
        if (!context.User.IsInRole(nameof(Perfil.Preposta)) || RotaLiberada(context.Resource))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask; // sem Succeed: 403
    }

    public static bool RotaLiberada(object? recurso)
    {
        var endpoint = recurso switch
        {
            HttpContext http => http.GetEndpoint(),
            Endpoint e => e,
            _ => null,
        };
        if (endpoint is null)
        {
            return false;
        }

        return endpoint.Metadata.GetMetadata<AcessoPrepostaAttribute>() is not null
               || endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().Any(a => a.Policy is { } p && Politicas.DoFluxoPreposta.Contains(p));
    }
}
