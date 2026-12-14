using MedicaoSollo.Domain.Ausencias;

namespace MedicaoSollo.Api.Dtos;

// docs/04 4-B (M2): prévia do pacote do dia 28. Sem nomes (o front mostra pelo id).

/// <param name="Mes">AAAA-MM.</param>
/// <param name="SemDocumento">Registros sem nenhum documento (o e-mail da chefia não conta como documento).</param>
public sealed record PacoteDia28Dto(
    string Mes,
    PeriodoApuracaoDto PeriodoApuracao,
    int TotalRegistros,
    int SemDocumento,
    IReadOnlyList<ItemPacoteDia28Dto> Itens);

public sealed record PeriodoApuracaoDto(DateOnly Inicio, DateOnly Fim);

/// <param name="Matricula">A atual do cadastro.</param>
/// <param name="Cargo">O nome do cargo atual do cadastro.</param>
/// <param name="DataInicio">Do registro inteiro (pode começar antes do mês).</param>
/// <param name="DataFim">Do registro inteiro (pode terminar depois do mês).</param>
/// <param name="Dias">Dias do período dentro do mês × fração (corridos; docs/04 4-B).</param>
public sealed record ItemPacoteDia28Dto(
    Guid RegistroId,
    Guid ColaboradorId,
    string? Matricula,
    string? Cargo,
    TipoDocumentoAusencia TipoDocumento,
    DateOnly DataInicio,
    DateOnly DataFim,
    decimal Dias,
    Guid? SubstitutoId,
    bool HouveCobertura,
    bool TemDocumento);
