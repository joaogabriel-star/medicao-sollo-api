using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/04 4-G (bloco final, 16/12): painel do mês (T04), saídas (T08) e fechamento. Só contagens e valores do mês no
// painel; nomes só na prévia do ofício (como no documento).

/// <summary>A competência do mês. <c>acoesPermitidas</c> do fluxo novo: <c>"fechar"</c> para o Admin enquanto o status permite.</summary>
public sealed record CompetenciaPainelDto(
    Guid Id,
    StatusCompetencia Status,
    IReadOnlyList<string> AcoesPermitidas,
    IReadOnlyList<HistoricoStatusDto> Historico);

public sealed record ColaboradoresPainelDto(int Ativos, int SemCargo);

public sealed record RegistrosPainelDto(int Total, int Devolvidos);

/// <summary><c>importadoEm</c> = a última importação do mês (null sem importação); <c>dias</c> = dias do ponto no mês.</summary>
public sealed record PontoPainelDto(DateTimeOffset? ImportadoEm, int Dias);

/// <summary><c>decididos</c> de <c>total</c> (dias com resultado); <c>glosas</c> = dias que geram glosa.</summary>
public sealed record ConferenciaPainelDto(int Decididos, int Total, int Pendentes, int Glosas);

/// <summary>A última geração da planilha do mês (tudo null sem geração). <c>glosaTotal</c> null nas gerações anteriores a 16/12.</summary>
public sealed record MedicaoPainelDto(DateTimeOffset? GeradaEm, string? GeradaPor, bool? Forcada, decimal? TotalP, decimal? GlosaTotal);

/// <summary><c>pendenciasAbertas</c> = Aberta + Respondida do fluxo novo (com as manuais).</summary>
public sealed record OficioPainelDto(int PendenciasAbertas, DateTimeOffset? MinutaGeradaEm, DateTimeOffset? RelatorioGeradoEm);

public sealed record EtapasPainelDto(
    ColaboradoresPainelDto Colaboradores,
    RegistrosPainelDto Registros,
    PontoPainelDto Ponto,
    ConferenciaPainelDto Conferencia,
    MedicaoPainelDto Medicao,
    OficioPainelDto Oficio);

/// <summary>
/// <c>bloqueios</c>: <c>SEM_PONTO</c>, <c>CONFERENCIA_PENDENTE</c>, <c>MEDICAO_NAO_GERADA</c>. <c>podeFechar</c> = o usuário
/// pode fechar agora sem forçar (Admin, status e nenhum bloqueio); com bloqueio, só o Admin, forçando com motivo.
/// </summary>
public sealed record FechamentoPainelDto(bool PodeFechar, IReadOnlyList<string> Bloqueios);

/// <summary><c>GET /competencias/{id}/painel</c> e <c>GET /painel?mes=</c>. <c>competencia</c> null se o mês ainda não tem.</summary>
public sealed record PainelMesDto(string Mes, CompetenciaPainelDto? Competencia, EtapasPainelDto Etapas, FechamentoPainelDto Fechamento);

// ---- Ofício e relatório ----

/// <summary>Corpo (opcional) do <c>POST .../saidas/oficio</c>: prazo de resposta em dias úteis (padrão 5, de 1 a 60).</summary>
public sealed record GerarOficioRequest(int? PrazoRespostaDias);

public sealed record ColaboradorOficioDto(Guid Id, string Nome, string? Matricula);

public sealed record ItemOficioDto(
    IReadOnlyList<Guid> PendenciaIds,
    RegraId Regra,
    ColaboradorOficioDto? Colaborador,
    IReadOnlyList<DateOnly> Datas,
    string Titulo,
    string Texto);

public sealed record SecaoOficioDto(int Numero, string Titulo, IReadOnlyList<ItemOficioDto> Itens);

/// <summary><c>GET /competencias/{id}/oficio/previa</c>: o mesmo conteúdo da minuta (só as seções com item).</summary>
public sealed record OficioPreviaDto(Guid CompetenciaId, string Mes, int TotalItens, IReadOnlyList<SecaoOficioDto> Secoes);

/// <summary>Corpo do <c>POST /competencias/{id}/fechar</c>. Sem bloqueio, o corpo pode faltar.</summary>
public sealed record FecharCompetenciaRequest(bool? Forcar, string? Motivo);
