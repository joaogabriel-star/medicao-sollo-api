using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>O que a leitura sabe do dia, além dos fatos gravados (<see cref="AusenciaDia"/>).</summary>
/// <param name="Documento">Situação do documento do dia (<see cref="SituacaoDocumentos"/>); NaoExige quando não há.</param>
/// <param name="DocumentoExigido">O documento que a ocorrência exige (abono = e-mail de dispensa).</param>
/// <param name="EmDobro">R21 do substituto no dia (quem cobriu também ocupava o próprio posto).</param>
/// <param name="PendenciaCoberturaAtiva">R05, R06 ou R21 do dia com status Aberta, Respondida ou Mantida.</param>
/// <param name="DispensaGeraGlosa">A competência já está na vigência da glosa da dispensa (D5).</param>
public sealed record EntradaResultadoAusencia(
    AusenciaDia Dia, Cobertura? Cobertura, SituacaoDocumento Documento, TipoAnexo? DocumentoExigido, bool EmDobro,
    bool PendenciaCoberturaAtiva, bool DispensaGeraGlosa);

public sealed record AvaliacaoAusencia(ResultadoAusencia Resultado, string Explicacao);

/// <summary>Uma pendência com colaborador, como a leitura precisa dela (sem texto).</summary>
public sealed record PendenciaDoDia(Guid Id, Guid ColaboradorId, RegraId Regra, StatusPendencia Status, IReadOnlyCollection<DateOnly> Datas);

/// <summary>Um dia de ausência com tudo o que a leitura calculou (o DTO sai daqui, mais nome, cargo e valor).</summary>
/// <param name="RequisitoOk">Cobertura efetiva com substituto: sem R07 ativa. Senão null.</param>
/// <param name="PendenciaIds">Do titular no dia e, do substituto, R21 e R07 no dia.</param>
public sealed record AusenciaAvaliada(
    AusenciaDia Dia, Cobertura? Cobertura, SituacaoDocumento Documento, bool EmDobro, bool? RequisitoOk,
    AvaliacaoAusencia Avaliacao, IReadOnlyList<Guid> PendenciaIds);

/// <summary>
/// docs/02 seção 3.7, "Como o resultado do dia é decidido" (o sistema sugere; a fiscalização decide). Calculado na
/// leitura. Frases prontas, sem nome. Ordem:
/// <list type="number">
/// <item>compensação: com o e-mail (página confirmada) → SemGlosa; sem → Pendente (R04);</item>
/// <item>não exige cobertura (meio período, D14/R10; férias isentas, R17) → SemGlosa;</item>
/// <item>dispensa antes da vigência da glosa (D5, decisão 5 do passo 0) → SemGlosa;</item>
/// <item>dispensa com e-mail → Glosa (D5, sem IMR pela R03);</item>
/// <item>cobertura: SoTitular, SoSubstituto, Divergente ou em dobro → Pendente; Conciliada com pendência de cobertura
/// ativa (R05, R06, R21; coordenação 09/12) → Pendente; Conciliada sem nada disso → SemGlosa;</item>
/// <item>abono sem cobertura: com o e-mail confirmado → como a dispensa (D5); sem → Pendente (R02);</item>
/// <item>sem cobertura e sem dispensa → Glosa (R01).</item>
/// </list>
/// </summary>
public static class ResultadoAusencias
{
    private const string SeNaoComprovar = " Se a empresa não comprovar, vira glosa.";

    /// <summary>Pendência "viva" para o resultado do dia: a mesma regra do IMR (Aberta, Respondida ou Mantida).</summary>
    public static readonly IReadOnlySet<StatusPendencia> Ativas =
        new HashSet<StatusPendencia> { StatusPendencia.Aberta, StatusPendencia.Respondida, StatusPendencia.Mantida };

    private static readonly IReadOnlySet<RegraId> DeCobertura = new HashSet<RegraId> { RegraId.R05, RegraId.R06, RegraId.R21 };

    /// <summary>
    /// Avalia os dias com o estado atual: a situação do documento (<see cref="SituacaoDocumentos.Calcular"/>) e as
    /// pendências (as ResolvidaPorReprocessamento já devem vir fora). Usado pela API e pela contagem com arquivo real.
    /// </summary>
    public static List<AusenciaAvaliada> AvaliarDias(
        IEnumerable<AusenciaDia> dias, IReadOnlyDictionary<Guid, Cobertura> coberturas, IEnumerable<Ocorrencia> ocorrencias,
        IEnumerable<DiaDocumento> documentos, IEnumerable<PendenciaDoDia> pendencias, bool dispensaGeraGlosa)
    {
        var ocorrenciaPorId = ocorrencias.GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.First());
        var documentoPorDia = documentos
            .GroupBy(d => (d.ColaboradorId, d.Data))
            .ToDictionary(g => g.Key, g => g.First().Situacao);
        var porPessoa = pendencias.ToLookup(p => p.ColaboradorId);

