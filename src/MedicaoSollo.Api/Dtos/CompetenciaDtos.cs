using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.4

public sealed record CriarCompetenciaRequest(string Mes);

public sealed record TotaisCompetenciaDto(decimal ValorCheio, decimal TotalFaturavel, decimal Glosa);

public sealed record ContagemPendenciasDto(int Abertas, int Respondidas, int Total);

public sealed record CompetenciaResumoDto(
    Guid Id,
    string Mes,
    StatusCompetencia Status,
    TotaisCompetenciaDto? Totais,
    ContagemPendenciasDto Pendencias,
    DateTimeOffset AtualizadaEm,
    bool ValoresRestritos);

/// <summary>
/// "extends CompetenciaResumoDto" no docs/02: os campos do resumo vêm primeiro, depois os do detalhe.
/// Em C# é um record plano (o JSON é o mesmo).
/// </summary>
public sealed record CompetenciaDetalheDto(
    Guid Id,
    string Mes,
    StatusCompetencia Status,
    TotaisCompetenciaDto? Totais,
    ContagemPendenciasDto Pendencias,
    DateTimeOffset AtualizadaEm,
    bool ValoresRestritos,
    Guid ContratoId,
    int DiasNoMes,
    string? NumeroOficio,
    string? NumeroNf,
    string? NumeroProcessoSei,
    IReadOnlyList<ArquivoDto> Arquivos,
    ResultadoProcessamentoDto? UltimoProcessamento,
    ImrResumoDto? Imr,
    IReadOnlyList<HistoricoStatusDto> Historico,
    IReadOnlyList<AcaoCompetencia> AcoesPermitidas);

/// <summary>
/// Resposta de GET /competencias/{id}/medicao/totais. O docs/02 diz só "Totais e contagens por cargo"
/// e não define o DTO; este formato é uma PROPOSTA a confirmar no docs/02.
/// </summary>
public sealed record TotaisMedicaoDto(TotaisCompetenciaDto? Totais, IReadOnlyList<TotaisCargoDto> PorCargo);

public sealed record TotaisCargoDto(
    CargoResumoDto Cargo,
    int Colaboradores,
    decimal ValorCheio,
    decimal TotalFaturavel,
    decimal Glosa);

public sealed record ImrResumoDto(int Pontos, decimal DescontoPercentual);

public sealed record HistoricoStatusDto(StatusCompetencia? De, StatusCompetencia Para, string Por, DateTimeOffset Em);
