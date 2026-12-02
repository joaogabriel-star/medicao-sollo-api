using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.2

public sealed record ContratoDto(
    Guid Id,
    string Numero,
    string Contratante,
    string Contratada,
    string CnpjContratada,
    string Objeto,
    DateOnly VigenciaInicio,
    DateOnly? VigenciaFim);

public sealed record ParametrosDto(
    decimal DivisorHoraDia,
    PercentuaisProvisaoDto Percentuais,
    IReadOnlyList<FaixaImrDto> ImrFaixas,
    IReadOnlyDictionary<IndicadorImr, int> ImrPontos,
    int ToleranciaSaldoHorasMinutos,
    int ToleranciaChegadaCoberturaMinutos,
    IReadOnlyList<Guid> CargosSemCoberturaFerias,
    string VigenciaGlosaDispensa,
    bool RestringirValoresSollo);

public sealed record PercentuaisProvisaoDto(decimal DecimoTerceiro, decimal Ferias, decimal FgtsRescisao, decimal GrupoA);

public sealed record FaixaImrDto(int De, int? Ate, decimal DescontoPercentual);
