using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>Filtros de GET /competencias/{id}/ausencias (docs/02 seção 3.7, v0.8).</summary>
public sealed record FiltroAusencias(ResultadoAusencia? Resultado, string? Q, Guid? CargoId, DateOnly? Data);

/// <summary>Um dia pronto, com o nome normalizado para o filtro <c>?q=</c> e a ordem.</summary>
public sealed record AusenciaComContexto(AusenciaDiaDto Dto, string NomeNormalizado);

/// <summary>
/// v0.8 (docs/02 seção 3.7): <c>AusenciaDiaDto[]</c> a partir dos dias gravados pelo último processamento
/// (<see cref="AusenciaDia"/>), com o resultado, o documento, a explicação e o valor calculados NA LEITURA
/// (<see cref="ResultadoAusencias"/>, <see cref="SituacaoDocumentos"/>): uma página confirmada na T03 ou uma pendência
/// decidida já mudam o dia. Traz dados de colaborador: o GET é auditado.
/// </summary>
public static class ConsultasAusencias
{
    /// <summary>Pendência "viva" para o resultado do dia: a mesma regra do IMR (Aberta, Respondida ou Mantida).</summary>
    private static readonly StatusPendencia[] Ativas = [StatusPendencia.Aberta, StatusPendencia.Respondida, StatusPendencia.Mantida];

    private static readonly RegraId[] DeCobertura = [RegraId.R05, RegraId.R06, RegraId.R21];

    /// <param name="valoresVisiveis"><c>Competencia.ValoresVisiveisPara</c>: falso anula o <c>valorGlosa</c>.</param>
    /// <param name="colaboradorId">Só um titular (T06); null = todos.</param>
    public static async Task<List<AusenciaComContexto>> AusenciasAsync(
        this MedicaoSolloDbContext db, Competencia competencia, bool valoresVisiveis, Guid? colaboradorId, CancellationToken ct)
    {
        var id = competencia.Id;
        var dias = await db.AusenciasDia.AsNoTracking()
            .Where(a => a.CompetenciaId == id && (colaboradorId == null || a.ColaboradorId == colaboradorId))
            .ToListAsync(ct);
        if (dias.Count == 0)
        {
            return [];
        }

        var titularIds = dias.Select(d => d.ColaboradorId).Distinct().ToList();
        var linhas = await db.LinhasMedicao.AsNoTracking()
            .Where(l => l.CompetenciaId == id && titularIds.Contains(l.ColaboradorId))
            .ToDictionaryAsync(l => l.ColaboradorId, ct);
        var ocorrencias = await db.Ocorrencias.AsNoTracking()
            .Where(o => o.CompetenciaId == id && titularIds.Contains(o.ColaboradorId))
            .ToListAsync(ct);
        var coberturaIds = dias.Where(d => d.CoberturaId != null).Select(d => d.CoberturaId!.Value).ToList();
        var coberturas = await db.Coberturas.AsNoTracking()
            .Where(c => coberturaIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);
        var paginas = await db.PaginasAnexas.AsNoTracking().Where(p => p.CompetenciaId == id).ToListAsync(ct);
        var avulsos = await db.AnexosAvulsosAsync(id, ct);
        var pendencias = await db.Pendencias.AsNoTracking()
            .Where(p => p.CompetenciaId == id && p.ColaboradorId != null && p.Status != StatusPendencia.ResolvidaPorReprocessamento)
            .Select(p => new PendenciaDoDia(p.Id, p.ColaboradorId!.Value, p.Regra, p.Status, p.Datas))
            .ToListAsync(ct);

        var pessoaIds = titularIds.Concat(coberturas.Values.Where(c => c.SubstitutoId != null).Select(c => c.SubstitutoId!.Value)).Distinct().ToList();
        var pessoas = await db.Colaboradores.AsNoTracking()
            .Where(c => pessoaIds.Contains(c.Id))
            .Select(c => new { c.Id, c.Nome, c.NomeNormalizado })
            .ToDictionaryAsync(c => c.Id, ct);
        var cargoIds = linhas.Values.Select(l => l.CargoId).Distinct().ToList();
        var cargos = await db.Cargos.AsNoTracking()
            .Where(c => cargoIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => new CargoResumoDto(c.Id, c.Nome), ct);

        var parametros = (await db.Contratos.AsNoTracking().SingleAsync(c => c.Id == competencia.ContratoId, ct)).Parametros;
        var dispensaGeraGlosa = !(MesCompetencia.TryParse(parametros.VigenciaGlosaDispensa, out var vigencia)
                                  && MesCompetencia.Parse(competencia.Mes) < vigencia);

        var documentos = SituacaoDocumentos.Calcular(ocorrencias, paginas, avulsos)
            .ToDictionary(d => (d.ColaboradorId, d.Data), d => d.Situacao);
        var ocorrenciaPorId = ocorrencias.ToDictionary(o => o.Id);
        var pendenciasPorPessoa = pendencias.ToLookup(p => p.ColaboradorId);

        return dias.Select(dia =>
        {
            var cobertura = dia.CoberturaId is { } cid ? coberturas.GetValueOrDefault(cid) : null;
            var ocorrencia = dia.OcorrenciaId is { } oid ? ocorrenciaPorId.GetValueOrDefault(oid) : null;
            var doTitular = pendenciasPorPessoa[dia.ColaboradorId].Where(p => p.Datas.Contains(dia.Data)).ToList();
            var doSubstituto = cobertura?.SubstitutoId is { } sid
                ? pendenciasPorPessoa[sid].Where(p => p.Datas.Contains(dia.Data) && p.Regra is RegraId.R21 or RegraId.R07).ToList()
                : new List<PendenciaDoDia>();
            var emDobro = doSubstituto.Any(p => p.Regra == RegraId.R21);
            var coberturaAtiva = doTitular.Concat(doSubstituto)
                .Any(p => DeCobertura.Contains(p.Regra) && Ativas.Contains(p.Status));
            var documento = documentos.TryGetValue((dia.ColaboradorId, dia.Data), out var s) ? s : SituacaoDocumento.NaoExige;

            var avaliacao = ResultadoAusencias.Avaliar(new EntradaResultadoAusencia(
                dia, cobertura, documento, ocorrencia?.DocumentoExigido, emDobro, coberturaAtiva, dispensaGeraGlosa));

            var linha = linhas.GetValueOrDefault(dia.ColaboradorId);
            var pessoa = pessoas.GetValueOrDefault(dia.ColaboradorId);
            var valor = avaliacao.Resultado != ResultadoAusencia.SemGlosa && valoresVisiveis && linha is not null
                ? ResultadoAusencias.ValorDia(linha.ValorPosto, competencia.DiasNoMes, dia.Fracao)
                : (decimal?)null;

            var dto = new AusenciaDiaDto(
                dia.Data,
                new TitularAusenciaDto(dia.ColaboradorId, pessoa?.Nome ?? string.Empty,
                    linha is null ? null : cargos.GetValueOrDefault(linha.CargoId)),
                Motivo(dia),
                dia.Fracao == 1m ? 1m : 0.5m,
                documento,
                dia.ExigeCobertura,
                dia.Tratamento,
                cobertura is null ? null : new CoberturaAusenciaDto(
                    new SubstitutoCoberturaDto(cobertura.SubstitutoId,
                        cobertura.SubstitutoId is { } sub && pessoas.TryGetValue(sub, out var quemCobriu) ? quemCobriu.Nome : cobertura.SubstitutoNomeLido),
                    cobertura.Status,
                    emDobro,
                    cobertura is { Efetiva: true, SubstitutoId: not null }
                        ? !doSubstituto.Any(x => x.Regra == RegraId.R07 && Ativas.Contains(x.Status))
                        : null),
                avaliacao.Resultado,
                avaliacao.Explicacao,
                valor,
                doTitular.Concat(doSubstituto).Select(x => x.Id).Distinct().ToList());
            return new AusenciaComContexto(dto, pessoa?.NomeNormalizado ?? string.Empty);
        }).ToList();
    }

