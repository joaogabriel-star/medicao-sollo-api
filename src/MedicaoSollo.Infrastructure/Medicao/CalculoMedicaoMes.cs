using System.Globalization;
using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Infrastructure.Medicao;

/// <summary>
/// O colaborador como a medição precisa. <see cref="ValorPosto"/> (E) e <see cref="Remuneracao"/> (F) são os valores do
/// CARGO (docs/04 4-B), nunca de pessoa; null = cargo sem valor cadastrado. <see cref="VaDia"/> (R) é o VA por dia do
/// CARGO e <see cref="VtGo"/> (V) o VT GO do cadastro do colaborador, null quando não é optante (docs/04 4-H, 16/12).
/// </summary>
public sealed record ColaboradorMedicao(
    Guid Id,
    string Nome,
    string? Matricula,
    string? Cargo,
    DateOnly? Admissao,
    DateOnly? Demissao,
    decimal? ValorPosto,
    decimal? Remuneracao,
    decimal? VaDia = null,
    decimal? VtGo = null);

/// <summary>Parâmetros do contrato (e, obsoletos desde a 4-H, do mês) que entram no cálculo.</summary>
/// <param name="VaDia">
/// Obsoleto (4-H): R vem do cargo (<see cref="ColaboradorMedicao.VaDia"/>). Só vale para colaborador sem VA do cargo;
/// a <see cref="ConsultaMedicao"/> passa 0 (o <c>/medicao/parametros</c> não entra mais na medição).
/// </param>
/// <param name="VtPorColaborador">
/// Obsoleto (4-H): V vem do cadastro (<see cref="ColaboradorMedicao.VtGo"/>). A <see cref="ConsultaMedicao"/> passa vazio.
/// </param>
public sealed record ParametrosCalculoMedicao(
    decimal VaDia,
    IReadOnlyDictionary<Guid, decimal> VtPorColaborador,
    decimal DivisorHoraDia,
    PercentuaisProvisao Percentuais);

/// <summary>
/// Uma linha da planilha gerada (A–AD). Dias em decimal (fração 0,5). <see cref="Valores"/> (P, glosa, T, Y e provisões,
/// já arredondados) é null quando o cargo não tem valor: a linha sai, com aviso, sem os valores.
/// <see cref="SaldoNegativoMinutos"/> é só informação (correção de 15/12): não entra em L, M, N nem P.
/// </summary>
public sealed record LinhaMedicaoGerada(
    ColaboradorMedicao Colaborador,
    int DiasNoMes,
    decimal DiasFaturados,
    decimal FaltaDias,
    decimal FaltaHoras,
    decimal FaltaMinutos,
    decimal CoberturaDias,
    decimal? VtGo,
    decimal? VaDia,
    decimal? VaDias,
    ValoresCalculados? Valores,
    int SaldoNegativoMinutos = 0)
{
    /// <summary>T = R × S a 2 casas; não depende do valor do cargo (null sem VA no mês).</summary>
    public decimal? VaTotal => VaDia is { } r ? CalculadoraMedicao.Arredondar(r * (VaDias ?? 0)) : null;

    /// <summary>
    /// docs/04 4-G: a glosa do posto em R$ = L × (E / D) líquida de O × (E / D), isto é (L − O) × E / D, a 2 casas (meio
    /// para longe do zero) no fim da conta. Null quando a linha não tem valores (cargo sem valor), como o <c>p</c>.
    /// </summary>
    public decimal? GlosaValor => Valores is null || Colaborador.ValorPosto is not { } e
        ? null
        : CalculadoraMedicao.Arredondar((FaltaDias - CoberturaDias) * e / DiasNoMes);
}

/// <summary>Aviso da prévia: código fixo e mensagem sem nome, CPF ou matrícula (só datas, contagens e nome de cargo).</summary>
public sealed record AvisoMedicao(string Codigo, Guid? ColaboradorId, string Mensagem);

/// <summary>O que cada dia confirmado da conferência soma em L e em O.</summary>
public sealed record ContribuicaoDia(decimal Falta, decimal Cobertura);

/// <summary>
/// Um dia TRABALHADO do ponto com saldo negativo (atraso ou saída antecipada). <see cref="Minutos"/> = o tamanho do
/// saldo (positivo: 25 = saldo de −0:25).
/// </summary>
public sealed record SaldoNegativoDia(Guid ColaboradorId, DateOnly Data, int Minutos);

