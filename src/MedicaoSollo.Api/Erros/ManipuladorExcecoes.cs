using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace MedicaoSollo.Api.Erros;

/// <summary>
/// Converte exceções de domínio em ProblemDetails. As demais exceções seguem para o
/// handler padrão, que responde 500 sem expor detalhes internos.
/// </summary>
public sealed class ManipuladorExcecoes(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, titulo, detalhe) = exception switch
        {
            TransicaoInvalidaException => (StatusCodes.Status409Conflict, "Transição de status não permitida", exception.Message),
            ExcecaoDominio => (StatusCodes.Status422UnprocessableEntity, "Regra de negócio violada", exception.Message),
            // Corpo acima do [RequestSizeLimit] do upload: 413 em vez de 500.
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => (
                StatusCodes.Status413PayloadTooLarge,
                "Arquivo grande demais",
                "O envio passou do tamanho máximo aceito para este tipo de arquivo."),
            _ => (0, string.Empty, string.Empty),
        };

        if (status == 0)
        {
            return false;
        }

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Title = titulo,
                Detail = detalhe,
            },
        });
    }
}
