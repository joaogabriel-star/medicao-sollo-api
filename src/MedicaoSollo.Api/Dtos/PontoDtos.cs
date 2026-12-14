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
