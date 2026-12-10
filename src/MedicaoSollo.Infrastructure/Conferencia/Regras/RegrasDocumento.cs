using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// Página anexa vista pelas regras: a primeira página do item, se a fiscalização já confirmou o dono e o tipo, e o dono
/// e o tipo (confirmados ou sugeridos). A R04 procura qualquer autorização de compensação CONFIRMADA do colaborador.
/// </summary>
public sealed record AnexoResumo(int PaginaInicial, bool Confirmado, Guid? ColaboradorId = null, TipoAnexo? Tipo = null);

/// <summary>Demissão lançada na planilha dentro da competência (R15).</summary>
public sealed record Desligamento(Guid ColaboradorId, int LinhaPlanilha, DateOnly Data);

/// <summary>
/// Regras de documento (P, seção 2), por período contínuo (Q4; o mesmo agrupamento do <see cref="VinculadorAnexos"/>,
/// com folga de até 3 dias). O documento só COMPROVA quando a página ligada foi CONFIRMADA pela fiscalização ("a sugestão
/// é ajuda, não decisão", docs/02 seção 3.5-A). Com página só sugerida, a pendência sai e o texto cita a página.
/// <list type="bullet">
/// <item><b>R02</b>: abono (documento exigido = e-mail de dispensa) que ficou sem cobertura e sem dispensa, ou seja, sem
/// e-mail CONFIRMADO com a data (Q5). A ausência também sai na R01 (são itens diferentes do ofício). Só em dia que conta
/// como ausência (Q33, provisório): abono de horas num dia com batidas não gera R02;</item>
/// <item><b>R04</b> (por colaborador, 08/12): compensação sem o e-mail da chefia autorizando (D25). Um e-mail pode
/// autorizar vários períodos: basta UMA página confirmada como <see cref="TipoAnexo.AcordoCompensacao"/> do colaborador
/// na competência. Sem ela, uma pendência com a lista de datas;</item>
/// <item><b>R08</b>: atestado, declaração ou outro documento exigido pelo tipo da ocorrência, sem anexo (coberta ou não);</item>
/// <item><b>R15</b> (por colaborador): demissão da planilha dentro do mês sem página CONFIRMADA como TRCT.</item>
/// </list>
/// Só para colaboradores com linha na medição (os demais já saem na R14).
/// </summary>
public static class RegrasDocumento
{
    public const string TituloR02 = "Dispensa sem comprovação";
    public const string TituloR04 = "Compensação sem comprovação";
    public const string TituloR08 = "Atestado não localizado";
    public const string TituloR15 = "Documentação demissional";

    /// <param name="cartoes">
    /// Evidências (v0.8): o cartão com os dias; na R08, também a página sugerida (se houver). Nulo = sem evidências.
    /// </param>
    /// <param name="avulsos">
    /// "Outros documentos" (coordenação, 09/12): o anexo avulso com colaborador, data e tipo compatível comprova o dia
    /// para a R08 (<see cref="AnexoAvulso.Comprova"/>), como na tela. Os dias comprovados assim saem das datas da R08.
    /// </param>
    public static IEnumerable<PendenciaGerada> Gerar(
        IEnumerable<Ocorrencia> ocorrencias, IReadOnlyDictionary<Guid, AnexoResumo> anexos, IReadOnlySet<Guid> medidos,
        IndiceCartoes? cartoes = null, IReadOnlyList<AnexoAvulso>? avulsos = null)
    {
        cartoes ??= IndiceCartoes.Vazio;
        var porDia = (avulsos ?? Array.Empty<AnexoAvulso>()).ToLookup(a => (a.ColaboradorId, a.Data));
        bool PorAvulso(Ocorrencia o, DateOnly d) =>
            o.DocumentoExigido != TipoAnexo.EmailDispensa && porDia[(o.ColaboradorId, d)].Any(a => a.Comprova(o, d));
        var relevantes = ocorrencias
            .Where(o => o.DocumentoExigido is not null && medidos.Contains(o.ColaboradorId))
            .Where(o => o.DocumentoExigido != TipoAnexo.EmailDispensa || (o.ContaComoAusencia && o.Tratamento == Tratamento.SemCobertura))
            .ToList();

        var porDocumento = relevantes
            .Where(o => o.DocumentoExigido != TipoAnexo.AcordoCompensacao)
            .GroupBy(o => (o.ColaboradorId, Documento: o.DocumentoExigido!.Value));
        foreach (var grupo in porDocumento.OrderBy(g => g.Min(o => o.DataInicio)))
        {
            foreach (var periodo in VinculadorAnexos.Periodos(grupo))
            {
                var paginas = Paginas(periodo, anexos);
                var documento = grupo.Key.Documento;
                if (documento != TipoAnexo.EmailDispensa &&
                    periodo.Zip(paginas).All(x => x.Second is { Confirmado: true } || Dias(x.First).All(d => PorAvulso(x.First, d))))
                {
                    continue; // comprovado (página confirmada ou anexo avulso em cada dia)
                }

                var datas = periodo
                    .SelectMany(o => Dias(o).Where(d => !PorAvulso(o, d)))
                    .Distinct().Order().ToList();
                if (datas.Count == 0)
                {
                    continue;
                }
                var sugerida = paginas.FirstOrDefault(p => p is { Confirmado: false });
                var nota = Nota(sugerida);
                var quando = Periodo(datas);
                var doCartao = cartoes.Evidencias(grupo.Key.ColaboradorId, datas);

                yield return documento == TipoAnexo.EmailDispensa
                    ? new PendenciaGerada(
                        RegraId.R02, null, Severidade.Pendencia, grupo.Key.ColaboradorId, datas, TituloR02,
                        $"Abono {quando} sem cobertura e sem o e-mail da chefia imediata com a data da dispensa.{nota}",
                        Paginas: doCartao)
                    : new PendenciaGerada(
                        RegraId.R08, null, Severidade.Pendencia, grupo.Key.ColaboradorId, datas, TituloR08,
                        $"Ocorrência {quando} sem o documento exigido anexado ({Documento(documento)}).{nota}",
                        Paginas: sugerida is null
                            ? doCartao
                            : [.. doCartao, new PaginaEvidencia(sugerida.PaginaInicial, DescricaoSugerida)]);
            }
        }

        foreach (var r04 in R04(relevantes.Where(o => o.DocumentoExigido == TipoAnexo.AcordoCompensacao), anexos, cartoes))
        {
            yield return r04;
        }
    }

