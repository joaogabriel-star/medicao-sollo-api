using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.8

/// <summary><c>colaborador</c> do PendenciaDto: sem matrícula (diferente do ColaboradorRefDto).</summary>
public sealed record ColaboradorPendenciaDto(Guid Id, string Nome, string CpfMascarado);

public sealed record CienteFiscalDto(string Por, DateTimeOffset Em);

public sealed record InteracaoPendenciaDto(
    Guid Id,
    string Autor,
    Perfil Perfil,
    string Texto,
    IReadOnlyList<ArquivoDto> Anexos,
    DateTimeOffset Em);

/// <param name="PontosImr">null para a Sollo com valores restritos (docs/02 seção 3.7) ou regra sem IMR.</param>
/// <param name="GlosaSugerida">null para a Sollo com valores restritos ou regra sem glosa.</param>
public sealed record PendenciaDto(
    Guid Id,
    RegraId Regra,
    Severidade Severidade,
    StatusPendencia Status,
    ColaboradorPendenciaDto? Colaborador,
    IReadOnlyList<DateOnly> Datas,
    string Titulo,
    string Texto,
    int SecaoOficio,
    int? PontosImr,
    IndicadorImr? IndicadorImr,
    decimal? GlosaSugerida,
    bool Advertencia,
    CienteFiscalDto? CienteFiscal,
    IReadOnlyList<InteracaoPendenciaDto> Interacoes,
    DateTimeOffset CriadaEm,
    DateTimeOffset AtualizadaEm);
