using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Api.Dtos;

// docs/04 4-E (M3-b): conferência do ponto com os registros de ausência.

/// <summary>
/// <c>DiaConferenciaDto</c>. <c>colaborador</c> tem a forma <c>{ id, nome, matricula, cargo }</c> do registro de ausência.
/// <c>ponto</c> null = o colaborador não tem o dia no ponto importado (só aparece com registro).
/// </summary>
public sealed record DiaConferenciaDto(
    ColaboradorRegistroDto Colaborador,
    DateOnly Data,
    PontoConferenciaDto? Ponto,
    IReadOnlyList<RegistroConferenciaDto> Registros,
    ResultadoConferencia Resultado,
    GlosaConferenciaDto Glosa,
    DecisaoConferenciaDto? Decisao);

public sealed record PontoConferenciaDto(SituacaoDiaPonto Situacao, TipoTraducaoPonto? OcorrenciaTipo, string? Observacao);

/// <param name="Fracao">1 ou 0.5.</param>
/// <param name="Dispensa">Sem cobertura e com o e-mail de dispensa anexado.</param>
/// <param name="PontoCoberturaPendente">Houve cobertura e o ponto de quem cobriu não foi anexado.</param>
public sealed record RegistroConferenciaDto(
    Guid Id,
    TipoDocumentoAusencia TipoDocumento,
    decimal Fracao,
    StatusRegistroAusencia Status,
    bool Cobertura,
    bool Dispensa,
    bool PontoCoberturaPendente);

public sealed record GlosaConferenciaDto(bool Gera, string? Motivo);

/// <param name="Status"><c>Pendente</c> quando o resultado do dia mudou depois da decisão (a decisão fica guardada).</param>
/// <param name="DecididoPor">Nome de quem decidiu.</param>
public sealed record DecisaoConferenciaDto(
    StatusConferencia Status, string? Anotacao, bool ParaOficio, string? DecididoPor, DateTimeOffset? DecididoEm);

/// <summary>
/// <c>GET /conferencia/resumo</c>. <c>totalDias</c> = dias na conferência (resultado diferente de <c>SemOcorrencia</c>);
/// <c>pendentes + confirmados + devolvidos = totalDias</c>. <c>semPonto</c>: nenhum dia do ponto importado no mês.
/// </summary>
public sealed record ResumoConferenciaDto(
    int TotalDias,
    PorResultadoConferenciaDto PorResultado,
    int Pendentes,
    int Confirmados,
    int Devolvidos,
    int Glosas,
    bool SemPonto);

public sealed record PorResultadoConferenciaDto(
    int FaltaSemRegistro, int Justificada, int RegistroSemOcorrenciaNoPonto, int OcorrenciaSemRegistro);

/// <summary>
/// <c>PUT /conferencia/decisao</c>. <c>data</c> AAAA-MM-DD; <c>status</c> <c>Confirmado</c> ou <c>Devolvido</c> (texto,
/// lido à mão para dar 400 no campo). <c>paraOficio</c> ausente = false.
/// </summary>
public sealed record DecisaoConferenciaRequest(Guid? ColaboradorId, string? Data, string? Status, string? Anotacao, bool? ParaOficio);

/// <summary><c>POST /registros-ausencia/{id}/devolver</c>.</summary>
public sealed record DevolverRegistroRequest(string? Motivo);
