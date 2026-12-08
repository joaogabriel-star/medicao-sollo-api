using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.4

public sealed record CriarCompetenciaRequest(string Mes);

public sealed record TotaisCompetenciaDto(decimal ValorCheio, decimal TotalFaturavel, decimal Glosa);

public sealed record ContagemPendenciasDto(int Abertas, int Respondidas, int Total);

/// <param name="AcoesPermitidas">
/// v0.7 (revisão de 03/12): movido do Detalhe para o Resumo, para a T02 decidir o clique sem chamada extra.
/// </param>
public sealed record CompetenciaResumoDto(
    Guid Id,
    string Mes,
    StatusCompetencia Status,
    IReadOnlyList<AcaoCompetencia> AcoesPermitidas,
    TotaisCompetenciaDto? Totais,
    ContagemPendenciasDto Pendencias,
    DateTimeOffset AtualizadaEm,
    bool ValoresRestritos);

/// <summary>
/// "extends CompetenciaResumoDto" no docs/02: os campos do resumo vêm primeiro (inclusive acoesPermitidas, herdado
/// desde a v0.7), depois os do detalhe. Em C# é um record plano (o JSON é o mesmo).
/// </summary>
public sealed record CompetenciaDetalheDto(
    Guid Id,
    string Mes,
    StatusCompetencia Status,
    IReadOnlyList<AcaoCompetencia> AcoesPermitidas,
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
    IReadOnlyList<HistoricoStatusDto> Historico);

// docs/02 seção 3.7

public sealed record ProvisoesDto(decimal DecimoTerceiro, decimal Ferias, decimal FgtsRescisao, decimal GrupoA, decimal Total);

/// <param name="TotalPosto">C01. null para a Sollo com valores restritos (regra 9 do CLAUDE.md).</param>
/// <param name="Glosa">C02. null para a Sollo com valores restritos.</param>
/// <param name="PendenciasAbertas">Pendências e avisos do colaborador com status Aberta ou Respondida.</param>
/// <param name="Ajustada">Há AjusteManual vigente (não revertido) em algum campo da linha.</param>
public sealed record LinhaMedicaoDto(
    Guid Id,
    ColaboradorRefDto Colaborador,
    CargoResumoDto Cargo,
    decimal ValorPosto,
    decimal Remuneracao,
    decimal DiasFaturados,
    decimal FaltaDias,
    int FaltaHoras,
    int FaltaMinutos,
    decimal CoberturaDias,
    decimal? TotalPosto,
    decimal? Glosa,
    bool OptanteVt,
    decimal VtValor,
    decimal VaDia,
    int VaDias,
    decimal VaTotal,
    decimal SalarioBruto,
    ProvisoesDto Provisoes,
    int PendenciasAbertas,
    Semaforo Semaforo,
    bool Ajustada);

/// <summary>Resposta de GET /competencias/{id}/medicao/totais (docs/02 seção 3.7). Totais null = ainda não processada.</summary>
public sealed record TotaisMedicaoDto(
    TotaisCompetenciaDto? Totais,
    IReadOnlyList<TotaisCargoDto> PorCargo,
    IReadOnlyList<TotaisRegraDto> PorRegra);

public sealed record TotaisCargoDto(
    CargoResumoDto Cargo,
    int Colaboradores,
    decimal ValorCheio,
    decimal TotalFaturavel,
    decimal Glosa);

/// <summary>07/12 (etapa 3a): pendências de pé (Aberta, Respondida, Mantida) e a soma da glosa sugerida, por regra.</summary>
public sealed record TotaisRegraDto(RegraId Regra, int Pendencias, decimal Glosa);

public sealed record ImrResumoDto(int Pontos, decimal DescontoPercentual);

// docs/02 seção 3.10

public sealed record ImrDto(
    IReadOnlyList<ItemImrDto> Itens,
    int PontosTotal,
    int PontosPossiveis,
    int Faixa,
    decimal DescontoPercentual,
    decimal ValorDesconto,
    decimal BaseDesconto);

public sealed record ItemImrDto(
    IndicadorImr Indicador,
    int PontosPorOcorrencia,
    int Ocorrencias,
    int Subtotal,
    OrigemItemImr Origem,
    IReadOnlyList<Guid> PendenciaIds,
    string? Observacao,
    int OcorrenciasPossiveis);

public sealed record HistoricoStatusDto(StatusCompetencia? De, StatusCompetencia Para, string Por, DateTimeOffset Em);
