using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/04 4-H (16/12): alertas para a preposta (GET /alertas?mes=). Só o necessário para ela achar e corrigir o item:
// o colaborador (id e nome), as datas, o tipo e, no devolvido, o motivo da fiscalização. Nunca CPF nem matrícula.

public sealed record ColaboradorAlertaDto(Guid Id, string Nome);

/// <summary>Registro devolvido pela fiscalização, com o motivo que ela escreveu.</summary>
public sealed record RegistroDevolvidoAlertaDto(
    Guid RegistroId, ColaboradorAlertaDto Colaborador, DateOnly DataInicio, DateOnly DataFim, TipoDocumentoAusencia TipoDocumento, string? Motivo);

/// <summary>Registro sem nenhum documento anexado (o e-mail de dispensa e o ponto de quem cobriu não contam).</summary>
public sealed record RegistroSemDocumentoAlertaDto(
    Guid RegistroId, ColaboradorAlertaDto Colaborador, DateOnly DataInicio, DateOnly DataFim, TipoDocumentoAusencia TipoDocumento);

/// <summary>Pendência aberta da seção 2 do ofício (documentação). <c>titulo</c> é o texto padrão do servidor, sem nome.</summary>
public sealed record PendenciaAlertaDto(Guid Id, RegraId Regra, ColaboradorAlertaDto? Colaborador, IReadOnlyList<DateOnly> Datas, string Titulo);

public sealed record DevolvidosAlertaDto(int Total, IReadOnlyList<RegistroDevolvidoAlertaDto> Itens);

public sealed record PendenciasAlertaDto(int Total, IReadOnlyList<PendenciaAlertaDto> Itens);

public sealed record SemDocumentoAlertaDto(int Total, IReadOnlyList<RegistroSemDocumentoAlertaDto> Itens);

/// <summary>
/// <c>GET /alertas?mes=</c> (todos os papéis). <c>total</c> = soma dos três grupos. <c>devolvidos</c>: registros
/// <c>Devolvido</c> que cruzam o mês. <c>pendenciasSecao2</c>: pendências <c>Aberta</c> da seção 2 do fluxo novo na
/// competência do mês. <c>semDocumento</c>: a regra do <c>GET /registros-ausencia?semDocumento=true&amp;mes=</c> (cruza o
/// mês, <c>Registrado</c> ou <c>Confirmado</c>).
/// </summary>
public sealed record AlertasDto(
    string Mes,
    int Total,
    DevolvidosAlertaDto Devolvidos,
    PendenciasAlertaDto PendenciasSecao2,
    SemDocumentoAlertaDto SemDocumento);
