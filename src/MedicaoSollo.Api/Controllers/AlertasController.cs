using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/04 4-H (16/12): alertas para a preposta corrigir no site (registros devolvidos, pendências abertas da seção 2 e
/// registros sem documento). Só Admin, Fiscalização e Preposta (coordenação, 17/12: Leitura e Sollo = 403).
/// Devolve nomes de colaboradores: auditado, só com contagens.
/// </summary>
public sealed class AlertasController(MedicaoSolloDbContext db) : ApiControllerBase
{
    /// <summary>A seção do ofício que a preposta corrige (documentação).</summary>
    public const int SecaoDocumentacao = 2;

    /// <summary>Ordem: 403 (Leitura e Sollo) → 400 (mês). Mês sem nada = os três grupos vazios.</summary>
    [HttpGet("api/v1/alertas")]
    [Authorize(Policy = Politicas.PapelAdminFiscalizacaoOuPreposta)]
    [Auditar("Colaborador", RegistrarLeitura = true)]
    [ProducesResponseType<AlertasDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AlertasDto>> Listar([FromQuery] string? mes, CancellationToken ct)
    {
        if (!MesCompetencia.TryParse(mes, out var m))
        {
            return ErroDeValidacao([("mes", "Use o formato AAAA-MM, por exemplo 2026-12.")]);
        }

        var contratos = ContratoIdsUsuario.ToList();
        var inicio = m.PrimeiroDia;
        var fim = m.UltimoDia;
        var texto = m.ToString();

        // 1) Os registros que cruzam o mês e podem dar alerta (devolvidos e os do pacote), com o indicador de documento.
        var registros = await db.RegistrosAusencia.AsNoTracking()
            .Where(r => contratos.Contains(r.ContratoId) && !r.Excluido && r.DataInicio <= fim && r.DataFim >= inicio
                        && (r.Status == StatusRegistroAusencia.Devolvido || r.Status == StatusRegistroAusencia.Registrado
                            || r.Status == StatusRegistroAusencia.Confirmado))
            .Select(r => new
            {
                r.Id, r.ColaboradorId, r.DataInicio, r.DataFim, r.TipoDocumento, r.Status, r.MotivoDevolucao,
                TemDocumento = db.ArquivosImportados.Any(a => a.RegistroAusenciaId == r.Id && !a.Excluido
                                                              && a.TipoAnexo != TipoAnexo.EmailDispensa && !a.PontoCobertura),
            })
            .ToListAsync(ct);

        // 2) As pendências abertas da seção 2 do fluxo novo, na competência do mês.
        var automaticas = RegrasFluxoMensal.Automaticas.ToList();
        var pendencias = await db.Pendencias.AsNoTracking()
            .Where(p => db.Competencias.Any(c => c.Id == p.CompetenciaId && contratos.Contains(c.ContratoId) && c.Mes == texto)
                        && p.Status == StatusPendencia.Aberta && p.SecaoOficio == SecaoDocumentacao
                        && (automaticas.Contains(p.Regra) || (p.Regra == RegraId.Manual && p.LinhaPlanilha == null)))
            .Select(p => new { p.Id, p.Regra, p.ColaboradorId, p.Datas, p.Titulo })
            .ToListAsync(ct);

        // 3) Os nomes.
        var ids = registros.Select(r => r.ColaboradorId)
            .Concat(pendencias.Where(p => p.ColaboradorId is not null).Select(p => p.ColaboradorId!.Value))
            .Distinct()
            .ToList();
        var nomes = ids.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Colaboradores.AsNoTracking().Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        ColaboradorAlertaDto Colaborador(Guid id) => new(id, nomes.GetValueOrDefault(id, string.Empty));
        string Ordem(Guid? id) => id is { } x ? TextoNormalizado.Normalizar(nomes.GetValueOrDefault(x)) : string.Empty;

        var devolvidos = registros
            .Where(r => r.Status == StatusRegistroAusencia.Devolvido)
            .OrderBy(r => Ordem(r.ColaboradorId), StringComparer.Ordinal).ThenBy(r => r.DataInicio).ThenBy(r => r.Id)
            .Select(r => new RegistroDevolvidoAlertaDto(r.Id, Colaborador(r.ColaboradorId), r.DataInicio, r.DataFim, r.TipoDocumento, r.MotivoDevolucao))
            .ToList();
        var semDocumento = registros
            .Where(r => r.Status != StatusRegistroAusencia.Devolvido && !r.TemDocumento)
            .OrderBy(r => Ordem(r.ColaboradorId), StringComparer.Ordinal).ThenBy(r => r.DataInicio).ThenBy(r => r.Id)
            .Select(r => new RegistroSemDocumentoAlertaDto(r.Id, Colaborador(r.ColaboradorId), r.DataInicio, r.DataFim, r.TipoDocumento))
            .ToList();
        var abertas = pendencias
            .OrderBy(p => Ordem(p.ColaboradorId), StringComparer.Ordinal)
            .ThenBy(p => p.Datas.Count == 0 ? DateOnly.MinValue : p.Datas.Min())
            .ThenBy(p => p.Id)
            .Select(p => new PendenciaAlertaDto(
                p.Id, p.Regra, p.ColaboradorId is { } c ? Colaborador(c) : null, p.Datas.Order().ToList(), p.Titulo))
            .ToList();

        AuditarDetalhes(new { mes = texto, devolvidos = devolvidos.Count, pendenciasSecao2 = abertas.Count, semDocumento = semDocumento.Count });
        return Ok(new AlertasDto(
            texto,
            devolvidos.Count + abertas.Count + semDocumento.Count,
            new DevolvidosAlertaDto(devolvidos.Count, devolvidos),
            new PendenciasAlertaDto(abertas.Count, abertas),
            new SemDocumentoAlertaDto(semDocumento.Count, semDocumento)));
    }
}
