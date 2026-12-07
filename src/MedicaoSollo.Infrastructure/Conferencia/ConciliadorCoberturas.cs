using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Um cartão pronto para a conferência: o dono, os nomes para reconhecê-lo no "Cob.:"/"Sub.:" (só em memória), se ele tem
/// linha na planilha (posto próprio, para a R21) e os dias avaliados. <see cref="DiaPontoPorData"/> liga ao DiaPonto gravado.
/// </summary>
public sealed record CartaoConferencia(
    int Pagina,
    Guid ColaboradorId,
    IReadOnlyList<string> Nomes,
    bool TemLinhaNaPlanilha,
    IReadOnlyList<DiaAvaliado> Dias,
    IReadOnlyDictionary<DateOnly, Guid> DiaPontoPorData);

/// <summary>Por que a cobertura gerou um achado (vira pendência no passo 5, com a identidade da seção 3.8).</summary>
public enum MotivoAchadoCobertura
{
    /// <summary>R05: o "Cob.:" cita alguém sem cartão no PDF (Conferidor: "cartão do cobertura não apresentado"). Dúvida.</summary>
    SubstitutoSemCartao,

    /// <summary>R05: o cartão de quem cobriu não tem batida no dia (Conferidor: "cobertura sem marcação do cobertura").</summary>
    SubstitutoSemBatida,

    /// <summary>R05: quem cobriu trabalhou no dia, mas o cartão dele não tem o "Sub.:" correspondente.</summary>
    SemSubNoSubstituto,

    /// <summary>R06: "Cob.:" no titular e "Sub.:" no substituto apontam pessoas diferentes no mesmo dia.</summary>
    PessoaDiferente,

    /// <summary>R21: quem cobriu também ocupava o próprio posto no dia (tem linha, trabalhou e não foi coberto).</summary>
    CoberturaEmDobro,
}

/// <summary>Achado de cobertura, por (regra, colaborador, dia). Sem nome: o texto da pendência é montado no passo 5.</summary>
public sealed record AchadoCobertura(RegraId Regra, MotivoAchadoCobertura Motivo, DateOnly Data, Guid TitularId, Guid? SubstitutoId, int Pagina);

public sealed record ResultadoConciliacao(
    IReadOnlyList<Cobertura> Coberturas,
    IReadOnlyList<AchadoCobertura> Achados,
    int SubSemTitular)
{
    /// <summary>Dias em que o titular tem cobertura EFETIVA (entra em O e na conta do ponto, passo 4).</summary>
    public bool Coberto(Guid titularId, DateOnly data) =>
        Coberturas.Any(c => c.Efetiva && c.TitularId == titularId && c.Data == data);
}

/// <summary>
/// Docs/02 seção 3.6, passo 5: concilia as duas pontas da cobertura, só em dias úteis, como o Conferidor (docs/03, verif. 3 e 4).
/// <list type="number">
/// <item>Cada "Cob.:" no titular procura o cartão de quem cobriu pelo nome (semelhança ≥ 0,88, um único melhor):
/// <list type="bullet">
/// <item>sem cartão → SoTitular, efetiva (o Conferidor conta) e R05 "substituto sem cartão";</item>
/// <item>"Sub.:" do substituto aponta o titular → Conciliada (efetiva se ele bateu ponto; sem batida, R05);</item>
/// <item>"Sub.:" aponta outra pessoa → Divergente, não efetiva, R06;</item>
/// <item>sem "Sub.:" → SoTitular, efetiva se o substituto bateu ponto; R05 (sem batida ou sem "Sub.:").</item>
/// </list></item>
/// <item>Cada "Sub.:" que sobrou procura o titular pelo nome: com "Cob.:" de outra pessoa no titular → Divergente (R06, uma vez
/// por titular e dia); sem "Cob.:" → SoSubstituto, efetiva se bateu ponto, sem achado (a decidir com a coordenação).
/// "Sub.:" sem titular identificado só é contado.</item>
/// <item>R21: substituto com batida, com linha na planilha e que não foi coberto por ninguém no dia.</item>
/// </list>
/// Efetiva aqui é "a cobertura aconteceu"; a conta do ponto (passo 4) só a usa em dia de ausência do titular.
/// </summary>
public static class ConciliadorCoberturas
{
    private sealed record RegistroSub(CartaoConferencia Cartao, DiaAvaliado Dia, Guid? AlvoId);

