using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// D35 (docs/04 seção 4, M1): colaboradores ativos, para a preposta (RH) e o admin. O contrato vem do token (o usuário
/// tem um só; com mais de um, as listas juntam os contratos dele). Todo acesso devolve dados pessoais: auditado. O CPF
/// nunca volta inteiro (só <c>cpfMascarado</c>) e nunca vai para o log.
/// </summary>
public sealed class ColaboradoresAtivosController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    private const int TamanhoNome = 200;
    private const int TamanhoMatricula = 30;
    private const int TamanhoBusca = 100;

    /// <summary>Lista e busca por nome, CPF ou matrícula (<c>?q=</c>); <c>?ativo=true|false</c>. Lista simples, por nome.</summary>
    [HttpGet("api/v1/colaboradores")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    public async Task<ActionResult<IReadOnlyList<ColaboradorAtivoDto>>> Listar(
        [FromQuery] string? q, [FromQuery] bool? ativo, CancellationToken ct)
    {
        if (q is { Length: > TamanhoBusca })
        {
            return ErroDeValidacao([("q", $"Use até {TamanhoBusca} caracteres na busca.")]);
        }

        var contratos = ContratoIdsUsuario.ToList();
        var todos = await db.Colaboradores.AsNoTracking().Where(c => contratos.Contains(c.ContratoId)).ToListAsync(ct);
        var hoje = tempo.HojeEmBrasilia();
        var filtrados = BuscaColaboradores.Filtrar(todos, q, ativo, hoje);
        var cargos = await CargosAsync(filtrados, ct);
        return Ok(filtrados.Select(c => c.ParaAtivoDto(cargos, hoje)).ToList());
    }

    /// <summary>Cargos dos contratos do usuário, para a admissão: <c>{ id, nome }[]</c>, por nome.</summary>
    [HttpGet("api/v1/cargos")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    public async Task<ActionResult<IReadOnlyList<CargoResumoDto>>> ListarCargos(CancellationToken ct)
    {
        var contratos = ContratoIdsUsuario.ToList();
        var cargos = await db.Cargos.AsNoTracking()
            .Where(c => contratos.Contains(c.ContratoId))
            .Select(c => new CargoResumoDto(c.Id, c.Nome))
            .ToListAsync(ct);

        // Ordem pelo nome sem acento, aqui e não no banco (a ordenação do Postgres depende da collation).
        return Ok(cargos.OrderBy(c => TextoNormalizado.Normalizar(c.Nome), StringComparer.Ordinal).ThenBy(c => c.Id).ToList());
    }

    /// <summary>
    /// Admissão à mão. Ordem: 400 (nome, CPF, cargo, admissão, tamanhos) → 422 (cargo fora dos contratos do usuário)
    /// → 409 <c>CPF_EXISTENTE</c> (com o <c>colaborador</c> que já tem o CPF, mascarado). O contrato é o do cargo.
    /// </summary>
    [HttpPost("api/v1/colaboradores")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("Colaborador")]
    [ProducesResponseType<ColaboradorAtivoDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ColaboradorAtivoDto>> Admitir(AdmitirColaboradorRequest corpo, CancellationToken ct)
    {
        var erros = ValidarDados(corpo.Nome, corpo.Matricula);
        var problemaCpf = Cpf.Validar(corpo.Cpf);
        if (problemaCpf != ProblemaCpf.Nenhum)
        {
            erros.Add(("cpf", MensagensCpf.Para(problemaCpf)));
        }

        if (corpo.CargoId is null)
        {
            erros.Add(("cargoId", "Informe o cargo."));
        }

        if (corpo.Admissao is null)
        {
            erros.Add(("admissao", "Informe a data de admissão."));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var cargo = await db.Cargos.AsNoTracking().SingleOrDefaultAsync(c => c.Id == corpo.CargoId, ct);
        if (cargo is null || !PodeAcessarContrato(cargo.ContratoId))
        {
            return Regra("O cargo informado não existe nos contratos do usuário.");
        }

        var digitos = Cpf.Digitos(corpo.Cpf);
        var formatado = Cpf.Formatar(digitos);
        var existente = await db.Colaboradores.AsNoTracking()
            .FirstOrDefaultAsync(c => c.ContratoId == cargo.ContratoId && (c.Cpf == formatado || c.Cpf == digitos), ct);
        if (existente is not null)
        {
            return CpfExistente(existente);
        }

        var colaborador = new Colaborador(cargo.ContratoId, formatado, corpo.Nome!, corpo.Admissao);
        colaborador.DefinirCargo(cargo.Id);
        if (!string.IsNullOrWhiteSpace(corpo.Matricula))
        {
            colaborador.RegistrarMatricula(corpo.Matricula);
        }

        db.Colaboradores.Add(colaborador);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.CpfNoContrato))
        {
            // Duas admissões do mesmo CPF ao mesmo tempo: o índice barrou esta.
            db.ChangeTracker.Clear();
            var vencedor = await db.Colaboradores.AsNoTracking()
                .FirstAsync(c => c.ContratoId == cargo.ContratoId && c.Cpf == formatado, ct);
            return CpfExistente(vencedor);
        }

        AuditarEntidadeCriada(colaborador.Id);
        AuditarDetalhes(new { origem = "Admissão à mão", cargoId = cargo.Id });
        return StatusCode(StatusCodes.Status201Created,
            colaborador.ParaAtivoDto(new Dictionary<Guid, Cargo> { [cargo.Id] = cargo }, tempo.HojeEmBrasilia()));
    }

    /// <summary>
    /// Corrige dados, cargo, admissão e desligamento (<c>null</c> reativa). Ordem: 404 → 400 → 422 (cargo de outro
    /// contrato; desligamento antes da admissão). O log leva só os NOMES dos campos alterados, nunca os valores.
    /// </summary>
    [HttpPut("api/v1/colaboradores/{colaboradorId:guid}")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("Colaborador", ParametroId = "colaboradorId")]
    [ProducesResponseType<ColaboradorAtivoDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ColaboradorAtivoDto>> Atualizar(
        Guid colaboradorId, AtualizarColaboradorRequest corpo, CancellationToken ct)
    {
        var colaborador = await db.Colaboradores.SingleOrDefaultAsync(c => c.Id == colaboradorId, ct);
        if (colaborador is null || !PodeAcessarContrato(colaborador.ContratoId))
        {
            return NaoEncontrado("Colaborador");
        }

        var erros = ValidarDados(corpo.Nome, corpo.Matricula);
        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        Cargo? cargo = null;
        if (corpo.CargoId is { } cargoId)
        {
            cargo = await db.Cargos.AsNoTracking().SingleOrDefaultAsync(c => c.Id == cargoId && c.ContratoId == colaborador.ContratoId, ct);
            if (cargo is null)
            {
                return Regra("O cargo informado não existe no contrato do colaborador.");
            }
        }

        if (corpo.Admissao is { } admissao && corpo.Desligamento is { } desligamento && desligamento < admissao)
        {
            return Regra("O desligamento não pode ser anterior à admissão.");
        }

        var antes = new { colaborador.Nome, Matricula = colaborador.Matriculas.FirstOrDefault(), colaborador.CargoAtualId, colaborador.Admissao, colaborador.Demissao };
        colaborador.AtualizarNome(corpo.Nome!);
        if (!string.IsNullOrWhiteSpace(corpo.Matricula))
        {
            colaborador.DefinirMatriculaAtual(corpo.Matricula);
        }

        colaborador.DefinirCargo(corpo.CargoId);
        colaborador.DefinirAdmissaoEDemissao(corpo.Admissao, corpo.Desligamento);
        await db.SaveChangesAsync(ct);

        var alterados = new (string Campo, bool Mudou)[]
            {
                ("nome", antes.Nome != colaborador.Nome),
                ("matricula", antes.Matricula != colaborador.Matriculas.FirstOrDefault()),
                ("cargo", antes.CargoAtualId != colaborador.CargoAtualId),
                ("admissao", antes.Admissao != colaborador.Admissao),
                ("desligamento", antes.Demissao != colaborador.Demissao),
            }
            .Where(x => x.Mudou)
            .Select(x => x.Campo)
            .ToList();
        AuditarDetalhes(new { camposAlterados = alterados });

        var cargos = cargo is null ? new Dictionary<Guid, Cargo>() : new Dictionary<Guid, Cargo> { [cargo.Id] = cargo };
        return Ok(colaborador.ParaAtivoDto(cargos, tempo.HojeEmBrasilia()));
    }

    private static List<(string Campo, string Mensagem)> ValidarDados(string? nome, string? matricula)
    {
        var erros = new List<(string, string)>();
        if (string.IsNullOrWhiteSpace(nome))
        {
            erros.Add(("nome", "Informe o nome."));
        }
        else if (TextoNormalizado.LimparEspacos(nome).Length > TamanhoNome)
        {
            erros.Add(("nome", $"Use até {TamanhoNome} caracteres no nome."));
        }

        if (matricula is not null && TextoNormalizado.LimparEspacos(matricula).Length > TamanhoMatricula)
        {
            erros.Add(("matricula", $"Use até {TamanhoMatricula} caracteres na matrícula."));
        }

        return erros;
    }

    private async Task<Dictionary<Guid, Cargo>> CargosAsync(IReadOnlyCollection<Colaborador> colaboradores, CancellationToken ct)
    {
        var ids = colaboradores.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        return ids.Count == 0
            ? new Dictionary<Guid, Cargo>()
            : await db.Cargos.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
    }

    private ObjectResult CpfExistente(Colaborador existente) =>
        Conflito(
            "Já existe um colaborador com este CPF no contrato.",
            VinculosController.CodigoCpfExistente,
            ("colaborador", existente.ParaRef()));

    private ObjectResult Regra(string detalhe) =>
        Problem(statusCode: StatusCodes.Status422UnprocessableEntity, title: "Regra de negócio violada", detail: detalhe);
}
