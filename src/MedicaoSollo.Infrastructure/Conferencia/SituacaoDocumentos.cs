using System.Globalization;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>"Outro documento" enviado avulso (ArquivoImportado do tipo Anexo) com colaborador, data e tipo.</summary>
public sealed record AnexoAvulso(Guid Id, Guid ColaboradorId, DateOnly Data, TipoAnexo? Tipo = null)
{
    /// <summary>
    /// Comprova o dia da ocorrência (coordenação, 09/12): mesmo colaborador, mesma data e tipo compatível (vazio ou igual
    /// ao exigido, a regra do <see cref="VinculadorAnexos"/>). No processamento, só a R08 usa: abono (R02) depende do
    /// e-mail virar dispensa e compensação (R04) do acordo, que seguem pelas páginas do PDF.
    /// </summary>
    public bool Comprova(Ocorrencia o, DateOnly data) =>
        ColaboradorId == o.ColaboradorId && Data == data &&
        o.DocumentoExigido is { } exigido && (Tipo is null || Tipo == exigido);
}

/// <summary>Um dia que exige documento, com a situação calculada na leitura (docs/02 3.5-A, v0.8).</summary>
public sealed record DiaDocumento(
    Guid ColaboradorId, DateOnly Data, TipoOcorrencia Tipo, decimal Fracao, TipoAnexo Documento,
    SituacaoDocumento Situacao, IReadOnlyList<Guid> PaginaAnexaIds, IReadOnlyList<Guid> AnexoIds);

/// <summary>
/// Etapa 3c, passo 4 (docs/02 3.5-A, <c>GET /documentos-por-colaborador</c>): situação de cada dia que exige documento,
/// <b>calculada na leitura</b>, para refletir as decisões da T03 sem reprocessar. Parte do vínculo feito no último
/// processamento (<see cref="Ocorrencia.PaginaAnexaId"/>, pelo tipo e pela proximidade) e aplica por cima o estado ATUAL
/// das páginas:
/// <list type="number">
/// <item>página CONFIRMADA do colaborador com <c>datas</c> que incluem o dia → <c>Comprovado</c> (a escolha da
/// fiscalização vale na hora);</item>
/// <item>a página ligada no processamento, se ainda for do colaborador, não estiver descartada e não tiver <c>datas</c>
/// que excluam o dia: confirmada → <c>Comprovado</c>; só sugerida → <c>Sugerido</c>;</item>
/// <item>compensação: qualquer página confirmada como <c>AcordoCompensacao</c> do colaborador comprova (mesmo critério
/// da R04);</item>
/// <item>"Outros documentos" (anexo avulso do colaborador com a data do dia e tipo compatível,
/// <see cref="AnexoAvulso.Comprova"/>; o mesmo critério da R08) → <c>Comprovado</c>;</item>
/// <item>nada disso → <c>SemDocumento</c>.</item>
/// </list>
/// Página confirmada SEM <c>datas</c> que o processamento não ligou a nenhum dia é ligada no próprio PUT
/// (<see cref="LigarAoConfirmar"/>, coordenação 09/12), com as datas escritas na página lidas do PDF só em memória.
/// </summary>
public static class SituacaoDocumentos
{
    /// <summary>
    /// O dia entra nos quadradinhos: a ocorrência exige documento. Abono (e-mail de dispensa) só quando ficou sem
    /// cobertura ou virou dispensa: abono coberto não precisa do e-mail (o mesmo filtro das regras de documento). Q33: só
    /// em dia que conta como ausência; abono de horas num dia com batidas não exige o e-mail.
    /// </summary>
    public static bool ExigeDocumento(Ocorrencia o) =>
        o.DocumentoExigido is { } documento &&
        (documento != TipoAnexo.EmailDispensa
         || (o.ContaComoAusencia && o.Tratamento is Tratamento.SemCobertura or Tratamento.Dispensa));

