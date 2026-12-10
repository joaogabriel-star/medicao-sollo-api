using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Página anexa vista pelo vínculo: o dono efetivo (confirmado, ou sugerido enquanto ninguém decidiu), o tipo
/// informado na confirmação e as datas escritas nas suas páginas (só em memória).
/// <para><paramref name="DatasEscolhidas"/> (v0.8): os dias que a fiscalização disse que a página comprova (PUT com
/// <c>datas</c>). Com eles, a página liga EXATAMENTE esses dias e fica fora do vínculo automático; <c>Datas</c> passa a
/// ser esses mesmos dias (o e-mail de dispensa também os usa).</para>
/// <para><paramref name="DatasLidas"/> (3c-B): as datas dd/mm/aaaa do mês escritas na página
/// (<see cref="PaginaAnexa.DatasLidas"/>). A ligação automática prefere esses dias aos da proximidade.</para>
/// </summary>
public sealed record AnexoCandidato(
    Guid Id, int PaginaInicial, Guid ColaboradorId, bool Confirmado, TipoAnexo? Tipo, IReadOnlySet<DiaMes> Datas,
    IReadOnlySet<DateOnly>? DatasEscolhidas = null, IReadOnlySet<DateOnly>? DatasLidas = null, TipoAnexo? TipoDetectado = null)
{
    public bool TemDatasEscolhidas => DatasEscolhidas is { Count: > 0 };

    public IReadOnlySet<DateOnly> DatasLidasNaPagina => DatasLidas ?? new HashSet<DateOnly>();

    /// <summary>Null para página descartada ou sem dono.</summary>
    public static AnexoCandidato? De(PaginaAnexa pagina, IReadOnlyDictionary<int, PaginaNaoCartao> lidas)
    {
        if (pagina.Status == StatusVinculo.Confirmado && pagina.ColaboradorId is { } donoConfirmado && pagina.Datas.Count > 0)
        {
            return new AnexoCandidato(
                pagina.Id, pagina.PaginaInicial, donoConfirmado, true, pagina.TipoAnexo,
                pagina.Datas.Select(DiaMes.De).ToHashSet(), pagina.Datas.ToHashSet(), TipoDetectado: pagina.TipoDetectado);
        }

        var (dono, confirmado) = pagina.Status switch
        {
            StatusVinculo.Confirmado => (pagina.ColaboradorId, true),
            StatusVinculo.Sugerido => (pagina.ColaboradorSugeridoId, false),
            _ => (null, false),
        };
        if (dono is not { } colaboradorId)
        {
            return null;
        }

        var datas = pagina.Paginas
            .SelectMany(p => lidas.TryGetValue(p, out var lida) ? lida.DatasNaPagina : Array.Empty<DiaMes>())
            .ToHashSet();
        return new AnexoCandidato(
            pagina.Id, pagina.PaginaInicial, colaboradorId, confirmado, pagina.TipoAnexo, datas, DatasLidas: pagina.DatasLidas.ToHashSet(),
            TipoDetectado: pagina.TipoDetectado);
    }
}

/// <summary>3c-B: <c>PaginaAnexa.DatasLidas</c> a partir das páginas lidas, só as do mês da competência.</summary>
public static class DatasLidasPaginas
{
    public static IReadOnlyList<DateOnly> DoMes(IEnumerable<DateOnly> datas, int ano, int mes) =>
        datas.Where(d => d.Year == ano && d.Month == mes).Distinct().Order().ToList();

    /// <summary>Preenche cada item com as datas do mês de todas as suas páginas.</summary>
    public static void Preencher(IEnumerable<PaginaAnexa> itens, IReadOnlyDictionary<int, PaginaNaoCartao> lidas, int ano, int mes)
    {
        foreach (var item in itens)
        {
            item.DefinirDatasLidas(DoMes(
                item.Paginas.SelectMany(p => lidas.TryGetValue(p, out var lida) ? lida.DatasCompletasNaPagina : Array.Empty<DateOnly>()), ano, mes));
        }
    }
}

public sealed record ResultadoVinculoAnexos(IReadOnlySet<Guid> AnexosLigados, int Dispensas);

/// <summary>Códigos da docs/02 seção 5 com arquivo "Anexo".</summary>
public static class CodigosAvisoAnexo
{
    /// <summary>Página confirmada como documento de ausência sem ocorrência na data. Não bloqueia.</summary>
    public const string SemOcorrencia = "ANEXO_SEM_OCORRENCIA";
}

/// <summary>
/// Docs/02 seção 3.6, passo 4 (segunda metade): liga as páginas anexas às ocorrências, em memória, antes de gravar.
/// <list type="number">
/// <item><b>Dispensa (Q5):</b> ausência sem cobertura com uma página CONFIRMADA como e-mail de dispensa do mesmo
/// colaborador, que traz a data da ausência → tratamento Dispensa.</item>
/// <item><b>Dias escolhidos (v0.8):</b> página confirmada com <c>datas</c> liga exatamente as ocorrências desses dias.</item>
/// <item><b>Documento exigido:</b> as ocorrências que exigem documento são agrupadas por colaborador, documento e
/// período contínuo (falha de até 3 dias, para atravessar fim de semana e feriado, como o groupRuns do Conferidor).
/// Para cada período, entre as páginas do dono com tipo vazio ou igual ao exigido (as confirmadas primeiro), vence a
/// primeira com uma data dd/mm/aaaa do período no texto (3c-B, <c>datasLidas</c>); depois, a primeira com uma data
/// "dd/mm" do período; sem data, a primeira ainda não usada. Diferença do Conferidor: uma página já
/// usada não é reaproveitada por outro período, para a falta do segundo documento aparecer (R08).</item>
/// </list>
/// </summary>
public static class VinculadorAnexos
{
    public const int FolgaMaximaDias = 3;

