using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.5-A (v0.7): vínculos das linhas da planilha e páginas anexas do PDF único.

/// <summary><c>ColaboradorRefDto &amp; { similaridade }</c>: candidato sugerido, com a similaridade do nome (0 a 1).</summary>
public sealed record SugestaoColaboradorDto(Guid Id, string Nome, string CpfMascarado, string Matricula, decimal Similaridade);

public sealed record VinculoLinhaPlanilhaDto(
    Guid Id,
    int LinhaPlanilha,
    string NomeNaPlanilha,
    string? MatriculaNaPlanilha,
    string? CargoNaPlanilha,
    StatusVinculo Status,
    ColaboradorRefDto? Colaborador,
    IReadOnlyList<SugestaoColaboradorDto> Sugestoes);

public sealed record PaginaAnexaDto(
    Guid Id,
    Guid ArquivoId,
    int PaginaInicial,
    int PaginaFinal,
    StatusVinculo Status,
    ColaboradorRefDto? ColaboradorSugerido,
    OrigemSugestao? OrigemSugestao,
    ColaboradorRefDto? Colaborador,
    TipoAnexo? TipoAnexo);

/// <summary>Body do PUT /competencias/{id}/planilha/vinculos/{vinculoId}.</summary>
public sealed record ConfirmarVinculoRequest(Guid? ColaboradorId);

/// <summary>Body do PUT /competencias/{id}/paginas-anexas/{paginaId}.</summary>
public sealed record DecidirPaginaAnexaRequest(Guid? ColaboradorId, TipoAnexo? TipoAnexo, bool Descartar);