    public static ResultadoConciliacao Conciliar(Guid competenciaId, IReadOnlyList<CartaoConferencia> cartoes)
    {
        var porColaborador = cartoes.GroupBy(c => c.ColaboradorId).ToDictionary(g => g.Key, g => g.First());
        var coberturas = new List<Cobertura>();
        var achados = new List<AchadoCobertura>();

        Guid? Identificar(string? nomeLido, Guid excluir) => IdentificarPorNome(nomeLido, excluir, cartoes);

        var subs = cartoes
            .SelectMany(c => c.Dias
                .Where(d => d.Util && d.Dia is { CoberturaTipo: TipoCoberturaPonto.Sub })
                .Select(d => new RegistroSub(c, d, Identificar(d.Dia!.CoberturaNome, c.ColaboradorId))))
            .ToList();
        var usados = new HashSet<RegistroSub>();

        // 1. Pela ponta do titular ("Cob.:").
        foreach (var titular in cartoes)
        {
            foreach (var dia in titular.Dias.Where(d => d.Util && d.Dia is { CoberturaTipo: TipoCoberturaPonto.Cob }))
            {
                var lido = dia.Dia!;
                var substitutoId = Identificar(lido.CoberturaNome, titular.ColaboradorId);
                var cobertura = Nova(competenciaId, titular, dia, lido.CoberturaNome ?? string.Empty);
                cobertura.SubstitutoId = substitutoId;

                if (substitutoId is not { } sid)
                {
                    cobertura.Status = StatusConciliacaoCobertura.SoTitular;
                    cobertura.Efetiva = true;
                    achados.Add(Achado(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemCartao, dia.Data, titular, null));
                }
                else
                {
                    var substituto = porColaborador[sid];
                    var diaSubstituto = DiaDe(substituto, dia.Data);
                    PreencherSubstituto(cobertura, substituto, diaSubstituto);
                    var sub = subs.FirstOrDefault(s => s.Cartao == substituto && s.Dia.Data == dia.Data);

                    if (sub is not null && sub.AlvoId == titular.ColaboradorId)
                    {
                        usados.Add(sub);
                        cobertura.Status = StatusConciliacaoCobertura.Conciliada;
                        cobertura.Efetiva = cobertura.SubstitutoComBatida;
                        if (!cobertura.SubstitutoComBatida)
                        {
                            achados.Add(Achado(RegraId.R05, MotivoAchadoCobertura.SubstitutoSemBatida, dia.Data, titular, sid));
                        }
                    }
                    else if (sub is not null)
                    {
                        cobertura.Status = StatusConciliacaoCobertura.Divergente;
                        cobertura.Efetiva = false;
                        achados.Add(Achado(RegraId.R06, MotivoAchadoCobertura.PessoaDiferente, dia.Data, titular, sid));
                    }
                    else
                    {
                        cobertura.Status = StatusConciliacaoCobertura.SoTitular;
                        cobertura.Efetiva = cobertura.SubstitutoComBatida;
                        achados.Add(Achado(RegraId.R05,
                            cobertura.SubstitutoComBatida ? MotivoAchadoCobertura.SemSubNoSubstituto : MotivoAchadoCobertura.SubstitutoSemBatida,
                            dia.Data, titular, sid));
                    }
                }

                coberturas.Add(cobertura);
            }
        }

        // 2. Pela ponta do substituto ("Sub.:") que não casou com um "Cob.:".
        var semTitular = 0;
        foreach (var sub in subs.Where(s => !usados.Contains(s)))
        {
            if (sub.AlvoId is not { } tid || !porColaborador.TryGetValue(tid, out var titular))
            {
                semTitular++;
                continue;
            }

            var diaTitular = DiaDe(titular, sub.Dia.Data);
            var cobertura = Nova(competenciaId, titular, diaTitular, NomeDo(sub.Cartao));
            cobertura.SubstitutoId = sub.Cartao.ColaboradorId;
            PreencherSubstituto(cobertura, sub.Cartao, sub.Dia);

            if (diaTitular.Dia is { CoberturaTipo: TipoCoberturaPonto.Cob })
            {
                cobertura.Status = StatusConciliacaoCobertura.Divergente;
                cobertura.Efetiva = false;
                if (!achados.Any(a => a.Regra == RegraId.R06 && a.TitularId == tid && a.Data == sub.Dia.Data))
                {
                    achados.Add(Achado(RegraId.R06, MotivoAchadoCobertura.PessoaDiferente, sub.Dia.Data, titular, sub.Cartao.ColaboradorId));
                }
            }
            else
            {
                cobertura.Status = StatusConciliacaoCobertura.SoSubstituto;
                cobertura.Efetiva = cobertura.SubstitutoComBatida;
            }

            coberturas.Add(cobertura);
        }

        // 3. R21: cobertura em dobro.
        var resultado = new ResultadoConciliacao(coberturas, achados, semTitular);
        foreach (var c in coberturas.Where(c => c.SubstitutoComBatida && c.SubstitutoId is not null).OrderBy(c => c.Data))
        {
            var substituto = porColaborador[c.SubstitutoId!.Value];
            if (!substituto.TemLinhaNaPlanilha || resultado.Coberto(substituto.ColaboradorId, c.Data)
                || achados.Any(a => a.Regra == RegraId.R21 && a.SubstitutoId == substituto.ColaboradorId && a.Data == c.Data))
            {
                continue;
            }

            achados.Add(new AchadoCobertura(RegraId.R21, MotivoAchadoCobertura.CoberturaEmDobro, c.Data, c.TitularId,
                substituto.ColaboradorId, substituto.Pagina));
        }

        return resultado;
    }

