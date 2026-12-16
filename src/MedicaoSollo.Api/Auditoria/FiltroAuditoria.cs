using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace MedicaoSollo.Api.Auditoria;

/// <summary>
/// Grava o LogAcesso (cláusula 11.10): usuário, perfil, ação (método + rota), entidade, id, IP e data e hora.
/// Roda depois da ação, para saber o resultado (código HTTP) e o id de entidades recém-criadas.
/// </summary>
public sealed class FiltroAuditoria(
    IServiceScopeFactory escopos,
    TimeProvider tempo,
    ILogger<FiltroAuditoria> logger) : IAsyncActionFilter
{
    /// <summary>Chave em HttpContext.Items: id da entidade criada (string).</summary>
    public const string ChaveEntidadeId = "auditoria.entidadeId";

    /// <summary>Chave em HttpContext.Items: objeto com detalhes (ex.: valor antigo e novo), serializado em JSON.</summary>
    public const string ChaveDetalhes = "auditoria.detalhes";

    /// <summary>Chave em HttpContext.Items: finalidade do acesso (texto).</summary>
    public const string ChaveFinalidade = "auditoria.finalidade";

    /// <summary>
    /// Chave em HttpContext.Items: descrição da ação que substitui a de <see cref="AcoesLegiveis"/> (ex.: "Medição: geração
    /// da planilha (forçada)"). Só texto fixo do código, nunca dado digitado.
    /// </summary>
    public const string ChaveAcao = "auditoria.acao";

    private static readonly JsonSerializerOptions OpcoesJson = CriarOpcoesJson();

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executado = await next();

        var http = context.HttpContext;
        var atributo = context.ActionDescriptor.EndpointMetadata.OfType<AuditarAttribute>().LastOrDefault();

        if (atributo is { Ignorar: true } || http.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        var leitura = HttpMethods.IsGet(http.Request.Method) || HttpMethods.IsHead(http.Request.Method);
        if (leitura && atributo is not { RegistrarLeitura: true })
        {
            return;
        }

        var log = new LogAcesso
        {
            UsuarioId = http.User.ObterUsuarioId(),
            UsuarioNome = http.User.ObterNome(),
            Perfil = http.User.ObterPerfil(),
            Acao = AcoesLegiveis.Montar(
                http.Request.Method, context.ActionDescriptor.AttributeRouteInfo?.Template, http.Items[ChaveAcao] as string),
            Entidade = atributo?.Entidade ?? context.Controller.GetType().Name.Replace("Controller", string.Empty),
            EntidadeId = ObterEntidadeId(context, atributo),
            Finalidade = http.Items[ChaveFinalidade] as string,
            Ip = http.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
            Em = tempo.GetUtcNow(),
            StatusHttp = executado.Exception is not null && !executado.ExceptionHandled
                ? null
                : (executado.Result as IStatusCodeActionResult)?.StatusCode ?? StatusCodes.Status200OK,
            Detalhes = http.Items.TryGetValue(ChaveDetalhes, out var detalhes) && detalhes is not null
                ? JsonSerializer.Serialize(detalhes, OpcoesJson)
                : null,
        };

        try
        {
            // Escopo próprio: não mistura com mudanças pendentes do DbContext da ação.
            await using var escopo = escopos.CreateAsyncScope();
            var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
            db.LogsAcesso.Add(log);
            await db.SaveChangesAsync(http.RequestAborted);
        }
        catch (Exception ex)
        {
            // Protótipo: a falha de auditoria é registrada no log da aplicação, sem derrubar a requisição.
            logger.LogError(ex, "Falha ao gravar LogAcesso de {Acao}", log.Acao);
        }
    }

    private static string? ObterEntidadeId(ActionExecutingContext context, AuditarAttribute? atributo)
    {
        if (context.HttpContext.Items[ChaveEntidadeId] is string idCriado)
        {
            return idCriado;
        }

        if (atributo?.ParametroId is { } parametro && context.RouteData.Values.TryGetValue(parametro, out var valor))
        {
            return valor?.ToString();
        }

        return null;
    }

    private static JsonSerializerOptions CriarOpcoesJson()
    {
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opcoes.Converters.Add(new JsonStringEnumConverter());
        return opcoes;
    }
}
