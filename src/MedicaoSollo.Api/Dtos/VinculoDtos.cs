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

/// <summary>
/// Body do POST /competencias/{id}/planilha/vinculos/{vinculoId}/cadastrar-colaborador (docs/02 3.5-A, v0.8): só o CPF,
/// com 11 dígitos (pontuação aceita). Nome, matrícula, cargo, admissão e demissão vêm da linha da planilha.
/// </summary>
public sealed record CadastrarColaboradorRequest(string? Cpf);

/// <summary>Body do POST /competencias/{id}/planilha/vinculos/confirmar-lote (de 0,70 a 1,00).</summary>
public sealed record ConfirmarLoteRequest(decimal? MinimoSimilaridade);

/// <summary>Resposta do confirmar-lote: quantas linhas foram confirmadas e quantas sugeridas ficaram de fora.</summary>
public sealed record ConfirmarLoteResponse(int Confirmados, int Ignorados);

/// <summary>Body do PUT /competencias/{id}/paginas-anexas/{paginaId}.</summary>
public sealed record DecidirPaginaAnexaRequest(Guid? ColaboradorId, TipoAnexo? TipoAnexo, bool Descartar);
