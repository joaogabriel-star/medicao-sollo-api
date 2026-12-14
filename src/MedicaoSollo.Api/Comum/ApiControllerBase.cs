using MedicaoSollo.Api.Arquivos;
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

    /// <summary>
    /// Validação comum das importações de planilha (ATIVOS, cadastro, ponto): 400 (sem arquivo, extensão, conteúdo que
    /// não é .xlsx) → 413 → 422 (usuário com mais de um contrato). Devolve o conteúdo em memória, na posição 0.
    /// Mensagens citam só a extensão, nunca o nome do arquivo.
    /// </summary>
    protected async Task<(MemoryStream? Conteudo, ActionResult? Problema)> LerPlanilhaEnviadaAsync(IFormFile? arquivo, CancellationToken ct)
    {
        if (arquivo is null || arquivo.Length == 0)
        {
            return (null, ErroDeValidacao([("arquivo", "Envie a planilha (.xlsx) no campo 'arquivo'.")]));
        }

        var extensao = Path.GetExtension(arquivo.FileName).ToLowerInvariant();
        if (extensao != ".xlsx")
        {
            return (null, ErroDeValidacao([("arquivo", $"Extensão '{extensao}' não aceita aqui. Use: .xlsx.")]));
        }

        if (arquivo.Length > RegrasUpload.LimitePlanilha)
        {
            return (null, Problem(
                statusCode: StatusCodes.Status413PayloadTooLarge,
                title: "Arquivo grande demais",
                detail: $"O limite para a planilha é de {RegrasUpload.LimitePlanilha / RegrasUpload.Megabyte} MB."));
        }

        var conteudo = new MemoryStream((int)arquivo.Length);
        await using (var leitura = arquivo.OpenReadStream())
        {
            await leitura.CopyToAsync(conteudo, ct);
        }

        if (!RegrasUpload.AssinaturaConfere(extensao, conteudo.GetBuffer().AsSpan(0, (int)Math.Min(conteudo.Length, RegrasUpload.BytesCabecalho))))
        {
            await conteudo.DisposeAsync();
            return (null, ErroDeValidacao([("arquivo", "O conteúdo não corresponde a um arquivo .xlsx.")]));
        }

        if (ContratoIdsUsuario.Count != 1)
        {
            await conteudo.DisposeAsync();
            return (null, Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Regra de negócio violada",
                detail: "A importação vale para um contrato só, e o usuário tem acesso a mais de um."));
        }

        conteudo.Position = 0;
        return (conteudo, null);
    }

    /// <summary>
    /// Rotas D35 que valem para o contrato do usuário (ex.: traduções do ponto): 422 se ele tiver acesso a mais de um
    /// (ou a nenhum).
    /// </summary>
    protected ObjectResult? ExigirContratoUnico(out Guid contratoId)
    {
        if (ContratoIdsUsuario.Count != 1)
        {
            contratoId = Guid.Empty;
            return Problem(
                statusCode: StatusCodes.Status422UnprocessableEntity,
                title: "Regra de negócio violada",
                detail: "Esta operação vale para um contrato só, e o usuário tem acesso a mais de um.");
        }

        contratoId = ContratoIdsUsuario[0];
        return null;
    }

    /// <summary>Informa ao filtro de auditoria o id de uma entidade recém-criada.</summary>
    protected void AuditarEntidadeCriada(Guid id) => HttpContext.Items[FiltroAuditoria.ChaveEntidadeId] = id.ToString();

    /// <summary>Anexa detalhes ao LogAcesso desta requisição (ex.: valor antigo e novo).</summary>
    protected void AuditarDetalhes(object detalhes) => HttpContext.Items[FiltroAuditoria.ChaveDetalhes] = detalhes;
}
