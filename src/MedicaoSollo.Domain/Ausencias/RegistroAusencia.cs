using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Ausencias;

/// <summary>docs/04 (M1): tipo do documento que justifica a ausência.</summary>
public enum TipoDocumentoAusencia
{
    AtestadoMedico,
    Comparecimento,
    Acompanhamento,
    Declaracao,
    Outro,
}

/// <summary>docs/04 (M1). Nasce <see cref="Registrado"/>; a fiscalização confirma ou devolve (4-E, M3-b).</summary>
public enum StatusRegistroAusencia
{
    Registrado,
    Confirmado,
    Devolvido,
}

/// <summary>
/// Códigos do <c>acoesPermitidas</c> do <c>RegistroAusenciaDto</c>. <c>Confirmar</c> e <c>Devolver</c>: 4-E, decisão (g)
/// de 15/12 (M3-b), para quem confere (Admin e Fiscalização).
/// </summary>
public enum AcaoRegistroAusencia
{
    Editar,
    Excluir,
    Confirmar,
    Devolver,
}

/// <summary>
/// D35 (docs/04 seção 4, M1): ausência registrada pela preposta (RH) ou pelo admin, com os documentos. É uma entidade
/// própria, separada da <c>Ocorrencia</c> do ponto (decisão da coordenação, item 1 do plano). Os arquivos são
/// <c>ArquivoImportado</c> com <c>RegistroAusenciaId</c> (sem competência); o e-mail de dispensa é o arquivo do registro
/// com <c>TipoAnexo.EmailDispensa</c>. Exclusão lógica: o registro some das listas, mas fica para a auditoria.
/// </summary>
public sealed class RegistroAusencia : EntidadeBase
{
    private RegistroAusencia()
    {
        // Usado pelo EF Core.
    }

    public RegistroAusencia(Guid contratoId, Guid colaboradorId, DadosRegistroAusencia dados, Guid registradoPorId, DateTimeOffset registradoEm)
    {
        ContratoId = contratoId;
        ColaboradorId = colaboradorId;
        Aplicar(dados);
        Status = StatusRegistroAusencia.Registrado;
        RegistradoPorId = registradoPorId;
        RegistradoEm = registradoEm;
    }

    public Guid ContratoId { get; private set; }
    public Guid ColaboradorId { get; private set; }
    public DateOnly DataInicio { get; private set; }
    public DateOnly DataFim { get; private set; }

    /// <summary>1 (dia inteiro) ou 0,5 (meio período, só com um dia).</summary>
    public decimal Fracao { get; private set; }

    public TipoDocumentoAusencia TipoDocumento { get; private set; }
    public bool HouveCobertura { get; private set; }
    public Guid? SubstitutoId { get; private set; }

    /// <summary>
    /// docs/04 4-C (14/12): quem cobriu e NÃO é colaborador da lista (aba "COBERTURAS"). Exclusivo com
    /// <see cref="SubstitutoId"/>. Dado pessoal: nunca vai para log.
    /// </summary>
    public string? SubstitutoNome { get; private set; }

    /// <summary>Opcional; só existe com <see cref="SubstitutoNome"/>.</summary>
    public string? SubstitutoFuncao { get; private set; }

    public string? Observacao { get; private set; }
    public StatusRegistroAusencia Status { get; private set; }

    public Guid RegistradoPorId { get; private set; }
    public DateTimeOffset RegistradoEm { get; private set; }
    public Guid? AtualizadoPorId { get; private set; }
    public DateTimeOffset? AtualizadoEm { get; private set; }

    public bool Excluido { get; private set; }
    public DateTimeOffset? ExcluidoEm { get; private set; }
    public Guid? ExcluidoPorId { get; private set; }

    /// <summary>4-E (M3-b): quem confirmou ou devolveu por último, e quando.</summary>
    public Guid? ConferidoPorId { get; private set; }

    public DateTimeOffset? ConferidoEm { get; private set; }

    /// <summary>
    /// 4-E: o motivo da última devolução (texto livre, até <see cref="RegrasRegistroAusencia.TamanhoMaximoMotivoDevolucao"/>;
    /// nunca vai para log). Fica guardado depois da correção.
    /// </summary>
    public string? MotivoDevolucao { get; private set; }

