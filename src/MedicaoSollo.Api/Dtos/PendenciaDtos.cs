using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.8

/// <summary><c>colaborador</c> do PendenciaDto: sem matrícula (diferente do ColaboradorRefDto).</summary>
public sealed record ColaboradorPendenciaDto(Guid Id, string Nome, string CpfMascarado);

public sealed record CienteFiscalDto(string Por, DateTimeOffset Em);

/// <param name="Tipo">docs/04 4-G (campo novo): Mensagem, RespostaSollo, Decisao ou Reabertura.</param>
/// <param name="RecebidaEm">Só na resposta da Sollo: quando chegou (AAAA-MM-DD).</param>
/// <param name="Origem">Só na resposta da Sollo: por onde chegou (opcional).</param>
public sealed record InteracaoPendenciaDto(
    Guid Id,
    string Autor,
    Perfil Perfil,
    string Texto,
    IReadOnlyList<ArquivoDto> Anexos,
    DateTimeOffset Em,
    TipoInteracaoPendencia Tipo = TipoInteracaoPendencia.Mensagem,
    DateOnly? RecebidaEm = null,
    string? Origem = null);

// ---- docs/04 4-G: escrita das pendências (fluxo novo) ----

/// <summary><c>POST /competencias/{id}/pendencias</c> (docs/02 3.8, body de 09/12).</summary>
public sealed record CriarPendenciaRequest(
    Guid? ColaboradorId, List<string>? Datas, string? Titulo, string? Texto, int? SecaoOficio, string? Natureza);

/// <summary><c>POST /pendencias/{id}/resposta-sollo</c>: a fiscalização registra a resposta da Sollo.</summary>
public sealed record RespostaSolloRequest(string? Texto, string? RecebidaEm, string? Origem);

/// <summary><c>POST /pendencias/{id}/decisao</c> (docs/02 3.8).</summary>
public sealed record DecisaoPendenciaRequest(string? Decisao, string? Justificativa);

/// <summary><c>POST /pendencias/{id}/reabrir</c> (docs/02 3.8).</summary>
public sealed record ReabrirPendenciaRequest(string? Justificativa);

/// <summary><c>POST /competencias/{id}/pendencias/decisao-lote</c>: a mesma decisão para várias pendências (tudo ou nada).</summary>
public sealed record DecisaoLoteRequest(List<Guid>? PendenciaIds, string? Decisao, string? Justificativa);

public sealed record DecisaoLoteDto(int Decididas);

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
