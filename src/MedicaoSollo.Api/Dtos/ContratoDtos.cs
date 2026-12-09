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

/// <param name="LimiteJornadaContinuaMinutos">
/// v0.8 (R12): 360. Fica por último e com padrão para um PUT de um front anterior à v0.8 (sem o campo) manter 360,
/// em vez de cair em 0 e ser recusado. A ordem dos campos no JSON não faz parte do contrato.
/// </param>
/// <param name="ToleranciaJornadaContinuaMinutos">
/// Q34 (09/12, provisório): 10. Pelo mesmo motivo do limite, fica no fim e com padrão: um PUT sem o campo mantém 10.
/// </param>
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
    bool SolloOperaEnvio,
    int LimiteJornadaContinuaMinutos = 360,
    int ToleranciaJornadaContinuaMinutos = 10);

public sealed record PercentuaisProvisaoDto(decimal DecimoTerceiro, decimal Ferias, decimal FgtsRescisao, decimal GrupoA);

public sealed record FaixaImrDto(int De, int? Ate, decimal DescontoPercentual);
