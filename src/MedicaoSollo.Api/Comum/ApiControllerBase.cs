using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// Base dos controllers: exige autenticação por padrão e expõe os dados do usuário do token.
/// </summary>
[ApiController]
[Authorize]
public abstract class ApiControllerBase : ControllerBase
{
    protected Guid UsuarioId => User.ObterUsuarioId();
    protected Perfil PerfilUsuario => User.ObterPerfil();
    protected IReadOnlyList<Guid> ContratoIdsUsuario => User.ObterContratoIds();

    protected bool PodeAcessarContrato(Guid contratoId) => User.PodeAcessarContrato(contratoId);

    /// <summary>
    /// 404 também para recurso de outro contrato: não revela se ele existe.
    /// </summary>
    protected ObjectResult NaoEncontrado(string recurso) =>
        Problem(
            statusCode: StatusCodes.Status404NotFound,
            title: "Não encontrado",
            detail: $"{recurso} não encontrado(a) ou fora dos contratos do usuário.");

    protected ObjectResult Proibido(string detalhe) =>
        Problem(statusCode: StatusCodes.Status403Forbidden, title: "Acesso negado", detail: detalhe);

    /// <summary>
    /// Segunda camada da policy <see cref="Politicas.OperarEnvio"/>: na Fase 1 (<c>solloOperaEnvio = false</c>), a Sollo
    /// recebe 403. Devolve <c>null</c> quando pode seguir. Chame DEPOIS de conferir o acesso ao contrato (404 vem antes).
    /// </summary>
    protected async Task<ObjectResult?> ExigirOperacaoEnvioAsync(MedicaoSolloDbContext db, Guid contratoId, CancellationToken ct)
    {
        if (OperacaoEnvio.Permitida(PerfilUsuario, await db.SolloOperaEnvioAsync(contratoId, ct)))
        {
            return null;
        }

        return Proibido("Neste contrato, o envio da competência é operado pela fiscalização (parâmetro solloOperaEnvio desligado).");
    }

    protected ObjectResult Conflito(string detalhe) =>
        Problem(statusCode: StatusCodes.Status409Conflict, title: "Conflito", detail: detalhe);

    /// <summary>
    /// 409 com o campo <c>codigo</c> no ProblemDetails (docs/02 3.5-A, v0.8), para o front distinguir os casos sem ler o
    /// texto. <paramref name="extras"/> entram como campos adicionais (ex.: <c>colaborador</c>).
    /// </summary>
    protected ObjectResult Conflito(string detalhe, string codigo, params (string Campo, object Valor)[] extras)
    {
        var resultado = Conflito(detalhe);
        if (resultado.Value is ProblemDetails problema)
        {
            problema.Extensions["codigo"] = codigo;
            foreach (var (campo, valor) in extras)
            {
                problema.Extensions[campo] = valor;
            }
        }

        return resultado;
    }

    protected ActionResult ErroDeValidacao(IEnumerable<(string Campo, string Mensagem)> erros)
    {
        foreach (var (campo, mensagem) in erros)
        {
            ModelState.AddModelError(campo, mensagem);
        }

        return ValidationProblem(ModelState);
    }

    /// <summary>Informa ao filtro de auditoria o id de uma entidade recém-criada.</summary>
    protected void AuditarEntidadeCriada(Guid id) => HttpContext.Items[FiltroAuditoria.ChaveEntidadeId] = id.ToString();

    /// <summary>Anexa detalhes ao LogAcesso desta requisição (ex.: valor antigo e novo).</summary>
    protected void AuditarDetalhes(object detalhes) => HttpContext.Items[FiltroAuditoria.ChaveDetalhes] = detalhes;
}