    /// <summary>R04, uma por colaborador: comprovada por qualquer autorização de compensação CONFIRMADA dele no mês.</summary>
    private static IEnumerable<PendenciaGerada> R04(
        IEnumerable<Ocorrencia> compensacoes, IReadOnlyDictionary<Guid, AnexoResumo> anexos, IndiceCartoes cartoes)
    {
        foreach (var grupo in compensacoes.GroupBy(o => o.ColaboradorId).OrderBy(g => g.Min(o => o.DataInicio)))
        {
            var doColaborador = anexos.Values
                .Where(a => a.ColaboradorId == grupo.Key && a.Tipo == TipoAnexo.AcordoCompensacao)
                .ToList();
            var ligadas = Paginas(grupo, anexos);
            if (doColaborador.Any(a => a.Confirmado) || ligadas.All(p => p is { Confirmado: true }))
            {
                continue; // comprovado
            }

            var datas = grupo.SelectMany(Dias).Distinct().Order().ToList();
            var sugerida = ligadas.FirstOrDefault(p => p is { Confirmado: false })
                           ?? doColaborador.OrderBy(a => a.PaginaInicial).FirstOrDefault();
            yield return new PendenciaGerada(
                RegraId.R04, null, Severidade.Pendencia, grupo.Key, datas, TituloR04,
                $"Compensação {(datas.Count == 1 ? "em" : "nos dias")} {TextoPendencia.Lista(datas)} sem o e-mail da chefia " +
                $"autorizando a compensação das horas.{Nota(sugerida)}",
                Paginas: cartoes.Evidencias(grupo.Key, datas));
        }
    }

    /// <summary>Descrição da página só sugerida na evidência da R08 (sem nome).</summary>
    public const string DescricaoSugerida = "Página sugerida, aguardando confirmação na T03";

    private static List<AnexoResumo?> Paginas(IEnumerable<Ocorrencia> ocorrencias, IReadOnlyDictionary<Guid, AnexoResumo> anexos) =>
        ocorrencias.Select(o => o.PaginaAnexaId is { } id ? anexos.GetValueOrDefault(id) : null).ToList();

    /// <summary>Página só sugerida não comprova, mas o texto avisa (08/12). Cita só o número da página.</summary>
    private static string Nota(AnexoResumo? sugerida) =>
        sugerida is null ? "" : $" Há sugestão de página (pág. {sugerida.PaginaInicial}) aguardando confirmação na T03.";

    public static IEnumerable<PendenciaGerada> R15(IEnumerable<Desligamento> desligamentos, IReadOnlySet<Guid> comTrct) =>
        desligamentos
            .Where(d => !comTrct.Contains(d.ColaboradorId))
            .DistinctBy(d => d.ColaboradorId)
            .OrderBy(d => d.LinhaPlanilha)
            .Select(d => new PendenciaGerada(
                RegraId.R15, null, Severidade.Pendencia, d.ColaboradorId, [d.Data], TituloR15,
                $"Demissão em {TextoPendencia.Data(d.Data)} (linha {d.LinhaPlanilha} da planilha) sem o TRCT anexado.",
                LinhaPlanilha: d.LinhaPlanilha));

    public static string Documento(TipoAnexo tipo) => tipo switch
    {
        TipoAnexo.AtestadoMedico => "atestado médico",
        TipoAnexo.AtestadoComparecimento => "atestado de comparecimento",
        TipoAnexo.AtestadoAcompanhamento => "atestado de acompanhamento",
        TipoAnexo.DeclaracaoComparecimento => "declaração de comparecimento",
        TipoAnexo.AtestadoObito => "atestado de óbito",
        _ => "declaração ou documento comprobatório",
    };

    /// <summary>"em 04/11/2026" ou "de 04/11/2026 a 06/11/2026".</summary>
    private static string Periodo(List<DateOnly> datas) =>
        datas.Count == 1 || datas[0] == datas[^1]
            ? $"em {TextoPendencia.Data(datas[0])}"
            : $"de {TextoPendencia.Data(datas[0])} a {TextoPendencia.Data(datas[^1])}";

    private static IEnumerable<DateOnly> Dias(Ocorrencia o)
    {
        for (var d = o.DataInicio; d <= o.DataFim; d = d.AddDays(1))
        {
            yield return d;
        }
    }
}