    /// <summary>
    /// PUT: só com status Registrado ou Devolvido (quem chama confere e responde 409). 4-E: a correção de um registro
    /// devolvido o volta a Registrado.
    /// </summary>
    public void Atualizar(DadosRegistroAusencia dados, Guid usuarioId, DateTimeOffset em)
    {
        if (!RegrasRegistroAusencia.PodeEditar(Status))
        {
            throw new ExcecaoDominio($"Registro em {Status} não pode ser editado.");
        }

        Aplicar(dados);
        Status = StatusRegistroAusencia.Registrado;
        AtualizadoPorId = usuarioId;
        AtualizadoEm = em;
    }

    /// <summary>4-E: Registrado ou Devolvido → Confirmado (quem chama confere e responde 409).</summary>
    public void Confirmar(Guid usuarioId, DateTimeOffset em)
    {
        if (!RegrasRegistroAusencia.PodeConfirmar(Status))
        {
            throw new ExcecaoDominio($"Registro em {Status} não pode ser confirmado.");
        }

        Status = StatusRegistroAusencia.Confirmado;
        ConferidoPorId = usuarioId;
        ConferidoEm = em;
    }

    /// <summary>4-E: Registrado → Devolvido, com o motivo (quem chama confere e responde 409 ou 400).</summary>
    public void Devolver(string motivo, Guid usuarioId, DateTimeOffset em)
    {
        if (!RegrasRegistroAusencia.PodeDevolver(Status))
        {
            throw new ExcecaoDominio($"Registro em {Status} não pode ser devolvido.");
        }

        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length > RegrasRegistroAusencia.TamanhoMaximoMotivoDevolucao)
        {
            throw new ExcecaoDominio("Motivo da devolução inválido.");
        }

        Status = StatusRegistroAusencia.Devolvido;
        MotivoDevolucao = motivo.Trim();
        ConferidoPorId = usuarioId;
        ConferidoEm = em;
    }

    /// <summary>DELETE: só com status Registrado (quem chama confere e responde 409).</summary>
    public void Excluir(Guid usuarioId, DateTimeOffset em)
    {
        if (!RegrasRegistroAusencia.PodeExcluir(Status))
        {
            throw new ExcecaoDominio($"Registro em {Status} não pode ser excluído.");
        }

        Excluido = true;
        ExcluidoPorId = usuarioId;
        ExcluidoEm = em;
    }

    private void Aplicar(DadosRegistroAusencia dados)
    {
        if (RegrasRegistroAusencia.Validar(dados, ColaboradorId).Count > 0)
        {
            throw new ExcecaoDominio("Dados do registro de ausência inválidos.");
        }

        DataInicio = dados.DataInicio;
        DataFim = dados.DataFim;
        Fracao = dados.Fracao;
        TipoDocumento = dados.TipoDocumento;
        HouveCobertura = dados.HouveCobertura;
        SubstitutoId = dados.HouveCobertura ? dados.SubstitutoId : null;
        var externo = dados.HouveCobertura && SubstitutoId is null;
        SubstitutoNome = externo ? Limpo(dados.SubstitutoNome) : null;
        SubstitutoFuncao = externo ? Limpo(dados.SubstitutoFuncao) : null;
        Observacao = Limpo(dados.Observacao);
    }

    private static string? Limpo(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}

/// <summary>
/// O que o POST e o PUT informam (o colaborador não muda no PUT). <see cref="SubstitutoNome"/> e
/// <see cref="SubstitutoFuncao"/> (docs/04 4-C) têm padrão null: quem não os informa continua como antes.
/// </summary>
public sealed record DadosRegistroAusencia(
    DateOnly DataInicio,
    DateOnly DataFim,
    decimal Fracao,
    TipoDocumentoAusencia TipoDocumento,
    bool HouveCobertura,
    Guid? SubstitutoId,
    string? Observacao,
    string? SubstitutoNome = null,
    string? SubstitutoFuncao = null);

/// <summary>Regras puras do registro de ausência (docs/04 seção 4).</summary>
public static class RegrasRegistroAusencia
{
    /// <summary>Limite da observação (docs/04 seção 4, 11/12).</summary>
    public const int TamanhoObservacao = 1000;

