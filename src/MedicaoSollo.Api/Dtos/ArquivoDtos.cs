using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seções 3.5 e 3.6. Os endpoints de upload e de processamento vêm na etapa 2;
// os DTOs já existem porque o CompetenciaDetalheDto os referencia.

public sealed record ArquivoDto(
    Guid Id,
    TipoArquivo Tipo,
    TipoAnexo? TipoAnexo,
    string NomeOriginal,
    long TamanhoBytes,
    string Sha256,
    int Versao,
    bool Vigente,
    Guid? ColaboradorId,
    DateOnly? Data,
    ColaboradorRefDto? Colaborador, // v0.7 (03/12): o mesmo colaborador de ColaboradorId, com nome, para a lista
    string EnviadoPor,
    DateTimeOffset EnviadoEm);

/// <summary>
/// Resposta de GET /arquivos/{id}/download: URL temporária (5 min) que abre o arquivo sem cabeçalho Authorization.
/// </summary>
public sealed record UrlDownloadDto(string Url, DateTimeOffset ExpiraEm);

/// <summary><see cref="ArquivoErroImportacao"/> fica no domínio (Domain.Enums), porque o Processamento o guarda.</summary>
public sealed record ErroImportacaoDto(ArquivoErroImportacao Arquivo, string Local, string Codigo, string Mensagem);

public sealed record ContagensProcessamentoDto(
    int ColaboradoresPlanilha,
    int CartoesLidos,
    int DiasLidos,
    int Ocorrencias,
    int Coberturas,
    int AnexosVinculados,
    int AnexosSemVinculo,
    // v0.7
    int PaginasPdf,
    int LinhasPlanilhaConfirmadas,
    int LinhasPlanilhaPendentes,
    int PaginasAnexasConfirmadas,
    int PaginasAnexasPendentes,
    int CartoesSemAssinatura);

public sealed record PendenciasProcessamentoDto(
    int Novas,
    int Mantidas,
    int ResolvidasPorReprocessamento,
    IReadOnlyDictionary<RegraId, int> PorRegra);

public sealed record ResultadoProcessamentoDto(
    Guid Id,
    DateTimeOffset ExecutadoEm,
    string ExecutadoPor,
    long DuracaoMs,
    bool Sucesso,
    IReadOnlyList<ErroImportacaoDto> ErrosLayout,
    IReadOnlyList<ErroImportacaoDto> AvisosImportacao,
    ContagensProcessamentoDto Contagens,
    PendenciasProcessamentoDto Pendencias);