    /// <summary>Um item por (colaborador, dia), em ordem de colaborador e data.</summary>
    public static IReadOnlyList<DiaDocumento> Calcular(
        IEnumerable<Ocorrencia> ocorrencias, IReadOnlyCollection<PaginaAnexa> paginas, IEnumerable<AnexoAvulso>? avulsos = null)
    {
        var porId = paginas.ToDictionary(p => p.Id);
        var confirmadas = paginas
            .Where(p => p.Status == StatusVinculo.Confirmado && p.ColaboradorId is not null)
            .GroupBy(p => p.ColaboradorId!.Value)
            .ToDictionary(g => g.Key, g => g.OrderBy(p => p.PaginaInicial).ToList());
        var anexos = (avulsos ?? Enumerable.Empty<AnexoAvulso>()).ToLookup(a => (a.ColaboradorId, a.Data));
        List<Guid> AvulsosQueComprovam(Ocorrencia o, DateOnly data) =>
            anexos[(o.ColaboradorId, data)].Where(a => a.Comprova(o, data)).Select(a => a.Id).ToList();

        var porDia = new List<DiaDocumento>();
        foreach (var o in ocorrencias.Where(ExigeDocumento))
        {
            var doColaborador = confirmadas.GetValueOrDefault(o.ColaboradorId) ?? new List<PaginaAnexa>();
            for (var data = o.DataInicio; data <= o.DataFim; data = data.AddDays(1))
            {
                porDia.Add(Dia(o, data, porId, doColaborador, AvulsosQueComprovam(o, data)));
            }
        }

        // Duas ocorrências no mesmo dia viram um item: vale a pior situação; frações somadas até 1.
        return porDia
            .GroupBy(d => (d.ColaboradorId, d.Data))
            .Select(g =>
            {
                var pior = g.MaxBy(d => Gravidade(d.Situacao))!;
                return pior with
                {
                    Fracao = Math.Min(1m, g.Sum(d => d.Fracao)),
                    PaginaAnexaIds = g.SelectMany(d => d.PaginaAnexaIds).Distinct().ToList(),
                    AnexoIds = g.SelectMany(d => d.AnexoIds).Distinct().ToList(),
                };
            })
            .OrderBy(d => d.ColaboradorId)
            .ThenBy(d => d.Data)
            .ToList();
    }

    private static DiaDocumento Dia(
        Ocorrencia o, DateOnly data, IReadOnlyDictionary<Guid, PaginaAnexa> porId, List<PaginaAnexa> confirmadasDoColaborador,
        List<Guid> anexoIds)
    {
        var comprovam = new List<Guid>();
        var sugeridas = new List<Guid>();

        comprovam.AddRange(confirmadasDoColaborador.Where(p => p.Datas.Contains(data)).Select(p => p.Id));

        if (o.PaginaAnexaId is { } ligadaId && porId.TryGetValue(ligadaId, out var ligada) && LigacaoValida(ligada, o.ColaboradorId, data))
        {
            (ligada.Status == StatusVinculo.Confirmado ? comprovam : sugeridas).Add(ligada.Id);
        }

        if (o.DocumentoExigido == TipoAnexo.AcordoCompensacao)
        {
            comprovam.AddRange(confirmadasDoColaborador.Where(p => p.TipoAnexo == TipoAnexo.AcordoCompensacao).Select(p => p.Id));
        }

        var situacao = comprovam.Count > 0 || anexoIds.Count > 0 ? SituacaoDocumento.Comprovado
            : sugeridas.Count > 0 ? SituacaoDocumento.Sugerido
            : SituacaoDocumento.SemDocumento;
        return new DiaDocumento(
            o.ColaboradorId, data, o.Tipo, o.Fracao, o.DocumentoExigido!.Value, situacao,
            comprovam.Concat(sugeridas).Distinct().ToList(), anexoIds);
    }

