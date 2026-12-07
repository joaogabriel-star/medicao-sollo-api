using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>Página anexa vista pelas regras: a primeira página do item e se a fiscalização já confirmou o dono e o tipo.</summary>
public sealed record AnexoResumo(int PaginaInicial, bool Confirmado);

/// <summary>Demissão lançada na planilha dentro da competência (R15).</summary>
public sealed record Desligamento(Guid ColaboradorId, int LinhaPlanilha, DateOnly Data);

/// <summary>
/// Regras de documento (P, seção 2), por período contínuo (Q4; o mesmo agrupamento do <see cref="VinculadorAnexos"/>,
/// com folga de até 3 dias). O documento só COMPROVA quando a página ligada foi CONFIRMADA pela fiscalização ("a sugestão
/// é ajuda, não decisão", docs/02 seção 3.5-A). Com página só sugerida, a pendência sai e o texto cita a página.
/// <list type="bullet">
/// <item><b>R02</b>: abono (documento exigido = e-mail de dispensa) que ficou sem cobertura e sem dispensa, ou seja, sem
/// e-mail CONFIRMADO com a data (Q5). A ausência também sai na R01 (são itens diferentes do ofício);</item>
/// <item><b>R04</b>: compensação sem o e-mail da chefia autorizando (D25);</item>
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

    public static IEnumerable<PendenciaGerada> Gerar(
        IEnumerable<Ocorrencia> ocorrencias, IReadOnlyDictionary<Guid, AnexoResumo> anexos, IReadOnlySet<Guid> medidos)
    {
        var relevantes = ocorrencias
            .Where(o => o.DocumentoExigido is not null && medidos.Contains(o.ColaboradorId))
            .Where(o => o.DocumentoExigido != TipoAnexo.EmailDispensa || o.Tratamento == Tratamento.SemCobertura);

        foreach (var grupo in relevantes.GroupBy(o => (o.ColaboradorId, Documento: o.DocumentoExigido!.Value)).OrderBy(g => g.Min(o => o.DataInicio)))
        {
            foreach (var periodo in VinculadorAnexos.Periodos(grupo))
            {
                var paginas = periodo
                    .Select(o => o.PaginaAnexaId is { } id ? anexos.GetValueOrDefault(id) : null)
                    .ToList();
                var documento = grupo.Key.Documento;
                if (documento != TipoAnexo.EmailDispensa && paginas.All(p => p is { Confirmado: true }))
                {
                    continue; // comprovado
                }

                var datas = periodo.SelectMany(Dias).Distinct().Order().ToList();
                var sugerida = paginas.FirstOrDefault(p => p is { Confirmado: false });
                var nota = sugerida is null ? "" : $" Há página sugerida (pág. {sugerida.PaginaInicial}) aguardando a confirmação da fiscalização.";
                var quando = Periodo(datas);

                yield return documento switch
                {
                    TipoAnexo.EmailDispensa => new PendenciaGerada(
                        RegraId.R02, null, Severidade.Pendencia, grupo.Key.ColaboradorId, datas, TituloR02,
                        $"Abono {quando} sem cobertura e sem o e-mail da chefia imediata com a data da dispensa.{nota}"),
                    TipoAnexo.AcordoCompensacao => new PendenciaGerada(
                        RegraId.R04, null, Severidade.Pendencia, grupo.Key.ColaboradorId, datas, TituloR04,
                        $"Compensação {quando} sem o e-mail da chefia autorizando a compensação das horas.{nota}"),
                    _ => new PendenciaGerada(
                        RegraId.R08, null, Severidade.Pendencia, grupo.Key.ColaboradorId, datas, TituloR08,
                        $"Ocorrência {quando} sem o documento exigido anexado ({Documento(documento)}).{nota}"),
                };
            }
        }
    }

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