/// <summary>
/// docs/04 4-F (M4), regra pura do cálculo por colaborador (fórmula da Q42, jornada 8,8 h):
/// <list type="bullet">
/// <item><b>K</b> = D (dias do mês), sempre cheio.</item>
/// <item><b>L</b> = soma, nos dias da conferência com decisão <c>Confirmado</c>, da falta que o dia geraria SEM a
/// cobertura (<see cref="Contribuicao"/>; fração 0,5 vale 0,5), mais os dias do mês fora do vínculo (depois da
/// demissão e, provisório, antes da admissão).</item>
/// <item><b>O</b> = a parte dessa falta que a cobertura confirmada apaga. Assim <c>L − O</c> é exatamente a glosa da
/// conferência (4-E): cobertura parcial glosa a diferença; dispensa conta como sem cobertura (O vazio).</item>
/// <item><b>M</b> e <b>N</b> = 0 (correção de 15/12, depois da comparação com novembro: a Sollo não desconta atraso
/// nem saída antecipada; substitui a decisão a). O saldo negativo dos dias <c>Trabalhado</c> do ponto dentro do vínculo,
/// sem compensar com extras, sem tolerância e sem os dias com registro de ausência <c>Confirmado</c>
/// (<see cref="MinutosDeFalta"/>), continua calculado só como informação em
/// <see cref="LinhaMedicaoGerada.SaldoNegativoMinutos"/>: não entra em L, M, N nem P.</item>
/// <item><b>R</b> = VA por dia do cargo (4-H; zero ou sem valor = VA vazio); <b>S</b> (provisório) = dias úteis
/// (segunda a sexta) do mês dentro do vínculo; <b>V</b> = VT GO do cadastro do optante (4-H). U e W vazios (Q42).</item>
/// <item><b>P</b>, <b>Y</b> e provisões pela <see cref="CalculadoraMedicao"/> (C01, C04, C05).</item>
/// </list>
/// <b>Arredondamento:</b> tudo em <c>decimal</c>, sem arredondar no meio; cada valor da linha (P, T, Y e cada provisão)
/// é arredondado a 2 casas, meio para longe do zero, no fim da sua conta; as provisões partem do Y sem arredondar; o
/// total provisionado é a soma das provisões SEM arredondar, arredondada só no fim (decisão de 16/12, como a Sollo);
/// totais do mês = soma das linhas arredondadas. Os dias
/// (K, L, O, S) não são arredondados (múltiplos de 0,5).
/// Dias pendentes ou devolvidos na conferência não entram em L nem em O.
/// </summary>
public static class CalculoMedicaoMes
{
    public const string AvisoCargoSemValor = "CARGO_SEM_VALOR";
    public const string AvisoSemCargo = "SEM_CARGO";
    public const string AvisoSemMatricula = "SEM_MATRICULA";
    public const string AvisoSemPonto = "SEM_PONTO";
    public const string AvisoMesSemPonto = "MES_SEM_PONTO";
    public const string AvisoPontoCoberturaPendente = "PONTO_COBERTURA_PENDENTE";
    public const string AvisoDiaDevolvido = "DIA_DEVOLVIDO";

    /// <summary>Um aviso só, no começo da lista, com o total de dias sem decisão (nome que o front supôs, 15/12).</summary>
    public const string AvisoDiasPendentes = "DIAS_PENDENTES";

    /// <summary>
    /// Saldo negativo do mês em minutos (só informação; M e N são 0): soma dos saldos negativos dos dias trabalhados do
    /// colaborador dentro do vínculo, menos os dias com registro de ausência <c>Confirmado</c> (na conferência daquele dia).
    /// </summary>
    public static int MinutosDeFalta(
        ColaboradorMedicao c, IEnumerable<SaldoNegativoDia> saldos, IEnumerable<DiaConferencia> dias)
    {
        var comRegistroConfirmado = dias
            .Where(d => d.Registros.Any(r => r.Status == StatusRegistroAusencia.Confirmado))
            .Select(d => d.Data)
            .ToHashSet();
        return saldos
            .Where(s => s.ColaboradorId == c.Id && s.Minutos > 0 && Ativo(c, s.Data) && !comRegistroConfirmado.Contains(s.Data))
            .Sum(s => s.Minutos);
    }

    /// <summary>
    /// Quem entra: o vínculo cruza o mês (admissão até o último dia, ou desconhecida; demissão a partir do dia 1, ou
    /// nenhuma). Uma linha por colaborador ("uma linha por posto").
    /// </summary>
    public static bool Entra(ColaboradorMedicao c, MesCompetencia mes) =>
        (c.Admissao is null || c.Admissao <= mes.UltimoDia) && (c.Demissao is null || c.Demissao >= mes.PrimeiroDia);