    /// <summary>"motivo": o TipoOcorrencia, "NaoReconhecido" (motivo fora da tabela) ou "SemRegistro".</summary>
    public static string Motivo(AusenciaDia dia) => dia.Origem switch
    {
        OrigemAusenciaDia.NaoReconhecido => "NaoReconhecido",
        OrigemAusenciaDia.SemMarcacao or OrigemAusenciaDia.SemRegistro => "SemRegistro",
        _ => dia.Motivo?.ToString() ?? "NaoReconhecido",
    };

    public static IEnumerable<AusenciaComContexto> Filtrar(IEnumerable<AusenciaComContexto> dias, FiltroAusencias filtro)
    {
        if (filtro.Resultado is { } resultado)
        {
            dias = dias.Where(d => d.Dto.Resultado == resultado);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Q))
        {
            var termo = TextoNormalizado.Normalizar(filtro.Q);
            dias = dias.Where(d => d.NomeNormalizado.Contains(termo));
        }

        if (filtro.CargoId is { } cargoId)
        {
            dias = dias.Where(d => d.Dto.Titular.Cargo?.Id == cargoId);
        }

        if (filtro.Data is { } data)
        {
            dias = dias.Where(d => d.Dto.Data == data);
        }

        return dias;
    }

    /// <summary>docs/02: Pendente, depois Glosa, depois SemGlosa; dentro de cada grupo, data e nome.</summary>
    public static List<AusenciaDiaDto> Ordenar(IEnumerable<AusenciaComContexto> dias) =>
        dias.OrderBy(d => d.Dto.Resultado switch
            {
                ResultadoAusencia.Pendente => 0,
                ResultadoAusencia.Glosa => 1,
                _ => 2,
            })
            .ThenBy(d => d.Dto.Data)
            .ThenBy(d => d.NomeNormalizado, StringComparer.Ordinal)
            .ThenBy(d => d.Dto.Titular.Id)
            .Select(d => d.Dto)
            .ToList();

    private sealed record PendenciaDoDia(Guid Id, Guid ColaboradorId, RegraId Regra, StatusPendencia Status, List<DateOnly> Datas);
}
