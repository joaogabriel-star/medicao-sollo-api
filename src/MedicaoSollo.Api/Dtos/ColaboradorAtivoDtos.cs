namespace MedicaoSollo.Api.Dtos;

// D35 (docs/04 seção 4, M1): colaboradores ativos. O nome em C# é ColaboradorAtivoDto porque o ColaboradorDto do
// docs/02 (seção 3.3) continua existindo nas rotas antigas; no JSON, os campos são os do ColaboradorDto do docs/04.

/// <param name="Matricula">A atual (a primeira do histórico); null se não houver.</param>
/// <param name="Desligamento">A data de demissão do cadastro.</param>
/// <param name="Ativo">Sem desligamento ou com desligamento de hoje em diante (horário de Brasília).</param>
public sealed record ColaboradorAtivoDto(
    Guid Id,
    string Nome,
    string CpfMascarado,
    string? Matricula,
    CargoResumoDto? Cargo,
    DateOnly? Admissao,
    DateOnly? Desligamento,
    bool Ativo);

/// <summary>
/// POST /colaboradores/importar-planilha (docs/04 seção 4). <c>Atualizados</c> = colaboradores com pelo menos um campo
/// alterado. <c>SemCpf</c> = linhas sem ninguém no cadastro (a preposta cadastra com o CPF pelo POST /colaboradores).
/// </summary>
public sealed record ImportacaoColaboradoresDto(
    int Atualizados,
    IReadOnlyList<LinhaSemCpfDto> SemCpf,
    IReadOnlyList<ColaboradorAtivoDto> AusentesDaPlanilha);

/// <param name="Linha">Número da linha no Excel.</param>
/// <param name="Cargo">O texto do cargo como veio na planilha.</param>
public sealed record LinhaSemCpfDto(int Linha, string NomeNaPlanilha, string? Matricula, string? Cargo);

/// <summary>
/// POST /colaboradores/importar-ativos (docs/04 4-B). As rejeitadas só com linha e código (sem nome nem CPF); os
/// ausentes com id, nome do cadastro (ajustes de 14/12) e matrícula. Nunca CPF. Nomes nunca vão para o log.
/// </summary>
public sealed record ImportacaoAtivosDto(
    int Criados,
    int Atualizados,
    int SemMudanca,
    IReadOnlyList<LinhaRejeitadaDto> Rejeitadas,
    IReadOnlyList<AusenteDaPlanilhaDto> AusentesDaPlanilha);

/// <param name="Motivo">Código: CPF_INVALIDO, CARGO_DESCONHECIDO, LINHA_REPETIDA, ADMISSAO_INVALIDA ou NOME_INVALIDO.</param>
public sealed record LinhaRejeitadaDto(int Linha, string Motivo);

public sealed record AusenteDaPlanilhaDto(Guid Id, string Nome, string? Matricula);

/// <summary>
/// Item de GET /cargos (docs/04 4-B: o <c>CargoDto</c> da M2). Os valores são a tabela do contrato e só vêm preenchidos
/// para Admin e Fiscalização; para os outros papéis, sempre null. Null para o Admin = ainda não informado.
/// </summary>
public sealed record CargoValoresDto(Guid Id, string Nome, decimal? ValorPosto, decimal? Remuneracao);

/// <summary>PUT /cargos/{id}/valores (só Admin). Anuláveis para o 400 dizer qual falta.</summary>
public sealed record ValoresCargoRequest(decimal? ValorPosto, decimal? Remuneracao);

/// <summary>POST /colaboradores (admissão à mão). Campos anuláveis para o 400 dizer qual falta.</summary>
public sealed record AdmitirColaboradorRequest(string? Nome, string? Cpf, string? Matricula, Guid? CargoId, DateOnly? Admissao);

/// <summary>
/// PUT /colaboradores/{id}: substitui nome, cargo, admissão e desligamento pelo que vier (<c>desligamento: null</c>
/// reativa; <c>cargoId</c> e <c>admissao</c> nulos ficam nulos). A matrícula informada vira a atual; vazia ou nula
/// mantém as que existem. O CPF não muda por aqui.
/// </summary>
public sealed record AtualizarColaboradorRequest(
    string? Nome, string? Matricula, Guid? CargoId, DateOnly? Admissao, DateOnly? Desligamento);