    /// <summary>
    /// A falta que o dia confirmado gera sem a cobertura, e quanto dela a cobertura apaga. A falta segue a glosa da 4-E
    /// (<see cref="ConferenciaDiaPonto.Glosa"/>): falta sem registro = 1; atestado médico = soma das frações dos atestados
    /// (até 1); dois meios comparecimentos = 1. "Sem a cobertura" = os mesmos registros com <c>cobertura = false</c>.
    /// Dia não confirmado = (0, 0).
    /// </summary>
    public static ContribuicaoDia Contribuicao(DiaConferencia dia)
    {
        if (dia.StatusDecisao != StatusConferencia.Confirmado)
        {
            return new ContribuicaoDia(0, 0);
        }

        var ponto = dia.Ponto is { } p ? new PontoDiaConferencia(p.Situacao, p.OcorrenciaTipo) : null;
        var resultado = dia.Avaliacao.Resultado;
        var semCobertura = dia.Registros.Select(r => r with { Cobertura = false }).ToList();
        var falta = Fracao(ponto, semCobertura, resultado);
        var comCobertura = Fracao(ponto, dia.Registros, resultado);
        return new ContribuicaoDia(falta, Math.Max(0, falta - comCobertura));
    }

    /// <summary>Quanto do dia a glosa da 4-E desconta (0, 0,5 ou 1).</summary>
    public static decimal Fracao(PontoDiaConferencia? ponto, IReadOnlyList<RegistroDiaConferencia> registros, ResultadoConferencia resultado)
    {
        var glosa = ConferenciaDiaPonto.Glosa(ponto, registros, resultado);
        if (!glosa.Gera)
        {
            return 0;
        }

        if (glosa.Motivo == ConferenciaDiaPonto.MotivoAtestadoMedico)
        {
            var atestados = registros
                .Where(r => !r.Cobertura && r.TipoDocumento == TipoDocumentoAusencia.AtestadoMedico)
                .Sum(r => r.Fracao);
            return Math.Min(1, atestados);
        }

        return 1; // falta sem justificativa, dois comparecimentos
    }

    /// <summary>Dias do mês fora do vínculo: antes da admissão e depois da demissão.</summary>
    public static int DiasForaDoVinculo(ColaboradorMedicao c, MesCompetencia mes)
    {
        var dias = 0;
        for (var data = mes.PrimeiroDia; data <= mes.UltimoDia; data = data.AddDays(1))
        {
            if (!Ativo(c, data))
            {
                dias++;
            }
        }

        return dias;
    }

    /// <summary>S provisório: segunda a sexta dentro do vínculo (feriados ainda não são descontados).</summary>
    public static int DiasUteisNoVinculo(ColaboradorMedicao c, MesCompetencia mes)
    {
        var dias = 0;
        for (var data = mes.PrimeiroDia; data <= mes.UltimoDia; data = data.AddDays(1))
        {
            if (Ativo(c, data) && data.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                dias++;
            }
        }

        return dias;
    }

    /// <summary>
    /// A linha de um colaborador. <paramref name="dias"/> = os dias DELE na conferência (todos os status; só os
    /// confirmados contam). Dias fora do vínculo na conferência são ignorados (já entram inteiros em L).
    /// <paramref name="saldos"/> = os saldos negativos do ponto (só informação, em <see cref="LinhaMedicaoGerada.SaldoNegativoMinutos"/>;
    /// os de outros colaboradores são ignorados). M e N saem 0.
    /// </summary>
    public static LinhaMedicaoGerada Linha(
        ColaboradorMedicao c, MesCompetencia mes, IEnumerable<DiaConferencia> dias, ParametrosCalculoMedicao parametros,
        IEnumerable<SaldoNegativoDia>? saldos = null)
    {
        var doColaborador = dias.ToList();
        decimal falta = DiasForaDoVinculo(c, mes);
        decimal cobertura = 0;
        foreach (var dia in doColaborador.Where(d => Ativo(c, d.Data)))
        {
            var contribuicao = Contribuicao(dia);
            falta += contribuicao.Falta;
            cobertura += contribuicao.Cobertura;
        }

        // Correção de 15/12: M e N = 0 (a Sollo não desconta atraso); o saldo negativo fica só como informação.
        var saldoNegativo = MinutosDeFalta(c, saldos ?? [], doColaborador);
        const decimal horas = 0;
        const decimal minutosRestantes = 0;

        var d = mes.DiasNoMes;
        decimal k = d;
        // 4-H: R do cargo e V do cadastro; os parâmetros do mês (obsoletos) só valem na falta deles.
        var r = c.VaDia ?? parametros.VaDia;
        decimal? vaDia = r > 0 ? r : null;
        decimal? vaDias = vaDia is null ? null : DiasUteisNoVinculo(c, mes);
        decimal? vt = c.VtGo ?? (parametros.VtPorColaborador.TryGetValue(c.Id, out var v) ? v : null);

        ValoresCalculados? valores = null;
        if (c.ValorPosto is { } e && c.Remuneracao is { } f)
        {
            valores = CalculadoraMedicao.Calcular(
                new EntradaCalculo(d, e, f, k, falta, horas, minutosRestantes, cobertura, vt ?? 0, vaDia ?? 0, vaDias ?? 0),
                parametros.DivisorHoraDia,
                parametros.Percentuais);
        }

        return new LinhaMedicaoGerada(c, d, k, falta, horas, minutosRestantes, cobertura, vt, vaDia, vaDias, valores, saldoNegativo);
    }