    /// <summary>
    /// Marca as ocorrências do titular nos dias com cobertura: tratamento Cobertura e o substituto. Dispensa e
    /// compensação ficam como estão.
    /// </summary>
    public static void AplicarNasOcorrencias(IEnumerable<Ocorrencia> ocorrencias, ResultadoConciliacao resultado)
    {
        // Mais de uma cobertura no mesmo dia (divergência): vale a efetiva, se houver.
        var porDia = resultado.Coberturas
            .GroupBy(c => (c.TitularId, c.Data))
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Efetiva).First());

        foreach (var o in ocorrencias.Where(o => o.ContaComoAusencia && o.Tratamento is Tratamento.SemCobertura or Tratamento.Cobertura))
        {
            if (porDia.TryGetValue((o.ColaboradorId, o.DataInicio), out var c))
            {
                o.Tratamento = Tratamento.Cobertura;
                o.SubstitutoId = c.SubstitutoId;
            }
        }
    }

    /// <summary>O colaborador (de outro cartão) com o nome mais parecido, se ≥ 0,88 e sem empate com outra pessoa.</summary>
    public static Guid? IdentificarPorNome(string? nomeLido, Guid excluir, IReadOnlyList<CartaoConferencia> cartoes)
    {
        if (string.IsNullOrWhiteSpace(nomeLido))
        {
            return null;
        }

        var notas = cartoes
            .Where(c => c.ColaboradorId != excluir)
            .GroupBy(c => c.ColaboradorId)
            .Select(g => (Id: g.Key, Nota: g.SelectMany(c => c.Nomes).Max(n => SemelhancaNome.Calcular(nomeLido, n))))
            .Where(x => x.Nota >= SemelhancaNome.Minima)
            .OrderByDescending(x => x.Nota)
            .ToList();

        return notas.Count switch
        {
            0 => null,
            1 => notas[0].Id,
            _ => notas[0].Nota > notas[1].Nota ? notas[0].Id : null,
        };
    }

    private static Cobertura Nova(Guid competenciaId, CartaoConferencia titular, DiaAvaliado dia, string nomeLido) => new()
    {
        CompetenciaId = competenciaId,
        Data = dia.Data,
        TitularId = titular.ColaboradorId,
        SubstitutoNomeLido = nomeLido.Length <= 200 ? nomeLido : nomeLido[..200],
        Motivo = dia.Dia?.TipoOcorrencia,
        Posto = dia.Dia?.Posto,
        Origem = OrigemOcorrencia.Ponto,
        TitularDiaPontoId = titular.DiaPontoPorData.TryGetValue(dia.Data, out var id) ? id : null,
    };

    private static void PreencherSubstituto(Cobertura cobertura, CartaoConferencia substituto, DiaAvaliado dia)
    {
        cobertura.SubstitutoComBatida = dia.TemBatida;
        cobertura.PrimeiraBatidaSubstituto = dia.Dia is { Batidas.Count: > 0 } d ? d.Batidas[0].Hora : null;
        cobertura.SubstitutoDiaPontoId = substituto.DiaPontoPorData.TryGetValue(dia.Data, out var id) ? id : null;
        cobertura.Posto ??= dia.Dia?.Posto;
    }

    private static DiaAvaliado DiaDe(CartaoConferencia cartao, DateOnly data) =>
        cartao.Dias.FirstOrDefault(d => d.Data == data) ?? new DiaAvaliado(data, true, null, null, false, null, false, false);

    private static string NomeDo(CartaoConferencia cartao) => cartao.Nomes.Count > 0 ? cartao.Nomes[0] : string.Empty;

    private static AchadoCobertura Achado(RegraId regra, MotivoAchadoCobertura motivo, DateOnly data, CartaoConferencia titular, Guid? substitutoId) =>
        new(regra, motivo, data, titular.ColaboradorId, substitutoId, titular.Pagina);
}
