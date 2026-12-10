using System.Globalization;
using System.Text.Json;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Persistencia;
using SituacaoDocumentos = MedicaoSollo.Infrastructure.Conferencia.SituacaoDocumentos;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// GET /competencias/{id}/colaboradores/{colaboradorId} (docs/02 seção 3.7, tela T06): tudo do colaborador no mês.
/// Traz dados de colaborador: o GET precisa de <c>[Auditar("Colaborador", RegistrarLeitura = true)]</c>.
/// </summary>
public static class ConsultasColaboradorCompetencia
{
    /// <param name="valoresVisiveis"><c>Competencia.ValoresVisiveisPara</c>: falso anula totalPosto, glosa, pontosImr e glosaSugerida.</param>
    /// <param name="podeVerPaginas"><c>OperacaoEnvio.PodeVerVinculosEPaginas</c>: falso devolve paginasAnexas vazia.</param>
    /// <returns>
    /// null (404) só se o colaborador não tem nem linha na medição nem cartão nesta competência (docs/02, 08/12).
    /// Cartão sem linha (R14) volta com <c>linha: null</c>.
    /// </returns>
    public static async Task<ColaboradorCompetenciaDto?> MontarAsync(
        this MedicaoSolloDbContext db, Competencia competencia, Guid colaboradorId, bool valoresVisiveis, bool podeVerPaginas,
        CancellationToken ct)
    {
        var competenciaId = competencia.Id;
        var linha = (await db.LinhasAsync(competenciaId, valoresVisiveis, colaboradorId, ct)).SingleOrDefault();

        var cartao = await db.CartoesPonto.AsNoTracking()
            .Include(c => c.Dias)
            .Where(c => c.CompetenciaId == competenciaId && c.ColaboradorId == colaboradorId)
            .OrderBy(c => c.PaginaPdf)
            .FirstOrDefaultAsync(ct);

        if (linha is null && cartao is null)
        {
            return null;
        }

        var ocorrencias = await db.Ocorrencias.AsNoTracking()
            .Where(o => o.CompetenciaId == competenciaId && o.ColaboradorId == colaboradorId)
            .OrderBy(o => o.DataInicio).ThenBy(o => o.Tipo)
            .ToListAsync(ct);

        var coberturas = await db.Coberturas.AsNoTracking()
            .Where(c => c.CompetenciaId == competenciaId && (c.TitularId == colaboradorId || c.SubstitutoId == colaboradorId))
            .OrderBy(c => c.Data)
            .ToListAsync(ct);

        var anexos = await db.ArquivosImportados.AsNoTracking()
            .Where(a => a.CompetenciaId == competenciaId && a.ColaboradorId == colaboradorId && !a.Excluido)
            .OrderBy(a => a.EnviadoEm)
            .ToListAsync(ct);

        var paginas = podeVerPaginas
            ? await db.PaginasAnexas.AsNoTracking()
                .Where(p => p.CompetenciaId == competenciaId
                    && (p.ColaboradorId == colaboradorId || (p.ColaboradorId == null && p.ColaboradorSugeridoId == colaboradorId)))
                .OrderBy(p => p.PaginaInicial)
                .ToListAsync(ct)
            : new List<PaginaAnexa>();

        var pendencias = await db.Pendencias.AsNoTracking()
            .Include(p => p.Interacoes)
            .Where(p => p.CompetenciaId == competenciaId && p.ColaboradorId == colaboradorId)
            .AsSplitQuery()
            .ToListAsync(ct);

        var ajustes = linha is null
            ? new List<AjusteManual>()
            : await db.AjustesManuais.AsNoTracking()
                .Where(a => a.LinhaMedicaoId == linha.Dto.Id && a.ReverteAjusteId == null)
                .OrderBy(a => a.Em)
                .ToListAsync(ct);

        // Nomes: colaboradores citados (coberturas, ocorrências, páginas) e usuários (enviou anexo, autor de ajuste).
        var pessoas = await db.ColaboradoresRefAsync(
            coberturas.SelectMany(c => new[] { (Guid?)c.TitularId, c.SubstitutoId })
                .Concat(ocorrencias.Select(o => o.SubstitutoId))
                .Concat(paginas.SelectMany(p => new[] { p.ColaboradorId, p.ColaboradorSugeridoId }))
                .Concat(anexos.Select(a => a.ColaboradorId))
                .Append(colaboradorId),
            ct);
        var usuarioIds = anexos.Select(a => a.EnviadoPorId).Concat(ajustes.Select(a => a.AutorId)).Distinct().ToList();
        var usuarios = usuarioIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Usuarios.AsNoTracking().Where(u => usuarioIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nome, ct);
        string Usuario(Guid id) => usuarios.GetValueOrDefault(id, "(usuário removido)");
        PessoaDto? Pessoa(Guid? id) => pessoas.Ref(id) is { } r ? new PessoaDto(r.Id, r.Nome) : null;

        // 08/12 (incluído em 09/12): sempre presente. Cargo = o da linha; sem linha, o cargo atual do cadastro.
        var cadastro = await db.Colaboradores.AsNoTracking()
            .Where(c => c.Id == colaboradorId)
            .Select(c => new { c.Id, c.Nome, c.Cpf, c.CargoAtualId })
            .SingleAsync(ct);
        var cargo = linha?.Dto.Cargo
                    ?? (cadastro.CargoAtualId is { } cargoAtual
                        ? await db.Cargos.AsNoTracking().Where(c => c.Id == cargoAtual)
                            .Select(c => new CargoResumoDto(c.Id, c.Nome)).SingleOrDefaultAsync(ct)
                        : null);
        var ausencias = ConsultasAusencias.Ordenar(await db.AusenciasAsync(competencia, valoresVisiveis, colaboradorId, ct));

        return new ColaboradorCompetenciaDto(
            new ColaboradorCompetenciaRefDto(cadastro.Id, cadastro.Nome, Cpf.Mascarar(cadastro.Cpf), cargo),
            linha?.Dto,
            cartao is null ? null : ParaCartaoDto(cartao),
            cartao is null ? new List<DiaPontoDto>() : cartao.Dias.OrderBy(d => d.Data).Select(ParaDiaDto).ToList(),
            ocorrencias
                .Select(o => new OcorrenciaDto(
                    o.Id, o.Origem, o.Tipo, o.DataInicio, o.DataFim, o.Fracao, o.Horas, o.Minutos, o.Tratamento,
                    Pessoa(o.SubstitutoId),
                    AnexoId: null, // a Ocorrencia ainda não guarda o ArquivoDto avulso que a comprova (só a página)
                    o.PaginaAnexaId))
                .ToList(),
            coberturas.Where(c => c.TitularId == colaboradorId).Select(ParaCoberturaDto).ToList(),
            coberturas.Where(c => c.SubstitutoId == colaboradorId).Select(ParaCoberturaDto).ToList(),
            anexos.Select(a => a.ParaDto(Usuario(a.EnviadoPorId), pessoas.Ref(a.ColaboradorId))).ToList(),
            paginas.Select(p => p.ParaDto(pessoas, SituacaoDocumentos.DatasComprovadas(ocorrencias, paginas))).ToList(),
            await db.ParaDtoAsync(pendencias, valoresVisiveis, ct),
            ajustes
                .Select(a => new AjusteManualDto(
                    a.Id, a.LinhaMedicaoId, JsonNamingPolicy.CamelCase.ConvertName(a.Campo.ToString()), a.ValorCalculado,
                    a.ValorAjustado, a.Justificativa, Usuario(a.AutorId), a.Em, a.Revertido))
                .ToList(),
            ausencias);

        CoberturaDto ParaCoberturaDto(Cobertura c) => new(
            c.Id, c.Data,
            Pessoa(c.TitularId) ?? new PessoaDto(c.TitularId, string.Empty),
            new SubstitutoCoberturaDto(c.SubstitutoId, Pessoa(c.SubstitutoId)?.Nome ?? c.SubstitutoNomeLido),
            c.Motivo, c.Status, c.PrimeiraBatidaSubstituto?.ToString("HH:mm", CultureInfo.InvariantCulture));
    }

