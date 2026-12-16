namespace MedicaoSollo.Api.Dtos;

// docs/04 4-F (M4), decisões de 15/12 (h): o formato é o que o backend publicou no briefing, com os nomes que o front supôs
// (medicao-sollo-web, src/api/typesMedicaoDoMes.ts): va null sem valor, postos com colaborador e k l m n o p, p null sem
// valor do cargo, aviso DIAS_PENDENTES. Campos a mais (diasNoMes, semPonto, podeGerar, colaboradorId do aviso) não
// quebram o front. Nunca salário nem valor do posto (E) na prévia.

/// <summary>VT GO do mês de um optante.</summary>
public sealed record VtColaboradorDto(Guid ColaboradorId, decimal VtGo);

/// <summary><c>GET /medicao/parametros</c>: VA por dia (null = sem VA) e VT por colaborador.</summary>
public sealed record ParametrosMedicaoDto(decimal? Va, IReadOnlyList<VtColaboradorDto> VtPorColaborador);

/// <summary>Corpo do <c>PUT /medicao/parametros</c>. <c>va</c> null = sem VA; a lista ausente = nenhum VT.</summary>
public sealed record ParametrosMedicaoRequest(decimal? Va, List<VtColaboradorRequest>? VtPorColaborador);

public sealed record VtColaboradorRequest(Guid? ColaboradorId, decimal? VtGo);

/// <summary>O colaborador do posto: cargo pelo nome; matrícula e cargo podem faltar no cadastro.</summary>
public sealed record ColaboradorPostoDto(Guid Id, string Nome, string? Matricula, string? Cargo);

/// <summary>Um posto da prévia (uma linha por colaborador). <c>p</c> = total do posto, null com o cargo sem valor.</summary>
public sealed record PostoPreviaDto(
    ColaboradorPostoDto Colaborador,
    decimal K,
    decimal L,
    decimal M,
    decimal N,
    decimal O,
    decimal? P);

/// <summary>
/// Somas por coluna. <c>p</c> null quando nenhum posto tem valor. <c>glosaTotal</c> (docs/04 4-G, campo novo no fim) =
/// Σ (L − O) × E / D dos postos com valor, em R$ (cada posto a 2 casas); null quando nenhum posto tem valor.
/// </summary>
public sealed record TotaisPreviaDto(decimal K, decimal L, decimal M, decimal N, decimal O, decimal? P, decimal? GlosaTotal = null);

/// <summary>Aviso com código fixo; a mensagem nunca traz nome, CPF ou matrícula. <c>colaboradorId</c> null = do mês.</summary>
public sealed record AvisoMedicaoDto(string Codigo, string Mensagem, Guid? ColaboradorId);

/// <summary>
/// <c>GET /medicao/previa</c>. <c>pendentes</c> = dias da conferência sem decisão; <c>podeGerar</c> = há ponto e nenhum
/// pendente (senão só o Admin gera, forçando com motivo).
/// </summary>
public sealed record MedicaoPreviaDto(
    string Mes,
    int Pendentes,
    IReadOnlyList<AvisoMedicaoDto> Avisos,
    IReadOnlyList<PostoPreviaDto> Postos,
    TotaisPreviaDto Totais,
    int DiasNoMes,
    bool SemPonto,
    bool PodeGerar);
