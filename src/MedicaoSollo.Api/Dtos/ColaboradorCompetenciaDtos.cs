using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.7 (visão do colaborador no mês, T06) e 3.9 (AjusteManualDto)

/// <summary>{ id, nome } de titular, substituto e ocorrência.</summary>
public sealed record PessoaDto(Guid Id, string Nome);

/// <summary>Substituto da cobertura: o id é null quando o nome lido não casou com ninguém.</summary>
public sealed record SubstitutoCoberturaDto(Guid? Id, string Nome);

/// <param name="SaldoMes">Saldo do mês do rodapé, "-03:15" / "01:20".</param>
public sealed record RodapeCartaoDto(
    int DiasTrabalhados, string SaldoMes, int Faltas, int? FaltasInjustificadas, int? FaltasJustificadas);

/// <param name="Rodape">08/12: null = rodapé ilegível (a tela mostra "não lido").</param>
public sealed record CartaoColaboradorDto(
    LayoutCartao Layout, string Lotacao, string Jornada, bool Assinado, RodapeCartaoDto? Rodape, int PaginaPdf, Guid ArquivoId);

public sealed record BatidaDto(string Hora, bool Ajustada);

public sealed record CoberturaDiaDto(TipoCoberturaPonto Tipo, string NomeLido, Guid? ColaboradorId);

/// <param name="TipoInterpretado">Um TipoOcorrencia ou "FolgaEscala", "Feriado", "Normal", "SemRegistro" (string única).</param>
public sealed record DiaPontoDto(
    DateOnly Data,
    string DiaSemana,
    string Posto,
    string? Carga,
    IReadOnlyList<BatidaDto> Batidas,
    string? SaldoNegativo,
    string? SaldoPositivo,
    string? BancoSaldo,
    string? ObservacaoBruta,
    string TipoInterpretado,
    CoberturaDiaDto? Cobertura);

/// <param name="Fracao">1 ou 0,5.</param>
/// <param name="AnexoId">ArquivoDto ("Outros documentos") que comprova a ocorrência.</param>
/// <param name="PaginaAnexaId">08/12: ou a PaginaAnexa confirmada do PDF único. Os dois podem ser null (R08).</param>
public sealed record OcorrenciaDto(
    Guid Id,
    OrigemOcorrencia Origem,
    TipoOcorrencia Tipo,
    DateOnly DataInicio,
    DateOnly DataFim,
    decimal Fracao,
    int Horas,
    int Minutos,
    Tratamento Tratamento,
    PessoaDto? Substituto,
    Guid? AnexoId,
    Guid? PaginaAnexaId);

/// <param name="PrimeiraBatidaSubstituto">"HH:mm" ou null (era da R18, removida; mantido por compatibilidade).</param>
public sealed record CoberturaDto(
    Guid Id,
    DateOnly Data,
    PessoaDto Titular,
    SubstitutoCoberturaDto Substituto,
    TipoOcorrencia? Motivo,
    StatusConciliacaoCobertura Status,
    string? PrimeiraBatidaSubstituto);

/// <param name="Campo">"faltaDias" | "faltaHoras" | "faltaMinutos" | "coberturaDias" | "vaDias" | "vtValor" (camelCase, docs/02 3.9).</param>
public sealed record AjusteManualDto(
    Guid Id,
    Guid LinhaMedicaoId,
    string Campo,
    decimal ValorCalculado,
    decimal ValorAjustado,
    string Justificativa,
    string Autor,
    DateTimeOffset Em,
    bool Revertido);

/// <param name="Linha">08/12: null = cartão sem linha na planilha (R14).</param>
/// <summary>
/// 08/12 (incluído em 09/12): sempre presente, inclusive com <c>linha: null</c>. Cargo = o da linha da medição; sem
/// linha, o cargo atual do cadastro (null se não houver).
/// </summary>
public sealed record ColaboradorCompetenciaRefDto(Guid Id, string Nome, string CpfMascarado, CargoResumoDto? Cargo);

/// <summary>v0.8: titular do dia de ausência. Cargo = o da linha da medição.</summary>
public sealed record TitularAusenciaDto(Guid Id, string Nome, CargoResumoDto? Cargo);

/// <param name="EmDobro">R21 de quem cobriu no dia.</param>
/// <param name="RequisitoOk">R07; null = não avaliado (substituto não identificado ou cobertura não efetiva).</param>
/// <param name="Cartao">
/// 3c-B (09/12): página do cartão de QUEM COBRIU (o cartão que tem o dia; senão o primeiro dele). Null se o substituto
/// não foi identificado ou não tem cartão na competência.
/// </param>
public sealed record CoberturaAusenciaDto(
    SubstitutoCoberturaDto Substituto, StatusConciliacaoCobertura Status, bool EmDobro, bool? RequisitoOk, CartaoPaginaDto? Cartao);

/// <summary>
/// v0.8 (docs/02 seção 3.7): um dia de ausência de um titular, com o resultado calculado na leitura.
/// </summary>
/// <param name="Motivo">Um TipoOcorrencia, "SemRegistro" (dia útil sem batida e sem ocorrência) ou "NaoReconhecido"
/// (motivo do ponto fora da tabela de códigos).</param>
/// <param name="ValorGlosa">Valor do dia (E ÷ dias do mês × fração). Null quando SemGlosa ou com valoresRestritos.
/// É só o valor do dia: a glosa da linha inclui horas, minutos, VT e o vínculo, e não é a soma destes valores.</param>
public sealed record AusenciaDiaDto(
    DateOnly Data,
    TitularAusenciaDto Titular,
    string Motivo,
    decimal Fracao,
    SituacaoDocumento Documento,
    bool ExigeCobertura,
    Tratamento Tratamento,
    CoberturaAusenciaDto? Cobertura,
    ResultadoAusencia Resultado,
    string Explicacao,
    decimal? ValorGlosa,
    IReadOnlyList<Guid> PendenciaIds);

public sealed record ColaboradorCompetenciaDto(
    ColaboradorCompetenciaRefDto Colaborador,
    LinhaMedicaoDto? Linha,
    CartaoColaboradorDto? Cartao,
    IReadOnlyList<DiaPontoDto> Dias,
    IReadOnlyList<OcorrenciaDto> Ocorrencias,
    IReadOnlyList<CoberturaDto> CoberturasRecebidas,
    IReadOnlyList<CoberturaDto> CoberturasRealizadas,
    IReadOnlyList<ArquivoDto> Anexos,
    IReadOnlyList<PaginaAnexaDto> PaginasAnexas,
    IReadOnlyList<PendenciaDto> Pendencias,
    IReadOnlyList<AjusteManualDto> Ajustes,
    IReadOnlyList<AusenciaDiaDto> Ausencias);