    /// <summary>
    /// Tamanho da coluna no banco (migration AdicionaRegistroAusencia). Fica maior que <see cref="TamanhoObservacao"/>
    /// de propósito: baixar o limite da validação não pede migration.
    /// </summary>
    public const int TamanhoColunaObservacao = 2000;

    /// <summary>Limites do docs/04 4-C (14/12).</summary>
    public const int TamanhoSubstitutoNome = 120;

    public const int TamanhoSubstitutoFuncao = 80;

    /// <summary>Colunas maiores que a validação, como na observação: baixar o limite não pede migration.</summary>
    public const int TamanhoColunaSubstitutoNome = 200;

    public const int TamanhoColunaSubstitutoFuncao = 120;

    /// <summary>4-E (M3-b): limite do motivo da devolução (a coluna tem o dobro, como na observação).</summary>
    public const int TamanhoMaximoMotivoDevolucao = 1000;

    public const int TamanhoColunaMotivoDevolucao = 2000;

    /// <summary>4-E: confirmar vale a partir de Registrado ou Devolvido.</summary>
    public static bool PodeConfirmar(StatusRegistroAusencia status) =>
        status is StatusRegistroAusencia.Registrado or StatusRegistroAusencia.Devolvido;

    /// <summary>4-E: devolver só a partir de Registrado.</summary>
    public static bool PodeDevolver(StatusRegistroAusencia status) => status == StatusRegistroAusencia.Registrado;

    /// <summary>
    /// Os 400 do contrato, na ordem: datas invertidas, fração inválida, meio período com mais de um dia, cobertura sem
    /// substituto (nem <c>substitutoId</c> nem <c>substitutoNome</c>), os dois juntos, substituto = titular, tamanhos do
    /// nome e da função, função sem nome; e observação longa demais. Mensagens sem nome nem CPF.
    /// </summary>
    public static List<(string Campo, string Mensagem)> Validar(DadosRegistroAusencia dados, Guid colaboradorId)
    {
        var erros = new List<(string, string)>();
        if (dados.DataFim < dados.DataInicio)
        {
            erros.Add(("dataFim", "A data final não pode ser anterior à inicial."));
        }

        if (dados.Fracao is not (1m or 0.5m))
        {
            erros.Add(("fracao", "Use 1 (dia inteiro) ou 0.5 (meio período)."));
        }
        else if (dados.Fracao == 0.5m && dados.DataFim != dados.DataInicio)
        {
            erros.Add(("fracao", "Meio período vale para um dia só: a data final precisa ser igual à inicial."));
        }

        var temNome = !string.IsNullOrWhiteSpace(dados.SubstitutoNome);
        var temFuncao = !string.IsNullOrWhiteSpace(dados.SubstitutoFuncao);
        if (dados.HouveCobertura && dados.SubstitutoId is null && !temNome)
        {
            erros.Add(("substitutoId", "Informe quem cobriu: um colaborador (substitutoId) ou o nome de quem não está na lista (substitutoNome)."));
        }
        else if (dados.SubstitutoId is not null && temNome)
        {
            erros.Add(("substitutoNome", "Informe só um: substitutoId (colaborador da lista) ou substitutoNome (quem não está na lista)."));
        }
        else if (dados.HouveCobertura && dados.SubstitutoId == colaboradorId)
        {
            erros.Add(("substitutoId", "O substituto não pode ser o próprio colaborador ausente."));
        }

        if (temNome && dados.SubstitutoNome!.Trim().Length > TamanhoSubstitutoNome)
        {
            erros.Add(("substitutoNome", $"Use até {TamanhoSubstitutoNome} caracteres no nome de quem cobriu."));
        }

        if (temFuncao && !temNome)
        {
            erros.Add(("substitutoFuncao", "A função só vale com substitutoNome."));
        }
        else if (temFuncao && dados.SubstitutoFuncao!.Trim().Length > TamanhoSubstitutoFuncao)
        {
            erros.Add(("substitutoFuncao", $"Use até {TamanhoSubstitutoFuncao} caracteres na função."));
        }

        if (dados.Observacao is { } observacao && observacao.Trim().Length > TamanhoObservacao)
        {
            erros.Add(("observacao", $"Use até {TamanhoObservacao} caracteres na observação."));
        }

        return erros;
    }

