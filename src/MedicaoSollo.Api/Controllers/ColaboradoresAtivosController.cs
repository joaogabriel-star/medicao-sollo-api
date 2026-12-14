using System.Text.Json;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Cadastro;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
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

    /// <summary>
    /// Atualiza o cadastro pela planilha da Sollo (layout D18, sem CPF): cargo, matrícula, admissão e demissão de quem já
    /// existe; nunca cria nem desliga ninguém (regra em <see cref="ImportacaoCadastro"/>). O arquivo é lido em memória e
    /// descartado (não vira ArquivoImportado). Ordem: 400 (arquivo) → 413 → 422 (layout, usuário com mais de um contrato).
    /// Um LogAcesso por colaborador alterado, com a linha e os NOMES dos campos.
    /// </summary>
    [HttpPost("api/v1/colaboradores/importar-planilha")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("Colaborador")]
    [RequestSizeLimit(RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [RequestFormLimits(MultipartBodyLengthLimit = RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [ProducesResponseType<ImportacaoColaboradoresDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ImportacaoColaboradoresDto>> ImportarPlanilha(IFormFile? arquivo, CancellationToken ct)
    {
        var (conteudoLido, problema) = await LerPlanilhaEnviadaAsync(arquivo, ct);
        if (problema is not null)
        {
            return problema;
        }

        using var conteudo = conteudoLido!;
        var contratoId = ContratoIdsUsuario.Single();
        var hoje = tempo.HojeEmBrasilia();
        ResultadoLeituraPlanilha leituraPlanilha;
        try
        {
            // O mês só serve aos avisos de data fora da competência, que esta rota não usa.
            leituraPlanilha = LeitorPlanilha.Ler(conteudo, MesCompetencia.De(hoje.Year, hoje.Month));
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            return Regra("Não foi possível ler a planilha. Confira se o arquivo abre no Excel e está no layout da medição.");
        }

        if (!leituraPlanilha.Sucesso)
        {
            return Regra(string.Join(" ", leituraPlanilha.Erros.Select(e => e.Mensagem)));
        }

        var colaboradores = await db.Colaboradores.Where(c => c.ContratoId == contratoId).ToListAsync(ct);
        var cargos = await db.Cargos.AsNoTracking().Where(c => c.ContratoId == contratoId).ToListAsync(ct);
        var resultado = ImportacaoCadastro.Aplicar(leituraPlanilha.Linhas, colaboradores, cargos, hoje);

        var agora = tempo.GetUtcNow();
        var acao = $"{Request.Method} /{ControllerContext.ActionDescriptor.AttributeRouteInfo?.Template}";
        foreach (var atualizado in resultado.Atualizados)
        {
            db.LogsAcesso.Add(new LogAcesso
            {
                UsuarioId = UsuarioId,
                UsuarioNome = User.ObterNome(),
                Perfil = PerfilUsuario,
                Acao = acao,
                Entidade = "Colaborador",
                EntidadeId = atualizado.Colaborador.Id.ToString(),
                Finalidade = "Importação da planilha",
                Ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                Em = agora,
                StatusHttp = StatusCodes.Status200OK,
                Detalhes = JsonSerializer.Serialize(
                    new { linhaPlanilha = atualizado.Linha, camposAlterados = atualizado.Campos }, OpcoesJson),
            });
        }

        await db.SaveChangesAsync(ct);
        AuditarDetalhes(new
        {
            linhasLidas = leituraPlanilha.Linhas.Count,
            atualizados = resultado.Atualizados.Count,
            semCpf = resultado.SemCadastro.Count,
            ausentesDaPlanilha = resultado.AusentesDaPlanilha.Count,
        });

        var cargosPorId = cargos.ToDictionary(c => c.Id);
        return Ok(new ImportacaoColaboradoresDto(
            resultado.Atualizados.Count,
            resultado.SemCadastro.Select(l => new LinhaSemCpfDto(l.Linha, l.NomeNaPlanilha, l.Matricula, l.Cargo)).ToList(),
            resultado.AusentesDaPlanilha.Select(c => c.ParaAtivoDto(cargosPorId, hoje)).ToList()));
    }

    /// <summary>
    /// docs/04 4-B (Q41): importação da aba ATIVOS. Cria por CPF válido e novo; atualiza matrícula, cargo e admissão de
    /// quem já existe; nunca muda nome nem desliga (regra em <see cref="ImportacaoAtivos"/>). A coluna SALARIO nunca é
    /// lida (<see cref="LeitorAtivos"/>). O arquivo é lido em memória e descartado. Ordem: 400 (arquivo) → 413 → 422
    /// (aba ou colunas, usuário com mais de um contrato) → 409 (CPF gravado por outra requisição ao mesmo tempo).
    /// Um LogAcesso por colaborador criado ou alterado, com a linha e os NOMES dos campos; o resumo só com contagens.
    /// </summary>
    [HttpPost("api/v1/colaboradores/importar-ativos")]
    [Authorize(Policy = Politicas.PapelAdminOuPreposta)]
    [Auditar("Colaborador")]
    [RequestSizeLimit(RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [RequestFormLimits(MultipartBodyLengthLimit = RegrasUpload.LimitePlanilha + RegrasUpload.FolgaMultipart)]
    [ProducesResponseType<ImportacaoAtivosDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<ImportacaoAtivosDto>> ImportarAtivos(IFormFile? arquivo, CancellationToken ct)
    {
        var (conteudoLido, problema) = await LerPlanilhaEnviadaAsync(arquivo, ct);
        if (problema is not null)
        {
            return problema;
        }

        using var conteudo = conteudoLido!;
        ResultadoLeituraAtivos leitura;
        try
        {
            leitura = LeitorAtivos.Ler(conteudo);
        }
        catch (Exception erro) when (erro is not OperationCanceledException)
        {
            return Regra("Não foi possível ler a planilha. Confira se o arquivo abre no Excel e tem a aba ATIVOS.");
        }

        if (leitura.Erro is not null)
        {
            return Regra(leitura.Erro);
        }

        var contratoId = ContratoIdsUsuario.Single();
        var hoje = tempo.HojeEmBrasilia();
        var colaboradores = await db.Colaboradores.Where(c => c.ContratoId == contratoId).ToListAsync(ct);
        var cargos = await db.Cargos.AsNoTracking().Where(c => c.ContratoId == contratoId).ToListAsync(ct);
        var resultado = ImportacaoAtivos.Aplicar(leitura.Linhas, colaboradores, cargos, contratoId, hoje);

        db.Colaboradores.AddRange(resultado.Criados.Select(c => c.Colaborador));
        var agora = tempo.GetUtcNow();
        var acao = $"{Request.Method} /{ControllerContext.ActionDescriptor.AttributeRouteInfo?.Template}";
        foreach (var (importado, operacao) in resultado.Criados.Select(c => (c, "criado"))
                     .Concat(resultado.Atualizados.Select(c => (c, "atualizado"))))
        {
            db.LogsAcesso.Add(new LogAcesso
            {
                UsuarioId = UsuarioId,
                UsuarioNome = User.ObterNome(),
                Perfil = PerfilUsuario,
                Acao = acao,
                Entidade = "Colaborador",
                EntidadeId = importado.Colaborador.Id.ToString(),
                Finalidade = FinalidadeImportacaoAtivos,
                Ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
                Em = agora,
                StatusHttp = StatusCodes.Status200OK,
                Detalhes = JsonSerializer.Serialize(
                    new { linhaPlanilha = importado.Linha, operacao, camposAlterados = importado.Campos }, OpcoesJson),
            });
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.CpfNoContrato))
        {
            // Uma admissão ou outra importação gravou o mesmo CPF entre a leitura e a gravação: nada desta foi gravado.
            return Conflito("Outro cadastro gravou um dos CPFs da planilha ao mesmo tempo. Nada foi gravado; importe de novo.");
        }

        AuditarDetalhes(new
        {
            linhasLidas = leitura.Linhas.Count,
            criados = resultado.Criados.Count,
            atualizados = resultado.Atualizados.Count,
            semMudanca = resultado.SemMudanca,
            rejeitadas = resultado.Rejeitadas.Count,
            ausentesDaPlanilha = resultado.AusentesDaPlanilha.Count,
        });

        return Ok(new ImportacaoAtivosDto(
            resultado.Criados.Count,
            resultado.Atualizados.Count,
            resultado.SemMudanca,
            resultado.Rejeitadas.Select(r => new LinhaRejeitadaDto(r.Linha, r.Motivo)).ToList(),
            resultado.AusentesDaPlanilha.Select(c => new AusenteDaPlanilhaDto(c.Id, c.Nome, c.Matriculas.FirstOrDefault())).ToList()));
    }

    public const string FinalidadeImportacaoAtivos = "Importação da planilha ATIVOS";

    /// <summary>
    /// Validação comum das importações: 400 (sem arquivo, extensão, conteúdo que não é .xlsx) → 413 → 422 (usuário com
    /// mais de um contrato). Devolve o conteúdo em memória, na posição 0. Mensagens citam só a extensão, nunca o nome.
    /// </summary>
    private async Task<(MemoryStream? Conteudo, ActionResult? Problema)> LerPlanilhaEnviadaAsync(IFormFile? arquivo, CancellationToken ct)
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
            return (null, Regra("A importação vale para um contrato só, e o usuário tem acesso a mais de um."));
        }

        conteudo.Position = 0;
        return (conteudo, null);
    }

    private static readonly JsonSerializerOptions OpcoesJson = new(JsonSerializerDefaults.Web);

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