    /// <summary>
    /// As linhas do mês (por nome sem acento) e os avisos. <paramref name="conferencia"/> é a do mês inteiro;
    /// <paramref name="comPonto"/> = colaboradores com algum dia do ponto no mês; <paramref name="saldos"/> = os saldos
    /// negativos dos dias trabalhados do mês (só informação; M e N são 0).
    /// </summary>
    public static (IReadOnlyList<LinhaMedicaoGerada> Linhas, IReadOnlyList<AvisoMedicao> Avisos) Calcular(
        MesCompetencia mes,
        IEnumerable<ColaboradorMedicao> colaboradores,
        ConferenciaMes conferencia,
        IReadOnlySet<Guid> comPonto,
        ParametrosCalculoMedicao parametros,
        IReadOnlyList<SaldoNegativoDia>? saldos = null)
    {
        var diasPorColaborador = conferencia.Dias.ToLookup(d => d.ColaboradorId);
        var saldosPorColaborador = (saldos ?? []).ToLookup(s => s.ColaboradorId);
        var linhas = new List<LinhaMedicaoGerada>();
        var avisos = new List<AvisoMedicao>();
        if (conferencia.SemPonto)
        {
            avisos.Add(new AvisoMedicao(AvisoMesSemPonto, null,
                $"Não há ponto importado em {mes.Mes:D2}/{mes.Ano:D4}: as faltas não foram apuradas."));
        }

        var pendentes = conferencia.Dias.Count(d => d.Pendente);
        if (pendentes > 0)
        {
            avisos.Add(new AvisoMedicao(AvisoDiasPendentes, null, pendentes == 1
                ? "Falta 1 dia para decidir na conferência do ponto: ele não entra na falta."
                : $"Faltam {pendentes} dias para decidir na conferência do ponto: eles não entram na falta."));
        }

        foreach (var c in colaboradores.Where(c => Entra(c, mes))
                     .OrderBy(c => TextoNormalizado.Normalizar(c.Nome), StringComparer.Ordinal)
                     .ThenBy(c => c.Id))
        {
            var dias = diasPorColaborador[c.Id].ToList();
            linhas.Add(Linha(c, mes, dias, parametros, saldosPorColaborador[c.Id]));
            avisos.AddRange(AvisosDe(c, mes, dias, comPonto, conferencia.SemPonto));
        }

        return (linhas, avisos);
    }

    private static IEnumerable<AvisoMedicao> AvisosDe(
        ColaboradorMedicao c, MesCompetencia mes, IReadOnlyList<DiaConferencia> dias, IReadOnlySet<Guid> comPonto, bool mesSemPonto)
    {
        if (c.Cargo is null)
        {
            yield return new AvisoMedicao(AvisoSemCargo, c.Id, "Colaborador sem cargo no cadastro: a linha sai sem valores.");
        }
        else if (c.ValorPosto is null || c.Remuneracao is null)
        {
            yield return new AvisoMedicao(AvisoCargoSemValor, c.Id,
                $"O cargo {c.Cargo} não tem valor do posto e remuneração cadastrados: a linha sai sem valores.");
        }

        if (string.IsNullOrWhiteSpace(c.Matricula))
        {
            yield return new AvisoMedicao(AvisoSemMatricula, c.Id, "Colaborador sem matrícula no cadastro.");
        }

        if (!mesSemPonto && !comPonto.Contains(c.Id))
        {
            yield return new AvisoMedicao(AvisoSemPonto, c.Id,
                $"Nenhum dia do ponto de {mes.Mes:D2}/{mes.Ano:D4} para este colaborador: as faltas dele não foram apuradas.");
        }

        var noVinculo = dias.Where(d => Ativo(c, d.Data)).ToList();
        var devolvidos = noVinculo.Count(d => d.StatusDecisao == StatusConferencia.Devolvido);
        if (devolvidos > 0)
        {
            yield return new AvisoMedicao(AvisoDiaDevolvido, c.Id,
                $"{devolvidos} dia(s) devolvido(s) na conferência: não entram na falta.");
        }

        foreach (var dia in noVinculo.Where(d => d.StatusDecisao == StatusConferencia.Confirmado
                                                 && d.Registros.Any(r => r.PontoCoberturaPendente)))
        {
            yield return new AvisoMedicao(AvisoPontoCoberturaPendente, c.Id,
                $"Cobertura em {dia.Data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)} sem o ponto de quem cobriu (não glosa).");
        }
    }

    private static bool Ativo(ColaboradorMedicao c, DateOnly data) =>
        (c.Admissao is null || c.Admissao <= data) && (c.Demissao is null || data <= c.Demissao);
}
