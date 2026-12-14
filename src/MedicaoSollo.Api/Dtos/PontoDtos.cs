using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Api.Dtos;

// docs/04 4-D (M3-a): Excel do ponto. Nomes e matrículas vão só na resposta, nunca no log.

/// <param name="Mes">AAAA-MM.</param>
/// <param name="DataCorte">A maior data do mês com alguma batida; null se o arquivo não tem batida.</param>
/// <param name="Colaboradores">Vinculados com pelo menos um dia gravado.</param>
/// <param name="Dias">Dias gravados.</param>
public sealed record ImportacaoPontoResultadoDto(
    Guid ImportacaoId,
    string Mes,
    DateOnly? DataCorte,
    int Colaboradores,
    int Dias,
    IReadOnlyList<NaoVinculadoPontoDto> NaoVinculados,
    IReadOnlyList<LinhaRejeitadaDto> Rejeitadas,
    IReadOnlyList<TextoQuantidadeDto> OcorrenciasNaoReconhecidas);

public sealed record NaoVinculadoPontoDto(string? Matricula, string? Nome);

public sealed record TextoQuantidadeDto(string Texto, int Quantidade);

/// <summary>Um item de <c>GET</c> e <c>PUT /ponto/traducoes</c> (resposta).</summary>
public sealed record TraducaoPontoDto(string Texto, TipoTraducaoPonto Tipo);

/// <summary>
/// Um item do corpo do <c>PUT /ponto/traducoes</c> (uma lista simples). Os dois campos são anuláveis só para a
/// validação dizer qual falta: um <c>tipo</c> ausente nunca vira <c>Folga</c> por padrão.
/// </summary>
public sealed record TraducaoPontoEntradaDto(string? Texto, TipoTraducaoPonto? Tipo);

/// <summary>
/// <c>GET /ponto/traducoes?mes=</c>: a tabela inteira e, do mês, os textos da <c>Carga</c> que ela não conhece (com
/// quantos dias cada um tem, os mais frequentes primeiro).
/// </summary>
public sealed record TraducoesPontoDto(IReadOnlyList<TraducaoPontoDto> Traducoes, IReadOnlyList<TextoQuantidadeDto> NaoReconhecidas);