    /// <summary>
    /// PUT sem <c>datas</c> (coordenação, 09/12): liga a página recém-confirmada aos dias do dono ainda sem documento
    /// válido, com o mesmo vínculo automático do processamento (<see cref="VinculadorAnexos.Ligar"/>: tipo compatível,
    /// primeiro o período com uma data escrita na página, senão o primeiro período livre; uma página, um período).
    /// Assim o dia vira <c>Comprovado</c> na hora, sem reprocessar. Não aplica a dispensa (muda a glosa: fica para o
    /// processamento). Nada muda se a página já estiver ligada a algum dia do dono, se tiver <c>datas</c> ou se não estiver
    /// confirmada. Devolve as ocorrências que passaram a apontar para ela.
    /// </summary>
    /// <param name="datasNaPagina">Datas escritas nas páginas do item (lidas do PDF no PUT, só em memória).</param>
    public static IReadOnlyList<Ocorrencia> LigarAoConfirmar(
        PaginaAnexa pagina, IReadOnlySet<DiaMes> datasNaPagina, IReadOnlyList<Ocorrencia> ocorrencias,
        IReadOnlyCollection<PaginaAnexa> paginas)
    {
        if (pagina.Status != StatusVinculo.Confirmado || pagina.ColaboradorId is not { } dono || pagina.Datas.Count > 0)
        {
            return [];
        }

        var porId = paginas.ToDictionary(p => p.Id);
        porId[pagina.Id] = pagina;
        var doDono = ocorrencias.Where(o => o.ColaboradorId == dono && o.DocumentoExigido is not null).ToList();
        if (doDono.Any(o => o.PaginaAnexaId == pagina.Id))
        {
            return []; // já ligada pelo processamento: uma página não é reaproveitada por outro período
        }

        bool TemDocumentoValido(Ocorrencia o) =>
            o.PaginaAnexaId is { } id && porId.TryGetValue(id, out var ligada) && LigacaoValida(ligada, dono, o.DataInicio);
        var livres = doDono.Where(o => !TemDocumentoValido(o)).ToList();
        var anteriores = livres.ToDictionary(o => o, o => o.PaginaAnexaId);
        foreach (var o in livres)
        {
            o.PaginaAnexaId = null;
        }

        var candidato = new AnexoCandidato(
            pagina.Id, pagina.PaginaInicial, dono, true, pagina.TipoAnexo, datasNaPagina, DatasLidas: pagina.DatasLidas.ToHashSet(),
            TipoDetectado: pagina.TipoDetectado);
        VinculadorAnexos.Ligar(livres, [candidato], aplicarDispensa: false);

        foreach (var o in livres.Where(o => o.PaginaAnexaId != pagina.Id))
        {
            o.PaginaAnexaId = anteriores[o]; // quem não foi ligado fica como estava
        }

        return livres.Where(o => o.PaginaAnexaId == pagina.Id).ToList();
    }

    /// <summary>A página ligada no processamento ainda vale para o dia: dono atual = colaborador, não descartada e sem datas que excluam o dia.</summary>
    private static bool LigacaoValida(PaginaAnexa p, Guid colaboradorId, DateOnly data) =>
        p.Status switch
        {
            StatusVinculo.Confirmado => p.ColaboradorId == colaboradorId && (p.Datas.Count == 0 || p.Datas.Contains(data)),
            StatusVinculo.Sugerido => p.ColaboradorSugeridoId == colaboradorId,
            _ => false,
        };

    private static int Gravidade(SituacaoDocumento s) => s switch
    {
        SituacaoDocumento.SemDocumento => 3,
        SituacaoDocumento.Sugerido => 2,
        SituacaoDocumento.Comprovado => 1,
        _ => 0,
    };

