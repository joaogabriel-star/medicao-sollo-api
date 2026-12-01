using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.3

public sealed record CargoDto(
    Guid Id,
    string Nome,
    IReadOnlyList<string> Aliases,
    ValorVigenteDto? ValorVigente,
    RequisitosCargoDto Requisitos);

public sealed record ValorVigenteDto(
    decimal ValorPosto,
    decimal Remuneracao,
    decimal VaDia,
    DateOnly VigenteDesde,
    DateOnly? VigenteAte);

public sealed record RequisitosCargoDto(
    Escolaridade Escolaridade,
    bool ExigeRegistroProfissional,
    bool ExigeIdiomaAvancado,
    int ExperienciaMesesMin,
    int ExperienciaAdmPublicaMesesMin,
    IReadOnlyList<string> Cursos);

/// <summary>Body de POST /contratos/{contratoId}/cargos/{cargoId}/valores (docs/02 seção 3.3).</summary>
public sealed record NovoValorCargoRequest(
    decimal ValorPosto,
    decimal Remuneracao,
    decimal VaDia,
    DateOnly VigenteDesde);

public sealed record ColaboradorDto(
    Guid Id,
    string CpfMascarado,
    string Nome,
    IReadOnlyList<string> Matriculas,
    CargoResumoDto? CargoAtual,
    DateOnly Admissao,
    DateOnly? Demissao,
    QualificacoesDto Qualificacoes);

public sealed record CargoResumoDto(Guid Id, string Nome);

public sealed record QualificacoesDto(
    Escolaridade Escolaridade,
    bool RegistroProfissional,
    bool IdiomaAvancado,
    int ExperienciaMeses,
    int ExperienciaAdmPublicaMeses,
    IReadOnlyList<Guid> ComprovanteArquivoIds);
