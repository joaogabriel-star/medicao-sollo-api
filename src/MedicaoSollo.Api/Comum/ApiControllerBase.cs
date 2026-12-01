using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Domain.Enums;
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

    protected ObjectResult Conflito(string detalhe) =>
        Problem(statusCode: StatusCodes.Status409Conflict, title: "Conflito", detail: detalhe);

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
