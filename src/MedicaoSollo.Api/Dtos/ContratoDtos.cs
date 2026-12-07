using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.2

/// <param name="AcoesPermitidas">v0.7 (revisão de 03/12): calculado pelo backend para o usuário do token.</param>
public sealed record ContratoDto(
    Guid Id,
    string Numero,
    string Contratante,
    string Contratada,
    string CnpjContratada,
    string Objeto,
    DateOnly VigenciaInicio,
    DateOnly? VigenciaFim,
    IReadOnlyList<AcaoContrato> AcoesPermitidas);

public sealed record ParametrosDto(
    decimal DivisorHoraDia,
    PercentuaisProvisaoDto Percentuais,
    IReadOnlyList<FaixaImrDto> ImrFaixas,
    IReadOnlyDictionary<IndicadorImr, int> ImrPontos,
    int ToleranciaSaldoHorasMinutos,
    int ToleranciaChegadaCoberturaMinutos,
    IReadOnlyList<Guid> CargosSemCoberturaFerias,
    bool DescontoVaFalta,
    bool MeioPeriodoSemBatidaEhAusencia,
    int DiasLicencaRegistro,
    bool ImrSobreFaturaPosGlosa,
    bool FeriasIsentasGeramGlosa,
    IReadOnlyList<DateOnly> FeriadosExtras,
    decimal ToleranciaValoresReais,
    string VigenciaGlosaDispensa,
    bool RestringirValoresSollo,
    bool SolloOperaEnvio);

public sealed record PercentuaisProvisaoDto(decimal DecimoTerceiro, decimal Ferias, decimal FgtsRescisao, decimal GrupoA);

public sealed record FaixaImrDto(int De, int? Ate, decimal DescontoPercentual);