    private static CartaoColaboradorDto ParaCartaoDto(CartaoPonto c) => new(
        c.Layout,
        c.Lotacao ?? string.Empty,
        c.Jornada ?? string.Empty,
        c.Assinado,
        Rodape(c),
        c.PaginaPdf,
        c.ArquivoId);

    /// <summary>
    /// null quando o rodapé é ilegível: falta algum dos campos que o contrato não aceita nulos (dias trabalhados,
    /// saldo do mês, faltas). Nunca inventa zero (D2).
    /// </summary>
    public static RodapeCartaoDto? Rodape(CartaoPonto c) =>
        c.DiasTrabalhados is { } dias && Horas(c.SaldoMesMinutos) is { } saldo && c.Faltas is { } faltas
            ? new RodapeCartaoDto(dias, saldo, faltas, c.FaltasInjustificadas, c.FaltasJustificadas)
            : null;

    private static DiaPontoDto ParaDiaDto(DiaPonto d) => new(
        d.Data,
        d.DiaSemana,
        d.Posto ?? string.Empty,
        Horas(d.CargaMinutos),
        d.Batidas.Select(b => new BatidaDto(b.Hora.ToString("HH:mm", CultureInfo.InvariantCulture), b.Ajustada)).ToList(),
        Horas(d.SaldoNegativoMinutos),
        Horas(d.SaldoPositivoMinutos),
        Horas(d.BancoSaldoMinutos),
        d.ObservacaoBruta,
        TipoInterpretado(d),
        d.CoberturaTipo is { } tipo ? new CoberturaDiaDto(tipo, d.CoberturaNomeLido ?? string.Empty, d.CoberturaColaboradorId) : null);

    /// <summary>tipoInterpretado: o TipoOcorrencia quando o dia é de ocorrência; senão o nome do TipoDiaPonto.</summary>
    public static string TipoInterpretado(DiaPonto d) =>
        d.TipoDia == TipoDiaPonto.Ocorrencia && d.TipoOcorrencia is { } tipo ? tipo.ToString() : d.TipoDia.ToString();

    /// <summary>Minutos → "HH:mm" com sinal quando negativo ("-03:15"). null fica null.</summary>
    public static string? Horas(int? minutos)
    {
        if (minutos is not { } valor)
        {
            return null;
        }

        var absoluto = Math.Abs(valor);
        return $"{(valor < 0 ? "-" : string.Empty)}{absoluto / 60:00}:{absoluto % 60:00}";
    }
}
