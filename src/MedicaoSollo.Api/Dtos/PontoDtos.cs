using MedicaoSollo.Domain.PontoExcel;

namespace MedicaoSollo.Api.Dtos;

// docs/04 4-D (M3-a): Excel do ponto. Nomes e matrículas vão só na resposta, nunca no log.

/// <param name="Mes">AAAA-MM.</param>
/// <param name="DataCorte">A maior data do mês com alguma batida; null se o arquivo não tem batida.</param>
/// <param name="Colaboradores">Vinculados com pelo menos um dia gravado.</param>
/// <param name="Dias">Dias gravados.</param>
/// <param name="AtualizacaoColaboradores">
/// docs/04 4-H (aditivo): o mesmo resumo do <c>GET /ponto/atualizacao-colaboradores</c>, já com esta importação.
/// </param>
public sealed record ImportacaoPontoResultadoDto(
    Guid ImportacaoId,
    string Mes,
    DateOnly? DataCorte,
    int Colaboradores,
    int Dias,
    IReadOnlyList<NaoVinculadoPontoDto> NaoVinculados,
    IReadOnlyList<LinhaRejeitadaDto> Rejeitadas,
    IReadOnlyList<TextoQuantidadeDto> OcorrenciasNaoReconhecidas,
    AtualizacaoColaboradoresDto AtualizacaoColaboradores);

/// <summary>Alguém do ponto sem cadastro (nome e matrícula como vieram no arquivo), para admitir.</summary>
public sealed record PessoaSemCadastroDto(string? Nome, string? Matricula);

/// <summary>Colaborador ativo no mês que não apareceu no ponto (possível desligamento).</summary>
public sealed record AtivoSemPontoDto(Guid Id, string Nome, string? Matricula);

/// <summary>
/// docs/04 4-H: <c>GET /ponto/atualizacao-colaboradores?mes=</c> e o campo <c>atualizacaoColaboradores</c> do
/// <c>POST /ponto/importar</c>. Nada é aplicado sozinho. Nome e matrícula só aqui, nunca no log.
/// </summary>
public sealed record AtualizacaoColaboradoresDto(IReadOnlyList<PessoaSemCadastroDto> SemCadastro, IReadOnlyList<AtivoSemPontoDto> AtivosSemPonto);

public sealed record NaoVinculadoPontoDto(string? Matricula, string? Nome);

public sealed record TextoQuantidadeDto(string Texto, int Quantidade);

/// <summary>Um item de <c>GET</c> e <c>PUT /ponto/traducoes</c> (resposta).</summary>
public sealed record TraducaoPontoDto(string Texto, TipoTraducaoPonto Tipo);

/// <summary>
/// Um item do corpo do <c>PUT /ponto/traducoes</c> (uma lista simples). Os dois campos são anuláveis só para a
/// validação dizer qual falta: um <c>tipo</c> ausente nunca vira <c>Folga</c> por padrão.
/// </summary>
public sealed record TraducaoPontoEntradaDto(string? Texto, TipoTraducaoPonto? Tipo);

/// <summary>
/// <c>GET /ponto/traducoes?mes=</c>: a tabela inteira e, do mês, os textos da <c>Carga</c> que ela não conhece (com
/// quantos dias cada um tem, os mais frequentes primeiro).
/// </summary>
public sealed record TraducoesPontoDto(IReadOnlyList<TraducaoPontoDto> Traducoes, IReadOnlyList<TextoQuantidadeDto> NaoReconhecidas);

/// <summary>
/// Um item de <c>GET /ponto/importacoes?mes=</c> (histórico; sem arquivo). <c>importadoPor</c> = nome do usuário, como
/// o <c>executadoPor</c> do processamento. As contagens são o retrato da hora da importação.
/// </summary>
public sealed record ImportacaoPontoDto(
    Guid Id,
    string Mes,
    DateOnly? DataCorte,
    string ImportadoPor,
    DateTimeOffset ImportadoEm,
    int Colaboradores,
    int Dias,
    int NaoVinculados,
    int Rejeitadas,
    int NaoReconhecidas);

/// <summary>Uma linha de <c>GET /ponto/resumo?mes=</c>: os contadores do colaborador no mês (<c>Futuro</c> não conta).</summary>
/// <param name="Matricula">A matrícula atual do cadastro.</param>
/// <param name="SaldoMinutos">Soma da coluna <c>Saldo</c> (com sinal; célula vazia conta zero).</param>
public sealed record ResumoPontoColaboradorDto(
    Guid ColaboradorId,
    string Nome,
    string? Matricula,
    int Trabalhados,
    int Folgas,
    int Ocorrencias,
    int SemBatida,
    int BatidasIncompletas,
    int NaoReconhecidas,
    int SaldoMinutos);

/// <summary>
/// Um dia de <c>GET /ponto?mes=&amp;colaboradorId=</c>. Batidas como "HH:mm" ou null. <c>normaisMinutos</c>,
/// <c>saldoMinutos</c> e <c>totalExtraMinutos</c> são números no contrato: célula vazia sai 0. <c>cargaMinutos</c> fica
/// null quando a <c>Carga</c> é texto (<c>cargaTexto</c>) ou vazia. <c>diaSemana</c> é calculado pela data (DOM a SAB).
/// Em C# leva "Excel" no nome para não colidir com o <see cref="DiaPontoDto"/> do cartão em PDF (T06); no JSON não muda nada.
/// <c>batidaEditada</c> (4-D bis, regra 9): alguma hora do dia veio com <c>*</c>. <c>entrada3</c> e <c>saida3</c>
/// (4-D bis, item 12, 15/12): o terceiro par, "HH:mm" ou null, como os outros. <c>ocorrenciaTipo</c> (4-E, M3-b): o tipo
/// da tradução quando a situação é <c>Ocorrencia</c>; senão null.
/// </summary>
public sealed record DiaPontoExcelDto(
    DateOnly Data,
    string DiaSemana,
    string? Jornada,
    string? Origem,
    string? Entrada1,
    string? Saida1,
    string? Entrada2,
    string? Saida2,
    string? Entrada3,
    string? Saida3,
    int? CargaMinutos,
    string? CargaTexto,
    int NormaisMinutos,
    int SaldoMinutos,
    int TotalExtraMinutos,
    string? Observacao,
    SituacaoDiaPonto Situacao,
    bool BatidaEditada,
    TipoTraducaoPonto? OcorrenciaTipo);
