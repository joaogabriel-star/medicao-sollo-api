using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Api.Dtos;

// docs/04 4-H (16/12): conferência do ponto por colaborador (GET /conferencia/colaboradores). Nomes e matrículas só na
// resposta, nunca no log.

/// <summary>
/// Um dia da faixa. <c>situacao</c> null = sem o dia no ponto (só registro de ausência). <c>resultado</c>
/// <c>SemOcorrencia</c> = o dia não está na conferência (aí <c>decisao</c> é null); na conferência, <c>decisao</c> é
/// <c>Pendente</c>, <c>Confirmado</c> ou <c>Devolvido</c>. <c>ocorrenciaTipo</c> e <c>cobertura</c> (aditivos, para as
/// cores da faixa): o tipo da tradução do ponto quando a situação é <c>Ocorrencia</c>; algum registro do dia com cobertura.
/// </summary>
public sealed record DiaFaixaConferenciaDto(
    DateOnly Data,
    SituacaoDiaPonto? Situacao,
    ResultadoConferencia Resultado,
    StatusConferencia? Decisao,
    TipoTraducaoPonto? OcorrenciaTipo,
    bool Cobertura);

/// <summary>
/// <c>trabalhados</c> = dias <c>Trabalhado</c> do ponto; <c>faltas</c> = <c>FaltaSemRegistro</c>; <c>justificados</c> =
/// <c>Justificada</c>; <c>glosas</c> = dias que geram glosa; <c>pendentes</c> = dias sem decisão; <c>devolvidos</c>
/// (aditivo) = dias devolvidos.
/// </summary>
public sealed record ContagensConferenciaColaboradorDto(int Trabalhados, int Faltas, int Justificados, int Glosas, int Pendentes, int Devolvidos);

/// <summary>Um item de <c>GET /conferencia/colaboradores</c>. <c>saldoMinutos</c> = soma da coluna Saldo do ponto no mês.</summary>
public sealed record ConferenciaColaboradorDto(
    ColaboradorRegistroDto Colaborador,
    ContagensConferenciaColaboradorDto Contagens,
    int SaldoMinutos,
    IReadOnlyList<DiaFaixaConferenciaDto> Dias);
