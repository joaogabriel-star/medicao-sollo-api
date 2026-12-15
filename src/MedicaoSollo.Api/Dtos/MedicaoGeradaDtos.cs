namespace MedicaoSollo.Api.Dtos;

// docs/04 4-F (M4): planilha de medição gerada. Os parâmetros seguem o contrato ({ va, vtPorColaborador }); a prévia é
// PROPOSTA do backend (a 4-F só diz "por posto: K L M N O P e totais; pendentes, avisos[]") e precisa ser confirmada
// pela coordenação antes do front.

/// <summary>VT GO do mês de um optante.</summary>
public sealed record VtColaboradorDto(Guid ColaboradorId, decimal VtGo);

/// <summary><c>GET /medicao/parametros</c>: VA por dia (0 = vazio) e VT por colaborador.</summary>
public sealed record ParametrosMedicaoDto(decimal Va, IReadOnlyList<VtColaboradorDto> VtPorColaborador);

/// <summary>Corpo do <c>PUT /medicao/parametros</c> (campos anuláveis para o 400 dizer qual faltou).</summary>
public sealed record ParametrosMedicaoRequest(decimal? Va, List<VtColaboradorRequest>? VtPorColaborador);

public sealed record VtColaboradorRequest(Guid? ColaboradorId, decimal? VtGo);

/// <summary>
/// Uma linha da prévia (um posto). Dias: K, L, M, N, O; <c>p</c> = total do posto (null quando o cargo não tem valor).
/// Só valores do cargo; nunca salário individual.
/// </summary>
public sealed record LinhaMedicaoPreviaDto(
    Guid ColaboradorId,
    string Nome,
    string? Matricula,
    string? Cargo,
    DateOnly? Admissao,
    DateOnly? Demissao,
    decimal? ValorPosto,
    decimal K,
    decimal L,
    decimal M,
    decimal N,
    decimal O,
    decimal? P,
    decimal? VaDia,
    decimal? VaDias,
    decimal? VaTotal,
    decimal? VtGo);

/// <summary>Totais do mês. <c>glosa</c> = Σ valor do posto + Σ VT − Σ total do posto (só linhas com valor).</summary>
public sealed record TotaisMedicaoGeradaDto(
    int Postos,
    decimal ValorCheio,
    decimal TotalPostos,
    decimal Glosa,
    decimal FaltaDias,
    decimal CoberturaDias,
    decimal TotalVa,
    decimal TotalVt);

/// <summary>Aviso com código fixo; a mensagem nunca traz nome, CPF ou matrícula.</summary>
public sealed record AvisoMedicaoDto(string Codigo, Guid? ColaboradorId, string Mensagem);

/// <summary>
/// <c>GET /medicao/previa</c>. <c>pendentes</c> = dias da conferência sem decisão; <c>podeGerar</c> = há ponto e nenhum
/// pendente (senão só o Admin gera, forçando).
/// </summary>
public sealed record MedicaoPreviaDto(
    string Mes,
    int DiasNoMes,
    bool SemPonto,
    int Pendentes,
    bool PodeGerar,
    IReadOnlyList<LinhaMedicaoPreviaDto> Linhas,
    TotaisMedicaoGeradaDto Totais,
    IReadOnlyList<AvisoMedicaoDto> Avisos);
