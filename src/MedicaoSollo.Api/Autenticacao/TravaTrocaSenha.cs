using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Autenticacao;

/// <summary>Rota que responde mesmo com a troca de senha pendente: <c>/auth/me</c> e <c>/auth/trocar-senha</c>.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
public sealed class LiberadaNaTrocaDeSenhaAttribute : Attribute;

/// <summary>
/// D35 (coordenação 11/12): com <c>deveTrocarSenha</c> ligado, toda rota autenticada responde 403
/// <c>TROCA_SENHA_OBRIGATORIA</c>, menos as marcadas com <see cref="LiberadaNaTrocaDeSenhaAttribute"/>. Rotas anônimas
/// (login, /health, conteúdo de download) não passam por aqui. O logout é só do front (o token é descartado lá).
/// </summary>
/// <remarks>
/// O flag é lido do banco a cada requisição, não do token: a troca libera na hora (sem novo login) e a redefinição pelo
/// admin trava na hora quem já estava logado. Roda depois da autorização, então 401 e 403 de política vêm antes.
/// </remarks>
public static class TravaTrocaSenha
{
    public const string Codigo = "TROCA_SENHA_OBRIGATORIA";

    public static IApplicationBuilder UseTravaTrocaSenha(this IApplicationBuilder app) =>
        app.Use(async (contexto, proximo) =>
        {
            if (await DeveBarrarAsync(contexto))
            {
                await EscreverProblemaAsync(contexto);
                return;
            }

            await proximo(contexto);
        });

    private static async Task<bool> DeveBarrarAsync(HttpContext contexto)
    {
        var endpoint = contexto.GetEndpoint();
        if (endpoint is null
            || contexto.User.Identity?.IsAuthenticated != true
            || endpoint.Metadata.GetMetadata<LiberadaNaTrocaDeSenhaAttribute>() is not null
            || endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() is not null)
        {
            return false;
        }

        var id = contexto.User.ObterUsuarioId();
        var db = contexto.RequestServices.GetRequiredService<MedicaoSolloDbContext>();
        return await db.Usuarios.AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => u.DeveTrocarSenha)
            .SingleOrDefaultAsync(contexto.RequestAborted);
    }

    private static async Task EscreverProblemaAsync(HttpContext contexto)
    {
        var problema = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Troca de senha obrigatória",
            Detail = "Troque a senha temporária antes de continuar (POST /api/v1/auth/trocar-senha).",
            Instance = contexto.Request.Path,
        };
        problema.Extensions["codigo"] = Codigo;

        contexto.Response.StatusCode = StatusCodes.Status403Forbidden;
        var servico = contexto.RequestServices.GetRequiredService<IProblemDetailsService>();
        await servico.WriteAsync(new ProblemDetailsContext { HttpContext = contexto, ProblemDetails = problema });
    }
}