    /// <param name="aplicarDispensa">
    /// Falso no PUT da página (<see cref="SituacaoDocumentos.LigarAoConfirmar"/>): a dispensa muda o tratamento e a glosa,
    /// então só o processamento a aplica.
    /// </param>
    public static ResultadoVinculoAnexos Ligar(
        IReadOnlyList<Ocorrencia> ocorrencias, IReadOnlyList<AnexoCandidato> anexos, bool aplicarDispensa = true)
    {
        var porDono = anexos
            .GroupBy(a => a.ColaboradorId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(a => a.Confirmado).ThenBy(a => a.PaginaInicial).ToList());
        var ligados = new HashSet<Guid>();
        var dispensas = 0;

        // 1. Dispensa: e-mail confirmado com a data da ausência.
        foreach (var o in ocorrencias.Where(o => aplicarDispensa && o.ContaComoAusencia && o.Tratamento == Tratamento.SemCobertura))
        {
            var email = porDono.GetValueOrDefault(o.ColaboradorId)?
                .FirstOrDefault(a => a.Confirmado && a.Tipo == TipoAnexo.EmailDispensa && a.Datas.Contains(DiaMes.De(o.DataInicio)));
            if (email is null)
            {
                continue;
            }

            o.Tratamento = Tratamento.Dispensa;
            dispensas++;
            ligados.Add(email.Id);
            if (o.DocumentoExigido is null or TipoAnexo.EmailDispensa)
            {
                o.PaginaAnexaId = email.Id;
            }
        }

        // 2. v0.8: páginas com dias escolhidos pela fiscalização ligam exatamente esses dias (qualquer tipo de documento,
        // porque a escolha é dela) e ficam fora do vínculo automático.
        foreach (var anexo in anexos.Where(a => a.TemDatasEscolhidas).OrderBy(a => a.PaginaInicial))
        {
            foreach (var o in ocorrencias.Where(o => o.ColaboradorId == anexo.ColaboradorId && o.DocumentoExigido is not null
                                                     && o.PaginaAnexaId is null && anexo.DatasEscolhidas!.Contains(o.DataInicio)))
            {
                o.PaginaAnexaId = anexo.Id;
                ligados.Add(anexo.Id);
            }
        }

        // 3. Documento exigido, por período contínuo, em três rodadas de preferência:
        //    (a) 3c-B: página com uma data completa (dd/mm/aaaa) do período escrita no texto;
        //    (b) página com uma data "dd/mm" do período (o critério solto do Conferidor);
        //    (c) qualquer página livre (a proximidade).
        // Assim uma página datada não é tomada, sem data, por um período anterior do mesmo colaborador.
        var periodos = ocorrencias
            .Where(o => o.DocumentoExigido is not null && o.PaginaAnexaId is null)
            .GroupBy(o => (o.ColaboradorId, Documento: o.DocumentoExigido!.Value))
            .SelectMany(g => Periodos(g).Select(p => (g.Key.ColaboradorId, g.Key.Documento, Ocorrencias: p)))
            .OrderBy(p => p.Ocorrencias[0].DataInicio)
            .ToList();
        var usados = new HashSet<Guid>();
        foreach (var preferencia in new[] { Preferencia.DataLida, Preferencia.DataNaPagina, Preferencia.Qualquer })
        {
            foreach (var (colaboradorId, documento, periodo) in periodos.Where(p => p.Ocorrencias[0].PaginaAnexaId is null))
            {
                var dias = periodo.Select(o => o.DataInicio).ToHashSet();
                var datas = dias.Select(DiaMes.De).ToHashSet();
                // 3c-C, B3: dentro da mesma rodada, a confirmada continua na frente; entre iguais, a página cujo tipo
                // DETECTADO bate com o documento exigido desempata (OrderBy é estável: depois, a ordem da página).
                var escolhido = (porDono.GetValueOrDefault(colaboradorId) ?? [])
                    .Where(a => !a.TemDatasEscolhidas && !usados.Contains(a.Id) && (a.Tipo is null || a.Tipo == documento))
                    .Where(a => preferencia switch
                    {
                        Preferencia.DataLida => a.DatasLidasNaPagina.Overlaps(dias),
                        Preferencia.DataNaPagina => a.Datas.Overlaps(datas),
                        _ => true,
                    })
                    .OrderByDescending(a => a.Confirmado)
                    .ThenByDescending(a => a.TipoDetectado == documento)
                    .FirstOrDefault();
                if (escolhido is null)
                {
                    continue;
                }

                usados.Add(escolhido.Id);
                ligados.Add(escolhido.Id);
                foreach (var o in periodo)
                {
                    o.PaginaAnexaId = escolhido.Id;
                }
            }
        }

        return new ResultadoVinculoAnexos(ligados, dispensas);
    }

    private enum Preferencia
    {
        DataLida,
        DataNaPagina,
        Qualquer,
    }

    /// <summary>Ocorrências em períodos contínuos: a próxima entra no período se vier até 3 dias depois da anterior.</summary>
    public static List<List<Ocorrencia>> Periodos(IEnumerable<Ocorrencia> ocorrencias)
    {
        var periodos = new List<List<Ocorrencia>>();
        foreach (var o in ocorrencias.OrderBy(o => o.DataInicio))
        {
            if (periodos.Count > 0 && o.DataInicio.DayNumber - periodos[^1][^1].DataFim.DayNumber <= FolgaMaximaDias)
            {
                periodos[^1].Add(o);
            }
            else
            {
                periodos.Add([o]);
            }
        }

        return periodos;
    }
}
