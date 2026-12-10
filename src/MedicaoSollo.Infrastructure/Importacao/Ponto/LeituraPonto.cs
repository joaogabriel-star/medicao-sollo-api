using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

// Saída da camada 2 (InterpretadorPonto). O passo 6 (POST /processar) transforma isto em CartaoPonto/DiaPonto
// e em avisos ErroImportacaoDto (docs/02 seção 3.6).

public sealed record ResultadoLeituraPonto(
    int TotalPaginas,
    IReadOnlyList<CartaoLido> Cartoes,
    IReadOnlyList<PaginaNaoCartao> PaginasNaoCartao,
    IReadOnlyList<AvisoPonto> Avisos)
{
    public int DiasLidos => Cartoes.Sum(c => c.Dias.Count);
    public int CartoesSemAssinatura => Cartoes.Count(c => !c.Assinado);
}

/// <summary>Cartão de ponto como lido (docs/01 seção 5.2). Textos do cabeçalho exatamente como no PDF.</summary>
public sealed record CartaoLido(
    int Pagina,
    LayoutCartao Layout,
    string? Nome,
    string? Matricula,
    string? Cargo,
    string? Cpf,
    DateOnly? Admissao,
    string? Lotacao,
    string? Jornada,
    DateOnly? PeriodoInicio,
    DateOnly? PeriodoFim,
    bool Assinado,
    RodapeLido Rodape,
    IReadOnlyList<DiaLido> Dias);

/// <summary>Rodapé. "FALTAS : n ( I = n / J = n )": I = injustificadas, J = justificadas.</summary>
public sealed record RodapeLido(
    int? DiasTrabalhados,
    int? SaldoMesMinutos,
    int? Faltas,
    int? FaltasInjustificadas,
    int? FaltasJustificadas);

public sealed record BatidaLida(TimeOnly Hora, bool Ajustada);

/// <summary>
/// Um dia da grade. <see cref="Linha"/> é a posição na grade (1 = primeiro dia), usada nas mensagens.
/// A observação é guardada bruta e separada em motivo, cobertura ("COB.:" no titular, "SUB.:" no ferista) e nome.
/// </summary>
public sealed record DiaLido(
    int Linha,
    DateOnly Data,
    string DiaSemana,
    string? Posto,
    int? CargaMinutos,
    IReadOnlyList<BatidaLida> Batidas,
    int? SaldoNegativoMinutos,
    int? SaldoPositivoMinutos,
    int? HoraExtraMinutos,
    int? BancoHorasMinutos,
    int? BancoSaldoMinutos,
    string? ObservacaoBruta,
    string? Motivo,
    TipoCoberturaPonto? CoberturaTipo,
    string? CoberturaNome,
    TipoDiaPonto TipoDia,
    TipoOcorrencia? TipoOcorrencia);

/// <summary>
/// Página que não é cartão (atestados e outros documentos). <see cref="TextoLimpo"/> serve só para sugerir o dono
/// (seção 3.5-A) e <see cref="Datas"/> só para desempatar o vínculo com a ausência (etapa 3a, passo 2), em memória:
/// nunca vão para banco, log ou mensagem. <see cref="DatasCompletas"/> (3c-B): as datas dd/mm/aaaa do texto; as do mês
/// da competência viram <c>PaginaAnexa.DatasLidas</c> (só datas, sem texto).
/// </summary>
public sealed record PaginaNaoCartao(
    int Pagina, bool TemTexto, IReadOnlyList<string> Cpfs, string TextoLimpo, IReadOnlyList<DiaMes>? Datas = null,
    IReadOnlyList<DateOnly>? DatasCompletas = null, DeteccaoPagina? Deteccao = null)
{
    public IReadOnlyList<DiaMes> DatasNaPagina => Datas ?? [];

    public IReadOnlyList<DateOnly> DatasCompletasNaPagina => DatasCompletas ?? [];

    /// <summary>3c-C, B3: título (do catálogo) e tipo detectados.</summary>
    public DeteccaoPagina DeteccaoNaPagina => Deteccao ?? DeteccaoPagina.Nenhuma;
}

/// <summary>Data "dd/mm" escrita numa página anexa (sem ano: o atestado pode trazer só dia e mês).</summary>
public readonly record struct DiaMes(int Dia, int Mes)
{
    public static DiaMes De(DateOnly data) => new(data.Day, data.Month);
}

/// <summary>Aviso da leitura. A mensagem cita só página, linha e data, nunca nome, CPF ou texto do PDF.</summary>
public sealed record AvisoPonto(string Codigo, int? Pagina, int? Linha, string Mensagem);

/// <summary>Códigos da docs/02 seção 5.</summary>
public static class CodigosAvisoPonto
{
    public const string NaoPdfTexto = "PONTO_NAO_PDF_TEXTO";
    public const string CartaoIlegivel = "PONTO_CARTAO_ILEGIVEL";
    public const string SemAssinatura = "PONTO_SEM_ASSINATURA";

    /// <summary>Gerado pelo vínculo das páginas anexas (Importacao/Vinculos), não pela leitura.</summary>
    public const string PaginaSemDono = "PONTO_PAGINA_SEM_DONO";

    /// <summary>
    /// Cartão de colaborador que não está nem confirmado nem sugerido em nenhuma linha da planilha (regra de 04/12).
    /// Gerado pelo processamento. Vira R14 na etapa 3.
    /// </summary>
    public const string CpfSemPosto = "PONTO_CPF_SEM_POSTO";

    /// <summary>Corte de período: o cartão não é do mês da competência. Bloqueia (docs/02 seção 5).</summary>
    public const string PeriodoDivergente = "PONTO_PERIODO_DIVERGENTE";

    /// <summary>
    /// Colaborador novo criado sem admissão, porque o cartão não a trouxe legível (D2 de 04/12). Não bloqueia.
    /// Código definido pela coordenação na seção 5 do docs/02 (aviso, sem nome nem CPF na mensagem).
    /// </summary>
    public const string AdmissaoAusente = "PONTO_ADMISSAO_AUSENTE";

    /// <summary>Motivo de observação fora da lista conhecida. Não bloqueia (aprovado pela coordenação em 03/12, seção 5).</summary>
    public const string OcorrenciaDesconhecida = "PONTO_OCORRENCIA_DESCONHECIDA";
}
