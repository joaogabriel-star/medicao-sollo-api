using System.Globalization;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Conferencia.Regras;
using MedicaoSollo.Infrastructure.Pendencias;

namespace MedicaoSollo.Infrastructure.Saidas;

/// <summary>O colaborador como o ofício e o relatório mostram (nome e matrícula vão no documento, nunca no log).</summary>
public sealed record ColaboradorSaida(Guid Id, string Nome, string? Matricula, string? Cargo);

/// <summary>A pendência como as saídas precisam.</summary>
public sealed record PendenciaSaida(
    Guid Id,
    RegraId Regra,
    StatusPendencia Status,
    int Secao,
    Guid? ColaboradorId,
    IReadOnlyList<DateOnly> Datas,
    string Titulo,
    string Texto,
    int? LinhaPlanilha);

/// <summary>Um item do ofício: uma ou mais pendências (os dias do mesmo colaborador e da mesma origem juntos).</summary>
public sealed record ItemOficio(
    IReadOnlyList<Guid> PendenciaIds,
    RegraId Regra,
    ColaboradorSaida? Colaborador,
    IReadOnlyList<DateOnly> Datas,
    string Titulo,
    string Texto);

public sealed record SecaoOficioSaida(int Numero, string Titulo, IReadOnlyList<ItemOficio> Itens);

public sealed record ConteudoOficio(MesCompetencia Mes, string NumeroContrato, IReadOnlyList<SecaoOficioSaida> Secoes)
{
    public int TotalItens => Secoes.Sum(s => s.Itens.Count);
}

/// <summary>Uma linha do relatório de pendências.</summary>
public sealed record LinhaRelatorio(IReadOnlyList<DateOnly> Datas, string Titulo, int Secao, StatusPendencia Status);

/// <summary>As pendências de um colaborador no relatório ("Relação SOLLO"). Sem colaborador = pendência geral.</summary>
public sealed record GrupoRelatorio(ColaboradorSaida? Colaborador, IReadOnlyList<LinhaRelatorio> Linhas);

public sealed record ConteudoRelatorio(MesCompetencia Mes, string NumeroContrato, IReadOnlyList<GrupoRelatorio> Grupos);

/// <summary>
/// docs/04 4-G, Etapa 5 (T08). Regra pura do conteúdo do ofício e do relatório; o docx é do <see cref="DocxSaidas"/>, a
/// prévia em JSON usa o mesmo <see cref="ConteudoOficio"/>.
/// <list type="bullet">
/// <item>Entram só as pendências do fluxo novo (<see cref="RegrasFluxoMensal"/>) e as manuais criadas pelo
/// <c>POST /competencias/{id}/pendencias</c> (sem linha da planilha). As do fluxo antigo (R01 a R30, e as observações
/// da planilha) ficam fora.</item>
/// <item>Ofício: só <c>Aberta</c>, nas seções 1 a 4 (só as que têm item), na estrutura do Ofício 33. Os dias do mesmo
/// colaborador e da mesma origem viram um item, com o texto padrão refeito com a lista de datas; registro devolvido,
/// ponto da cobertura, anotação e manual ficam um por pendência.</item>
/// <item>Relatório: tudo menos <c>ResolvidaPorReprocessamento</c>, por colaborador, com a situação.</item>
/// <item>Ordem: colaborador (nome sem acento; sem colaborador no fim), primeira data, regra.</item>
/// </list>
/// </summary>
public static class MontagemOficio
{
    /// <summary>Títulos da docs/02 3.8 (estrutura do Ofício 33).</summary>
    public static string TituloSecao(int numero) => numero switch
    {
        1 => "Desvio de função / requisito na cobertura",
        2 => "Complementação de documentação comprobatória",
        3 => "Ausência de cobertura nos postos",
        4 => "Saldo de horas e ausência de intervalo",
        _ => throw new ArgumentOutOfRangeException(nameof(numero), numero, "As seções do ofício vão de 1 a 4."),
    };

    /// <summary>O que entra nas saídas do fluxo novo: as regras do fluxo novo e as manuais sem linha da planilha.</summary>
    public static bool DoFluxoNovo(RegraId regra, int? linhaPlanilha) =>
        RegrasFluxoMensal.Automatica(regra) || (regra == RegraId.Manual && linhaPlanilha is null);

    private static bool Agrupavel(RegraId regra) => regra is
        RegraId.OcorrenciaSemRegistro or RegraId.FaltaSemJustificativa or RegraId.AtestadoMedico or RegraId.DoisComparecimentos;

