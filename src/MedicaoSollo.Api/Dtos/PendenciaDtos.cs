using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.8

/// <summary><c>colaborador</c> do PendenciaDto: sem matrícula (diferente do ColaboradorRefDto).</summary>
public sealed record ColaboradorPendenciaDto(Guid Id, string Nome, string CpfMascarado);

public sealed record CienteFiscalDto(string Por, DateTimeOffset Em);

public sealed record InteracaoPendenciaDto(
    Guid Id,
    string Autor,
    Perfil Perfil,
    string Texto,
    IReadOnlyList<ArquivoDto> Anexos,
    DateTimeOffset Em);

/// <summary>v0.8: onde ver o problema. Ex.: { cartão, pág. 118, "Cartão de ponto, dia 14/11" }. Sem nome na descrição.</summary>
public sealed record EvidenciaPendenciaDto(Guid ArquivoId, int Pagina, string Descricao);

/// <param name="PontosImr">null para a Sollo com valores restritos (docs/02 seção 3.7) ou regra sem IMR.</param>
/// <param name="GlosaSugerida">null para a Sollo com valores restritos ou regra sem glosa.</param>
/// <param name="Natureza">v0.8 (D32): padrão da regra (tabela da seção 3.8); R07 conforme a escolaridade.</param>
/// <param name="Evidencias">v0.8: páginas do PDF de ponto; vazia nas regras da planilha.</param>
public sealed record PendenciaDto(
    Guid Id,
    RegraId Regra,
    Severidade Severidade,
    StatusPendencia Status,
    ColaboradorPendenciaDto? Colaborador,
    IReadOnlyList<DateOnly> Datas,
    string Titulo,
    string Texto,
    int SecaoOficio,
    int? PontosImr,
    IndicadorImr? IndicadorImr,
    decimal? GlosaSugerida,
    bool Advertencia,
    NaturezaPendencia Natureza,
    IReadOnlyList<EvidenciaPendenciaDto> Evidencias,
    CienteFiscalDto? CienteFiscal,
    IReadOnlyList<InteracaoPendenciaDto> Interacoes,
    DateTimeOffset CriadaEm,
    DateTimeOffset AtualizadaEm);
