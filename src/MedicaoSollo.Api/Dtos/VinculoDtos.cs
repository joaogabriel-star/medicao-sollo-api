using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.5-A (v0.7): vínculos das linhas da planilha e páginas anexas do PDF único.

/// <summary><c>ColaboradorRefDto &amp; { similaridade }</c>: candidato sugerido, com a similaridade do nome (0 a 1).</summary>
public sealed record SugestaoColaboradorDto(Guid Id, string Nome, string CpfMascarado, string Matricula, decimal Similaridade);

public sealed record VinculoLinhaPlanilhaDto(
    Guid Id,
    int LinhaPlanilha,
    string NomeNaPlanilha,
    string? MatriculaNaPlanilha,
    string? CargoNaPlanilha,
    StatusVinculo Status,
    ColaboradorRefDto? Colaborador,
    IReadOnlyList<SugestaoColaboradorDto> Sugestoes,
    ObservacaoOficioDto? ObservacaoOficio); // 3c-B: anotação da fiscalização que vai ao ofício

/// <summary>3c-B: a pendência manual da linha (seção 2 do ofício) e o texto da fiscalização.</summary>
public sealed record ObservacaoOficioDto(Guid PendenciaId, string Texto);

/// <summary>Body do PUT /competencias/{id}/planilha/vinculos/{vinculoId}/observacao. Null remove a observação.</summary>
public sealed record ObservacaoOficioRequest(string? Texto);

public sealed record PaginaAnexaDto(
    Guid Id,
    Guid ArquivoId,
    int PaginaInicial,
    int PaginaFinal,
    StatusVinculo Status,
    ColaboradorRefDto? ColaboradorSugerido,
    OrigemSugestao? OrigemSugestao,
    ColaboradorRefDto? Colaborador,
    TipoAnexo? TipoAnexo,
    IReadOnlyList<DateOnly> Datas,      // v0.8: dias que a página comprova (vazio enquanto não confirmada)
    string? TituloDetectado,            // 3c-C, B3: título do catálogo fixo; null em imagem ou sem título conhecido
    TipoAnexo? TipoDetectado,           // 3c-C, B3: deduzido do título e das palavras; só desempata a ligação
    IReadOnlyList<DateOnly> DatasLidas); // 3c-B: datas dd/mm/aaaa do mês no texto da página (vazio se imagem)

// v0.8: GET /competencias/{id}/documentos-por-colaborador (T03, aba Atestados).

/// <summary>Cartão do colaborador no PDF único, para mostrar AO LADO do atestado.</summary>
public sealed record CartaoPaginaDto(Guid ArquivoId, int PaginaPdf);

/// <summary>Um dia com ocorrência que exige documento. <c>situacao</c> nunca é <c>NaoExige</c> aqui.</summary>
public sealed record DiaDocumentoDto(
    DateOnly Data,
    TipoOcorrencia Tipo,
    decimal Fracao,
    SituacaoDocumento Situacao,
    IReadOnlyList<Guid> PaginaAnexaIds,
    IReadOnlyList<Guid> AnexoIds);

public sealed record ContagensDocumentosDto(int Comprovados, int Sugeridos, int SemDocumento);

public sealed record DocumentosColaboradorDto(
    ColaboradorRefDto Colaborador,
    string Resumo,
    CartaoPaginaDto? Cartao,
    IReadOnlyList<DiaDocumentoDto> Dias,
    IReadOnlyList<PaginaAnexaDto> Paginas,
    ContagensDocumentosDto Contagens);

/// <summary>Body do PUT /competencias/{id}/planilha/vinculos/{vinculoId}.</summary>
public sealed record ConfirmarVinculoRequest(Guid? ColaboradorId);

/// <summary>
/// Body do POST /competencias/{id}/planilha/vinculos/{vinculoId}/cadastrar-colaborador (docs/02 3.5-A, v0.8): só o CPF,
/// com 11 dígitos (pontuação aceita). Nome, matrícula, cargo, admissão e demissão vêm da linha da planilha.
/// </summary>
public sealed record CadastrarColaboradorRequest(string? Cpf);

/// <summary>Body do POST /competencias/{id}/planilha/vinculos/confirmar-lote (de 0,70 a 1,00).</summary>
public sealed record ConfirmarLoteRequest(decimal? MinimoSimilaridade);

/// <summary>Resposta do confirmar-lote: quantas linhas foram confirmadas e quantas sugeridas ficaram de fora.</summary>
public sealed record ConfirmarLoteResponse(int Confirmados, int Ignorados);

/// <summary>
/// Body do PUT /competencias/{id}/paginas-anexas/{paginaId}. <c>Datas</c> (v0.8, opcional): os dias que a página
/// comprova; nulo ou vazio = vínculo automático pelo tipo e pela proximidade.
/// </summary>
/// <param name="Devolver">3c-C, B6: a página volta a SemSugestao, sem dono (não é deste colaborador; desfaz descarte).</param>
public sealed record DecidirPaginaAnexaRequest(
    Guid? ColaboradorId, TipoAnexo? TipoAnexo, bool Descartar, IReadOnlyList<DateOnly>? Datas = null, bool Devolver = false);
