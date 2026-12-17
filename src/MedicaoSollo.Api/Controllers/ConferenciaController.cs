using System.Globalization;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/04 4-E (M3-b): conferência do ponto importado com os registros de ausência da preposta. A leitura é calculada a
/// cada chamada (<see cref="ConsultaConferencia"/>): o resultado e a glosa acompanham a última importação, as traduções e
/// os registros; as decisões ficam gravadas pela chave colaborador + data. A preposta vê, mas não decide. A auditoria
/// nunca leva nome, observação ou anotação.
/// </summary>
public sealed class ConferenciaController(MedicaoSolloDbContext db, TimeProvider tempo) : ApiControllerBase
{
    /// <summary>
    /// Os dias com <c>resultado</c> diferente de <c>SemOcorrencia</c>, por nome (sem acento) e data. <c>pendentes=true</c>
    /// = sem decisão (ou decisão reaberta); <c>false</c> = com decisão válida. Mês sem ponto importado = lista vazia.
    /// </summary>
    [HttpGet("api/v1/conferencia")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    public async Task<ActionResult<IReadOnlyList<DiaConferenciaDto>>> Listar(
        [FromQuery] string? mes,
        [FromQuery] Guid? colaboradorId,
        [FromQuery] ResultadoConferencia? resultado,
        [FromQuery] bool? pendentes,
        CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        var conferencia = await ConsultaConferencia.CarregarAsync(db, ContratoIdsUsuario, m, colaboradorId, ct);
        IEnumerable<DiaConferencia> dias = conferencia.Dias;
        if (resultado is { } r)
        {
            dias = dias.Where(d => d.Avaliacao.Resultado == r);
        }

        if (pendentes is { } p)
        {
            dias = dias.Where(d => d.Pendente == p);
        }

        var dtos = await ParaDtosAsync(dias.ToList(), ct);
        AuditarDetalhes(new { mes = m.ToString(), colaboradores = dtos.Select(d => d.Colaborador.Id).Distinct().Count(), dias = dtos.Count });
        return Ok(dtos);
    }

    /// <summary>
    /// docs/04 4-H: a conferência por colaborador (cartão com a faixa de dias, contagens e saldo), por nome sem acento.
    /// <c>pendentes=true</c> = só quem tem dia sem decisão; <c>false</c> = só quem não tem. Mês sem ponto = lista vazia.
    /// Cinco idas ao banco no total (dias do ponto, registros, decisões, colaboradores e cargos), nenhuma por colaborador.
    /// Auditado com <c>{ mes, colaboradores, dias }</c>.
    /// </summary>
    [HttpGet("api/v1/conferencia/colaboradores")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    [ProducesResponseType<IReadOnlyList<ConferenciaColaboradorDto>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<ConferenciaColaboradorDto>>> PorColaborador(
        [FromQuery] string? mes, [FromQuery] bool? pendentes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        var (conferencia, diasPonto) = await ConsultaConferencia.CarregarPorColaboradorAsync(db, ContratoIdsUsuario, m, ct);
        var itens = ConferenciaPorColaborador.Filtrar(ConferenciaPorColaborador.Montar(diasPonto, conferencia), pendentes).ToList();

        var colaboradorIds = itens.Select(i => i.ColaboradorId).ToList();
        var colaboradores = colaboradorIds.Count == 0
            ? new Dictionary<Guid, Colaborador>()
            : await db.Colaboradores.AsNoTracking().Where(c => colaboradorIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var cargoIds = colaboradores.Values.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        var cargos = cargoIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Cargos.AsNoTracking().Where(c => cargoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);

        var dtos = itens
            .Where(i => colaboradores.ContainsKey(i.ColaboradorId))
            .Select(i =>
            {
                var c = colaboradores[i.ColaboradorId];
                var cargo = c.CargoAtualId is { } cargoId ? cargos.GetValueOrDefault(cargoId) : null;
                return new ConferenciaColaboradorDto(
                    new ColaboradorRegistroDto(c.Id, c.Nome, c.Matriculas.FirstOrDefault(), cargo),
                    new ContagensConferenciaColaboradorDto(
                        i.Contagens.Trabalhados, i.Contagens.Faltas, i.Contagens.Justificados, i.Contagens.Glosas,
                        i.Contagens.Pendentes, i.Contagens.Devolvidos),
                    i.SaldoMinutos,
                    i.Dias.Select(d => new DiaFaixaConferenciaDto(d.Data, d.Situacao, d.Resultado, d.Decisao, d.OcorrenciaTipo, d.Cobertura)).ToList());
            })
            .OrderBy(d => TextoNormalizado.Normalizar(d.Colaborador.Nome), StringComparer.Ordinal)
            .ThenBy(d => d.Colaborador.Id)
            .ToList();

        AuditarDetalhes(new { mes = m.ToString(), colaboradores = dtos.Count, dias = dtos.Sum(d => d.Dias.Count) });
        return Ok(dtos);
    }

    /// <summary>Só contagens (sem dado de colaborador, sem auditoria de leitura).</summary>
    [HttpGet("api/v1/conferencia/resumo")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    public async Task<ActionResult<ResumoConferenciaDto>> Resumo([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroMes();
        }

        var resumo = ConsultaConferencia.Resumir(await ConsultaConferencia.CarregarAsync(db, ContratoIdsUsuario, m, null, ct));
        return Ok(new ResumoConferenciaDto(
            resumo.TotalDias,
            new PorResultadoConferenciaDto(
                resumo.PorResultado[ResultadoConferencia.FaltaSemRegistro],
                resumo.PorResultado[ResultadoConferencia.Justificada],
                resumo.PorResultado[ResultadoConferencia.RegistroSemOcorrenciaNoPonto],
                resumo.PorResultado[ResultadoConferencia.OcorrenciaSemRegistro]),
            resumo.Pendentes,
            resumo.Confirmados,
            resumo.Devolvidos,
            resumo.Glosas,
            resumo.SemPonto));
    }

    /// <summary>
    /// Grava (ou substitui) a decisão do dia, com o <c>resultado</c> do momento. Ordem: 400 (colaboradorId, data, status,
    /// anotação longa, <c>Devolvido</c> sem anotação) → 404 (o dia não aparece na conferência, ou é de outro contrato) →
    /// 409 (outra decisão do mesmo dia gravada ao mesmo tempo). 204 (4-E, decisão (h) de 15/12).
    /// </summary>
    [HttpPut("api/v1/conferencia/decisao")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("DecisaoConferencia")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Decidir([FromBody] DecisaoConferenciaRequest? corpo, CancellationToken ct)
    {
        var erros = new List<(string, string)>();
        if (corpo?.ColaboradorId is null)
        {
            erros.Add(("colaboradorId", "Informe o colaborador."));
        }

        if (!DateOnly.TryParseExact(corpo?.Data?.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
        {
            erros.Add(("data", "Use o formato AAAA-MM-DD, por exemplo 2026-11-03."));
        }

        StatusConferencia? status = corpo?.Status?.Trim() switch
        {
            nameof(StatusConferencia.Confirmado) => StatusConferencia.Confirmado,
            nameof(StatusConferencia.Devolvido) => StatusConferencia.Devolvido,
            _ => null,
        };
        if (status is null)
        {
            erros.Add(("status", "Use Confirmado ou Devolvido."));
        }

        var anotacao = string.IsNullOrWhiteSpace(corpo?.Anotacao) ? null : corpo.Anotacao.Trim();
        if (anotacao is { Length: > DecisaoConferencia.TamanhoMaximoAnotacao })
        {
            erros.Add(("anotacao", $"A anotação pode ter até {DecisaoConferencia.TamanhoMaximoAnotacao} caracteres."));
        }
        else if (status == StatusConferencia.Devolvido && anotacao is null)
        {
            erros.Add(("anotacao", "Informe a anotação para devolver o dia."));
        }

        if (erros.Count > 0)
        {
            return ErroDeValidacao(erros);
        }

        var colaboradorId = corpo!.ColaboradorId!.Value;
        var mes = MesCompetencia.De(data.Year, data.Month);
        var conferencia = await ConsultaConferencia.CarregarAsync(db, ContratoIdsUsuario, mes, colaboradorId, ct);
        var dia = conferencia.Dias.FirstOrDefault(d => d.Data == data);
        if (dia is null)
        {
            return NaoEncontrado("Dia da conferência");
        }

        var decisao = await db.DecisoesConferencia.SingleOrDefaultAsync(d => d.ColaboradorId == colaboradorId && d.Data == data, ct);
        var nova = decisao is null;
        if (decisao is null)
        {
            decisao = new DecisaoConferencia(dia.ContratoId, colaboradorId, data);
            db.DecisoesConferencia.Add(decisao);
        }

        var paraOficio = corpo.ParaOficio ?? false;
        decisao.Decidir(status!.Value, anotacao, paraOficio, dia.Avaliacao.Resultado, UsuarioId, tempo.GetUtcNow());
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException erro) when (IndicesUnicos.Violou(erro, IndicesUnicos.DecisaoConferencia))
        {
            return Conflito("Outra decisão sobre este dia foi gravada ao mesmo tempo. Recarregue a conferência e tente de novo.");
        }

        AuditarEntidadeCriada(decisao.Id);
        AuditarDetalhes(new
        {
            colaboradorId,
            data = data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            status = status.Value.ToString(),
            resultado = dia.Avaliacao.Resultado.ToString(),
            paraOficio,
            tamanhoAnotacao = anotacao?.Length ?? 0, // só o tamanho, nunca o texto
            nova,
        });
        // 4-G: as pendências do colaborador no mês acompanham a decisão.
        await this.SincronizarMesAsync(db, dia.ContratoId, mes, colaboradorId, UsuarioId, tempo.GetUtcNow(), ct);
        return NoContent();
    }

    private async Task<List<DiaConferenciaDto>> ParaDtosAsync(IReadOnlyList<DiaConferencia> dias, CancellationToken ct)
    {
        if (dias.Count == 0)
        {
            return [];
        }

        var colaboradorIds = dias.Select(d => d.ColaboradorId).Distinct().ToList();
        var colaboradores = await db.Colaboradores.AsNoTracking()
            .Where(c => colaboradorIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);
        var cargoIds = colaboradores.Values.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        var cargos = await db.Cargos.AsNoTracking().Where(c => cargoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var usuarioIds = dias.Where(d => d.Decisao is not null).Select(d => d.Decisao!.DecididoPorId).Distinct().ToList();
        var usuarios = await db.Usuarios.AsNoTracking().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);

        return dias
            .Select(d =>
            {
                var colaborador = colaboradores[d.ColaboradorId];
                var cargo = colaborador.CargoAtualId is { } cargoId ? cargos.GetValueOrDefault(cargoId) : null;
                return new DiaConferenciaDto(
                    new ColaboradorRegistroDto(colaborador.Id, colaborador.Nome, colaborador.Matriculas.FirstOrDefault(), cargo),
                    d.Data,
                    d.Ponto is { } ponto ? new PontoConferenciaDto(ponto.Situacao, ponto.OcorrenciaTipo, ponto.Observacao) : null,
                    d.Registros.Select(r => new RegistroConferenciaDto(
                        r.Id, r.TipoDocumento, r.Fracao, r.Status, r.Cobertura, r.Dispensa, r.PontoCoberturaPendente)).ToList(),
                    d.Avaliacao.Resultado,
                    new GlosaConferenciaDto(d.Avaliacao.Glosa.Gera, d.Avaliacao.Glosa.Motivo),
                    d.Decisao is { } decisao
                        ? new DecisaoConferenciaDto(
                            d.StatusDecisao!.Value,
                            decisao.Anotacao,
                            decisao.ParaOficio,
                            usuarios.GetValueOrDefault(decisao.DecididoPorId, "(usuário removido)"),
                            decisao.DecididoEm)
                        : null);
            })
            .OrderBy(d => TextoNormalizado.Normalizar(d.Colaborador.Nome), StringComparer.Ordinal)
            .ThenBy(d => d.Colaborador.Id)
            .ThenBy(d => d.Data)
            .ToList();
    }

    private ActionResult ErroMes() => ErroDeValidacao([("mes", "Use o formato AAAA-MM, por exemplo 2026-11.")]);
}