    /// <summary>Os períodos têm pelo menos um dia em comum (os dois extremos contam).</summary>
    public static bool Sobrepoe(DateOnly inicioA, DateOnly fimA, DateOnly inicioB, DateOnly fimB) =>
        inicioA <= fimB && inicioB <= fimA;

    /// <summary>Período já registrado do mesmo colaborador, para a conferência de <see cref="Excede"/>.</summary>
    public sealed record PeriodoRegistrado(Guid Id, DateOnly Inicio, DateOnly Fim, decimal Fracao);

    /// <summary>
    /// Coordenação 11/12 (item 15): o registro novo só conflita se, em algum dia, a soma das frações (ele mais os já
    /// registrados que cobrem o dia) passar de 1. Dois meios períodos no mesmo dia somam 1 e são permitidos; o terceiro,
    /// ou um dia inteiro sobre um meio período, passa de 1. Devolve o primeiro registro (por data de início) que cobre o
    /// primeiro dia que passou, ou null.
    /// </summary>
    public static PeriodoRegistrado? Excede(DateOnly inicio, DateOnly fim, decimal fracao, IEnumerable<PeriodoRegistrado> existentes)
    {
        var candidatos = existentes.Where(e => Sobrepoe(inicio, fim, e.Inicio, e.Fim))
            .OrderBy(e => e.Inicio).ThenBy(e => e.Id)
            .ToList();
        for (var dia = inicio; dia <= fim && candidatos.Count > 0; dia = dia.AddDays(1))
        {
            var doDia = candidatos.Where(e => e.Inicio <= dia && dia <= e.Fim).ToList();
            if (doDia.Count > 0 && fracao + doDia.Sum(e => e.Fracao) > 1m)
            {
                return doDia[0];
            }
        }

        return null;
    }

    public static bool PodeEditar(StatusRegistroAusencia status) =>
        status is StatusRegistroAusencia.Registrado or StatusRegistroAusencia.Devolvido;

    public static bool PodeExcluir(StatusRegistroAusencia status) => status == StatusRegistroAusencia.Registrado;

    /// <summary>
    /// <c>acoesPermitidas</c>, por status e papel: quem registra (Admin e Preposta) edita e exclui; quem confere (Admin e
    /// Fiscalização, 4-E) confirma e devolve. Os dois flags vêm do papel (o domínio não conhece o usuário logado). Ordem:
    /// Editar, Excluir, Confirmar, Devolver.
    /// </summary>
    public static IReadOnlyList<AcaoRegistroAusencia> AcoesPermitidas(StatusRegistroAusencia status, bool podeRegistrar, bool podeConferir = false)
    {
        var acoes = new List<AcaoRegistroAusencia>();
        if (podeRegistrar && PodeEditar(status))
        {
            acoes.Add(AcaoRegistroAusencia.Editar);
        }

        if (podeRegistrar && PodeExcluir(status))
        {
            acoes.Add(AcaoRegistroAusencia.Excluir);
        }

        if (podeConferir && PodeConfirmar(status))
        {
            acoes.Add(AcaoRegistroAusencia.Confirmar);
        }

        if (podeConferir && PodeDevolver(status))
        {
            acoes.Add(AcaoRegistroAusencia.Devolver);
        }

        return acoes;
    }

    /// <summary>
    /// Tipo de anexo gravado nos documentos do registro (o <c>ArquivoImportado</c> já usa <c>TipoAnexo</c>). O e-mail de
    /// dispensa é sempre <c>EmailDispensa</c>, que nenhum tipo de documento usa: é assim que os dois se distinguem.
    /// </summary>
    public static TipoAnexo TipoAnexoDoDocumento(TipoDocumentoAusencia tipo) => tipo switch
    {
        TipoDocumentoAusencia.AtestadoMedico => TipoAnexo.AtestadoMedico,
        TipoDocumentoAusencia.Comparecimento => TipoAnexo.AtestadoComparecimento,
        TipoDocumentoAusencia.Acompanhamento => TipoAnexo.AtestadoAcompanhamento,
        TipoDocumentoAusencia.Declaracao => TipoAnexo.DeclaracaoComparecimento,
        _ => TipoAnexo.Outro,
    };
}
