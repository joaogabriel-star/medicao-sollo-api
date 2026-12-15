namespace MedicaoSollo.Infrastructure.Importacao.Planilha;

// Saída do LeitorPlanilha. O passo 6 (POST /processar) grava isto como LancamentoPlanilha e converte os avisos em
// ErroImportacaoDto (docs/02 seção 3.6), com o local "Planilha linha N, coluna TÍTULO".

/// <summary>
/// Resultado da leitura da planilha atual da Sollo (docs/01 seção 5.1, D18).
/// <see cref="Erros"/> são de ESTRUTURA e bloqueiam o processamento; <see cref="Avisos"/> são de uma linha só.
/// </summary>
/// <param name="Cabecalho">M4 (<c>comparar-medicao</c>): os títulos normalizados da linha de cabeçalho, com o número da
/// coluna. Só estrutura, nunca conteúdo de linha.</param>
public sealed record ResultadoLeituraPlanilha(
    string? Aba,
    int? LinhaCabecalho,
    IReadOnlyList<LinhaPlanilhaLida> Linhas,
    IReadOnlyList<AvisoPlanilha> Erros,
    IReadOnlyList<AvisoPlanilha> Avisos,
    IReadOnlyList<(int Coluna, string Titulo)>? Cabecalho = null)
{
    public bool Sucesso => Erros.Count == 0;
}

/// <summary>
/// Uma linha de colaborador, com os valores COMO VIERAM (docs/01 seção 10, LancamentoPlanilha).
/// <see cref="Linha"/> é o número da linha no Excel, para a fiscalização achar. Valor ilegível vira null e gera aviso.
/// </summary>
public sealed record LinhaPlanilhaLida(
    int Linha,
    string Nome,
    string? Matricula,
    string? Cargo,
    string? Posto,
    DateOnly? MesReferencia,
    DateOnly? Admissao,
    DateOnly? Demissao,
    decimal? FaltaDias,
    decimal? FaltaHoras,
    decimal? FaltaMinutos,
    decimal? Cobertura,
    bool? OptanteVt,
    decimal? ValorVtDia,
    string? Observacao,
    ValoresCalculadosSollo Calculados);

/// <summary>
/// Colunas que a Sollo calcula na planilha (E, F, K, P, R a W, Y a AD). Não são fonte: o sistema recalcula com C01–C06
/// e compara (R19). Para fórmula, vale o último valor calculado pelo Excel, gravado no arquivo.
/// </summary>
public sealed record ValoresCalculadosSollo(
    decimal? ValorPosto,
    decimal? Remuneracao,
    decimal? DiasFaturados,
    decimal? TotalPosto,
    decimal? ValorVaDia,
    decimal? DiasVa,
    decimal? TotalVa,
    decimal? DescontoVaDias,
    decimal? ValorVtGo,
    decimal? DescontoVtDias,
    decimal? SalarioBruto,
    decimal? DecimoTerceiro,
    decimal? Ferias,
    decimal? AdicionalFgts,
    decimal? GrupoA,
    decimal? TotalProvisionado);

/// <summary>
/// Erro ou aviso da leitura. <see cref="Coluna"/> é o título da coluna. A mensagem cita só linha, coluna e datas,
/// nunca nome, matrícula, observação ou o conteúdo de uma célula.
/// </summary>
public sealed record AvisoPlanilha(string Codigo, int? Linha, string? Coluna, string Mensagem);

/// <summary>Códigos da docs/02 seção 5.</summary>
public static class CodigosAvisoPlanilha
{
    public const string CabecalhoNaoEncontrado = "PLAN_CABECALHO_NAO_ENCONTRADO";
    public const string ColunaAusente = "PLAN_COLUNA_AUSENTE";
    public const string ValorInvalido = "PLAN_VALOR_INVALIDO";
    public const string NomeDuplicado = "PLAN_NOME_DUPLICADO";
    public const string DataForaCompetencia = "PLAN_DATA_FORA_COMPETENCIA";

    // Gerados pelo vínculo (Importacao/Vinculos), não pela leitura.
    public const string NomeSemVinculo = "PLAN_NOME_SEM_VINCULO";
    public const string CargoDesconhecido = "PLAN_CARGO_DESCONHECIDO";

    // Gerados pelo cálculo da medição (etapa 3a, decididos em 07/12).

    /// <summary>A linha confirmada tem cargo, mas o cargo não tem valor vigente no dia 1 do mês. Fica fora do cálculo e da R19 (b).</summary>
    public const string CargoSemValorVigente = "CARGO_SEM_VALOR_VIGENTE";

    /// <summary>Q29: um cargo tem vigência que começa dentro da competência. Um aviso por cargo; vale o valor do dia 1.</summary>
    public const string CargoVigenciaNoMes = "CARGO_VIGENCIA_NO_MES";
}
