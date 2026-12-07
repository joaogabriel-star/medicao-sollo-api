using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Tests.Conferencia;

/// <summary>
/// Cartões FICTÍCIOS em memória para os testes da conferência. Mês padrão: novembro/2026 (1º = domingo; 02/11 Finados
/// numa segunda; 15/11 num domingo; 20/11 Consciência Negra numa sexta; 21 dias de semana).
/// </summary>
internal static class CenarioPonto
{
    public static readonly MesCompetencia Novembro = MesCompetencia.De(2026, 11);

    public static DateOnly Nov(int dia) => new(2026, 11, dia);

    public static bool FimDeSemana(DateOnly d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    /// <summary>Um dia do cartão. O tipo do dia segue a mesma regra do InterpretadorPonto.</summary>
    public static DiaLido Dia(
        DateOnly data, string? motivo = null, int batidas = 4, int? carga = 480,
        TipoCoberturaPonto? cobertura = null, string? nomeCobertura = null, int linha = 0)
    {
        var classificacao = OcorrenciasPonto.Classificar(motivo);
        var tipoDia = classificacao?.Categoria switch
        {
            CategoriaMotivo.Folga => TipoDiaPonto.FolgaEscala,
            CategoriaMotivo.Feriado => TipoDiaPonto.Feriado,
            _ when classificacao?.Tipo is not null => TipoDiaPonto.Ocorrencia,
            _ => batidas > 0 ? TipoDiaPonto.Normal : TipoDiaPonto.SemRegistro,
        };
        var horas = Enumerable.Range(0, batidas).Select(i => new BatidaLida(new TimeOnly(8 + i * 2, 0), false)).ToList();
        return new DiaLido(
            linha == 0 ? data.Day : linha, data, "SEG", "MCID", carga, horas, null, null, null, null, null,
            motivo, motivo, cobertura, nomeCobertura, tipoDia, classificacao?.Tipo);
    }

    /// <summary>Mês inteiro: dias de semana com 4 batidas, fim de semana com FOLGA ESCALA; <paramref name="trocar"/> muda dias.</summary>
    public static CartaoLido Cartao(int pagina, Func<DateOnly, DiaLido?>? trocar = null, MesCompetencia? mes = null)
    {
        var m = mes ?? Novembro;
        var dias = Enumerable.Range(0, m.DiasNoMes)
            .Select(i => m.PrimeiroDia.AddDays(i))
            .Select(d => trocar?.Invoke(d) ?? (FimDeSemana(d) ? Dia(d, "FOLGA ESCALA", batidas: 0, carga: null) : Dia(d)))
            .ToList();
        return new CartaoLido(
            pagina, LayoutCartao.Estendido, "COLABORADOR FICTICIO", null, null, $"{pagina:000}.000.000-XX", null, null, null,
            m.PrimeiroDia, m.UltimoDia, true, new RodapeLido(null, null, null, null, null), dias);
    }
}