    public static ConteudoOficio Oficio(
        MesCompetencia mes, string numeroContrato, IReadOnlyList<PendenciaSaida> pendencias,
        IReadOnlyDictionary<Guid, ColaboradorSaida> colaboradores)
    {
        var abertas = pendencias.Where(p => p.Status == StatusPendencia.Aberta && DoFluxoNovo(p.Regra, p.LinhaPlanilha)).ToList();
        var secoes = new List<SecaoOficioSaida>();
        foreach (var numero in Enumerable.Range(1, 4))
        {
            var daSecao = abertas.Where(p => p.Secao == numero).ToList();
            if (daSecao.Count == 0)
            {
                continue;
            }

            var itens = daSecao
                .GroupBy(p => Agrupavel(p.Regra) && p.ColaboradorId is not null
                    ? $"{p.Regra}|{p.ColaboradorId}"
                    : $"pendencia|{p.Id}")
                .Select(g => Item(g.ToList(), colaboradores))
                .ToList();
            secoes.Add(new SecaoOficioSaida(numero, TituloSecao(numero), Ordenar(itens, i => i.Colaborador, i => i.Datas, i => i.Regra)));
        }

        return new ConteudoOficio(mes, numeroContrato, secoes);
    }

    public static ConteudoRelatorio Relatorio(
        MesCompetencia mes, string numeroContrato, IReadOnlyList<PendenciaSaida> pendencias,
        IReadOnlyDictionary<Guid, ColaboradorSaida> colaboradores)
    {
        var grupos = pendencias
            .Where(p => p.Status != StatusPendencia.ResolvidaPorReprocessamento && DoFluxoNovo(p.Regra, p.LinhaPlanilha))
            .GroupBy(p => p.ColaboradorId)
            .Select(g => new GrupoRelatorio(
                g.Key is { } id ? colaboradores.GetValueOrDefault(id) : null,
                g.OrderBy(p => p.Datas.Count == 0 ? DateOnly.MaxValue : p.Datas.Min())
                    .ThenBy(p => p.Secao)
                    .ThenBy(p => p.Regra)
                    .Select(p => new LinhaRelatorio(p.Datas.Order().ToList(), p.Titulo, p.Secao, p.Status))
                    .ToList()))
            .ToList();
        return new ConteudoRelatorio(
            mes,
            numeroContrato,
            grupos.OrderBy(g => g.Colaborador is null)
                .ThenBy(g => g.Colaborador is null ? string.Empty : TextoNormalizado.Normalizar(g.Colaborador.Nome), StringComparer.Ordinal)
                .ThenBy(g => g.Colaborador?.Id)
                .ToList());
    }

    /// <summary>Situação em português, para o relatório.</summary>
    public static string Situacao(StatusPendencia status) => status switch
    {
        StatusPendencia.Aberta => "Aberta",
        StatusPendencia.Respondida => "Respondida",
        StatusPendencia.Sanada => "Sanada",
        StatusPendencia.Mantida => "Mantida",
        StatusPendencia.AceitaPelaFiscalizacao => "Aceita pela fiscalização",
        StatusPendencia.ResolvidaPorReprocessamento => "Resolvida",
        _ => status.ToString(),
    };

    /// <summary>"novembro de 2026".</summary>
    public static string MesPorExtenso(MesCompetencia mes) =>
        $"{CultureInfo.GetCultureInfo("pt-BR").DateTimeFormat.GetMonthName(mes.Mes)} de {mes.Ano}";

    /// <summary>"03/11/2026, 04/11/2026 e 05/11/2026" (vazio sem datas).</summary>
    public static string Datas(IReadOnlyList<DateOnly> datas) => TextoPendencia.Lista(datas.Distinct().Order().ToList());

    private static ItemOficio Item(List<PendenciaSaida> grupo, IReadOnlyDictionary<Guid, ColaboradorSaida> colaboradores)
    {
        var primeira = grupo[0];
        var colaborador = primeira.ColaboradorId is { } id ? colaboradores.GetValueOrDefault(id) : null;
        var datas = grupo.SelectMany(p => p.Datas).Distinct().Order().ToList();
        var texto = grupo.Count > 1 && Agrupavel(primeira.Regra) ? TextosPendenciaMes.Texto(primeira.Regra, datas) : primeira.Texto;
        return new ItemOficio(grupo.Select(p => p.Id).ToList(), primeira.Regra, colaborador, datas, primeira.Titulo, texto);
    }

    private static List<T> Ordenar<T>(
        IEnumerable<T> itens, Func<T, ColaboradorSaida?> colaborador, Func<T, IReadOnlyList<DateOnly>> datas, Func<T, RegraId> regra) =>
        itens.OrderBy(i => colaborador(i) is null)
            .ThenBy(i => colaborador(i) is { } c ? TextoNormalizado.Normalizar(c.Nome) : string.Empty, StringComparer.Ordinal)
            .ThenBy(i => colaborador(i)?.Id)
            .ThenBy(i => datas(i).Count == 0 ? DateOnly.MaxValue : datas(i)[0])
            .ThenBy(regra)
            .ToList();
}