        return dias.Select(dia =>
        {
            var cobertura = dia.CoberturaId is { } cid ? coberturas.GetValueOrDefault(cid) : null;
            var ocorrencia = dia.OcorrenciaId is { } oid ? ocorrenciaPorId.GetValueOrDefault(oid) : null;
            var doTitular = porPessoa[dia.ColaboradorId].Where(p => p.Datas.Contains(dia.Data)).ToList();
            var doSubstituto = cobertura?.SubstitutoId is { } sid
                ? porPessoa[sid].Where(p => p.Datas.Contains(dia.Data) && p.Regra is RegraId.R21 or RegraId.R07).ToList()
                : new List<PendenciaDoDia>();
            var emDobro = doSubstituto.Any(p => p.Regra == RegraId.R21);
            var coberturaAtiva = doTitular.Concat(doSubstituto).Any(p => DeCobertura.Contains(p.Regra) && Ativas.Contains(p.Status));
            var documento = documentoPorDia.TryGetValue((dia.ColaboradorId, dia.Data), out var s) ? s : SituacaoDocumento.NaoExige;
            bool? requisitoOk = cobertura is { Efetiva: true, SubstitutoId: not null }
                ? !doSubstituto.Any(p => p.Regra == RegraId.R07 && Ativas.Contains(p.Status))
                : null;

            var avaliacao = Avaliar(new EntradaResultadoAusencia(
                dia, cobertura, documento, ocorrencia?.DocumentoExigido, emDobro, coberturaAtiva, dispensaGeraGlosa));
            return new AusenciaAvaliada(
                dia, cobertura, documento, emDobro, requisitoOk, avaliacao,
                doTitular.Concat(doSubstituto).Select(p => p.Id).Distinct().ToList());
        }).ToList();
    }

    public static AvaliacaoAusencia Avaliar(EntradaResultadoAusencia e)
    {
        var dia = e.Dia;
        if (dia.Tratamento == Tratamento.Compensacao)
        {
            return e.Documento == SituacaoDocumento.Comprovado
                ? Sem("Compensação autorizada pelo e-mail da chefia (R04): não exige cobertura, sem glosa.")
                : Pendente("Compensação sem o e-mail da chefia autorizando (R04): pendente." + SeNaoComprovar);
        }

        switch (dia.Isencao)
        {
            case IsencaoAusencia.MeioPeriodo:
                return Sem("Meio período com marcação no ponto (D14): não exige cobertura, sem glosa.");
            case IsencaoAusencia.FeriasR17:
                return Sem("Férias de cargo sem cobertura nas férias (R17): sem glosa.");
            case IsencaoAusencia.DispensaAntesVigencia:
                return Sem(DispensaAnterior);
        }

        if (dia.Tratamento == Tratamento.Dispensa)
        {
            return e.DispensaGeraGlosa ? Glosa(DispensaComEmail) : Sem(DispensaAnterior);
        }

        if (dia.Tratamento == Tratamento.Cobertura && e.Cobertura is { } c)
        {
            return c.Status switch
            {
                StatusConciliacaoCobertura.Divergente =>
                    Pendente("Os cartões apontam pessoas diferentes na cobertura (R06): pendente." + SeNaoComprovar),
                StatusConciliacaoCobertura.SoTitular =>
                    Pendente("Cobertura registrada só no ponto do titular (R05): pendente." + SeNaoComprovar),
                StatusConciliacaoCobertura.SoSubstituto =>
                    Pendente("Cobertura registrada só no ponto de quem cobriu, sem o registro no ponto do titular: pendente." + SeNaoComprovar),
                _ when e.EmDobro =>
                    Pendente("Quem cobriu também trabalhou no próprio posto no dia (R21): pendente." + SeNaoComprovar),
                _ when e.PendenciaCoberturaAtiva =>
                    Pendente("Coberto nos dois cartões, mas com pendência de cobertura em aberto: pendente." + SeNaoComprovar),
                _ => Sem("Coberto, confirmado no ponto de quem cobriu: sem glosa."),
            };
        }

        if (e.DocumentoExigido == TipoAnexo.EmailDispensa)
        {
            if (e.Documento == SituacaoDocumento.Comprovado)
            {
                return e.DispensaGeraGlosa ? Glosa(DispensaComEmail) : Sem(DispensaAnterior);
            }

            return Pendente("Dispensa sem o e-mail da chefia com a data (R02): pendente." + SeNaoComprovar);
        }

        return Glosa(dia.Origem switch
        {
            OrigemAusenciaDia.NaoReconhecido =>
                "Motivo do ponto não reconhecido, tratado como ausência sem cobertura (R01): glosa do dia.",
            OrigemAusenciaDia.SemMarcacao => "Dia útil sem marcação e sem ocorrência no ponto, sem cobertura (R01): glosa do dia.",
            OrigemAusenciaDia.SemRegistro => "Dia útil sem registro no cartão de ponto, sem cobertura (R01): glosa do dia.",
            _ => "Ausência sem cobertura (R01): glosa do dia.",
        });
    }

    public const string DispensaAnterior = "Dispensa anterior à vigência da glosa (D5): sem glosa.";

    public const string DispensaComEmail =
        "Dispensa com o e-mail da chefia: paga só o serviço prestado (D5), sem IMR (R03): glosa do dia.";

    /// <summary>Valor do dia (E ÷ dias do mês × fração), a 2 casas, como a glosa sugerida da R01.</summary>
    public static decimal ValorDia(decimal valorPosto, int diasNoMes, decimal fracao) =>
        CalculadoraMedicao.Arredondar(valorPosto / diasNoMes * fracao);

    private static AvaliacaoAusencia Sem(string texto) => new(ResultadoAusencia.SemGlosa, texto);

    private static AvaliacaoAusencia Glosa(string texto) => new(ResultadoAusencia.Glosa, texto);

    private static AvaliacaoAusencia Pendente(string texto) => new(ResultadoAusencia.Pendente, texto);
}