    /// <summary>
    /// <c>PaginaAnexaDto.datas</c>: os dias que a página comprova. Confirmada com <c>datas</c> → elas; confirmada sem →
    /// os dias que o processamento ligou a ela (do mesmo dono); sugerida, sem sugestão ou descartada → vazio.
    /// </summary>
    public static IReadOnlyDictionary<Guid, IReadOnlyList<DateOnly>> DatasComprovadas(
        IEnumerable<Ocorrencia> ocorrencias, IEnumerable<PaginaAnexa> paginas)
    {
        var ligadas = ocorrencias
            .Where(o => o.PaginaAnexaId is not null)
            .ToLookup(o => o.PaginaAnexaId!.Value);
        var resultado = new Dictionary<Guid, IReadOnlyList<DateOnly>>();
        foreach (var p in paginas.Where(p => p.Status == StatusVinculo.Confirmado))
        {
            resultado[p.Id] = p.Datas.Count > 0
                ? p.Datas.ToList()
                : ligadas[p.Id]
                    .Where(o => o.ColaboradorId == p.ColaboradorId)
                    .SelectMany(o => Enumerable.Range(0, o.DataFim.DayNumber - o.DataInicio.DayNumber + 1).Select(i => o.DataInicio.AddDays(i)))
                    .Distinct()
                    .Order()
                    .ToList();
        }

        return resultado;
    }

    // ------------------------------------------------------------------ resumo (sem nome)

    /// <summary>
    /// Frase pronta, sem nome: "3 dias de atestado no ponto (04, 05 e 06/11): 1 comprovado, 1 com página sugerida,
    /// 1 sem documento". Sem dia que exija documento: "Nenhum dia do ponto exige documento; 2 páginas anexas."
    /// </summary>
    public static string Resumo(IReadOnlyCollection<DiaDocumento> dias, int paginas)
    {
        if (dias.Count == 0)
        {
            return $"Nenhum dia do ponto exige documento; {paginas} {(paginas == 1 ? "página anexa" : "páginas anexas")}.";
        }

        var rotulos = dias.Select(d => Rotulo(d.Documento)).Distinct().ToList();
        var oQue = rotulos.Count == 1 && rotulos[0] is { } r
            ? $"{Dias(dias.Count)} de {r}"
            : dias.Count == 1 ? "1 dia que exige documento" : $"{dias.Count} dias que exigem documento";

        var partes = new List<string>();
        Somar(partes, dias.Count(d => d.Situacao == SituacaoDocumento.Comprovado), "comprovado", "comprovados");
        Somar(partes, dias.Count(d => d.Situacao == SituacaoDocumento.Sugerido), "com página sugerida", "com página sugerida");
        Somar(partes, dias.Count(d => d.Situacao == SituacaoDocumento.SemDocumento), "sem documento", "sem documento");

        return $"{oQue} no ponto ({ListaDias(dias.Select(d => d.Data))}): {string.Join(", ", partes)}";
    }

    private static string Dias(int n) => n == 1 ? "1 dia" : $"{n} dias";

    private static void Somar(List<string> partes, int n, string singular, string plural)
    {
        if (n > 0)
        {
            partes.Add($"{n} {(n == 1 ? singular : plural)}");
        }
    }

    /// <summary>Null = sem rótulo próprio (o resumo diz "que exige(m) documento").</summary>
    private static string? Rotulo(TipoAnexo documento) => documento switch
    {
        TipoAnexo.AtestadoMedico or TipoAnexo.AtestadoComparecimento or TipoAnexo.AtestadoAcompanhamento
            or TipoAnexo.AtestadoObito or TipoAnexo.DeclaracaoComparecimento => "atestado",
        TipoAnexo.EmailDispensa => "abono",
        TipoAnexo.AcordoCompensacao => "compensação",
        _ => null,
    };

    /// <summary>"04, 05 e 06/11" quando todos são do mesmo mês; senão "30/10 e 02/11".</summary>
    public static string ListaDias(IEnumerable<DateOnly> datas)
    {
        var ordenadas = datas.Distinct().Order().ToList();
        if (ordenadas.Count == 0)
        {
            return string.Empty;
        }

        var mesmoMes = ordenadas.All(d => d.Year == ordenadas[0].Year && d.Month == ordenadas[0].Month);
        var textos = ordenadas
            .Select((d, i) => mesmoMes && i < ordenadas.Count - 1
                ? d.ToString("dd", CultureInfo.InvariantCulture)
                : d.ToString("dd'/'MM", CultureInfo.InvariantCulture))
            .ToList();
        return textos.Count == 1 ? textos[0] : $"{string.Join(", ", textos.Take(textos.Count - 1))} e {textos[^1]}";
    }
}
