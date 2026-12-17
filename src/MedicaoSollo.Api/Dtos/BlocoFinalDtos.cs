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

// docs/04 4-H: cada etapa ganhou `aviso` (texto pronto do servidor quando há problema; null sem problema), como o front
// supôs em typesBlocoFinal.ts. Aditivo.

public sealed record ColaboradoresPainelDto(int Ativos, int SemCargo, string? Aviso = null);

public sealed record RegistrosPainelDto(int Total, int Devolvidos, string? Aviso = null);

/// <summary><c>importadoEm</c> = a última importação do mês (null sem importação); <c>dias</c> = dias do ponto no mês.</summary>
public sealed record PontoPainelDto(DateTimeOffset? ImportadoEm, int Dias, string? Aviso = null);

/// <summary><c>decididos</c> de <c>total</c> (dias com resultado); <c>glosas</c> = dias que geram glosa.</summary>
public sealed record ConferenciaPainelDto(int Decididos, int Total, int Pendentes, int Glosas, string? Aviso = null);

/// <summary>A última geração da planilha do mês (tudo null sem geração). <c>glosaTotal</c> null nas gerações anteriores a 16/12.</summary>
public sealed record MedicaoPainelDto(
    DateTimeOffset? GeradaEm, string? GeradaPor, bool? Forcada, decimal? TotalP, decimal? GlosaTotal, string? Aviso = null);

/// <summary>
/// <c>pendenciasAbertas</c> = Aberta + Respondida do fluxo novo (com as manuais). <c>minutaGerada</c> (4-H) =
/// <c>minutaGeradaEm != null</c>, o campo que o front lê.
/// </summary>
public sealed record OficioPainelDto(
    int PendenciasAbertas, DateTimeOffset? MinutaGeradaEm, DateTimeOffset? RelatorioGeradoEm, bool MinutaGerada = false, string? Aviso = null);

/// <summary>Um item de distribuição do painel (4-H): o código (motivo, tipo) e a quantidade.</summary>
public sealed record ContagemPainelDto(string Codigo, int Quantidade);

/// <summary>Total de P da última geração da medição do mês; null se o mês não tem geração.</summary>
public sealed record TotalMesPainelDto(string Mes, decimal? TotalP);

/// <summary>
/// docs/04 4-H (aditivo), para os gráficos do Início. <c>glosasPorMotivo</c>: dias da conferência que geram glosa, pelos
/// três motivos (sempre os três, na ordem do relatório). <c>ocorrenciasPontoPorTipo</c>: dias do ponto em
/// <c>Ocorrencia</c> pelo tipo da tradução. <c>registrosPorTipo</c>: registros de ausência não excluídos que cruzam o mês,
/// por tipo de documento. Os dois últimos só com quantidade maior que zero, da maior para a menor.
/// <c>totalPUltimosMeses</c>: os 6 meses até o pedido, do mais antigo ao mais novo.
/// </summary>
public sealed record DistribuicoesPainelDto(
    IReadOnlyList<ContagemPainelDto> GlosasPorMotivo,
    IReadOnlyList<ContagemPainelDto> OcorrenciasPontoPorTipo,
    IReadOnlyList<ContagemPainelDto> RegistrosPorTipo,
    IReadOnlyList<TotalMesPainelDto> TotalPUltimosMeses);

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

/// <summary>
/// <c>GET /competencias/{id}/painel</c> e <c>GET /painel?mes=</c>. <c>competencia</c> null se o mês ainda não tem.
/// docs/04 4-H (aditivo): <c>competenciaId</c>, <c>status</c> e <c>historico</c> também no topo (o front lê dali; null,
/// null e [] sem competência), <c>valoresRestritos</c> (sempre false: o painel é só de A F) e <c>distribuicoes</c>.
/// </summary>
public sealed record PainelMesDto(
    string Mes,
    CompetenciaPainelDto? Competencia,
    EtapasPainelDto Etapas,
    FechamentoPainelDto Fechamento,
    Guid? CompetenciaId,
    StatusCompetencia? Status,
    bool ValoresRestritos,
    IReadOnlyList<HistoricoStatusDto> Historico,
    DistribuicoesPainelDto Distribuicoes);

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
