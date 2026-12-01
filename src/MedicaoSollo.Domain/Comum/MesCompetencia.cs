using System.Globalization;

namespace MedicaoSollo.Domain.Comum;

/// <summary>Mês de referência no formato "AAAA-MM" (docs/02 seção 1).</summary>
public readonly record struct MesCompetencia : IComparable<MesCompetencia>
{
    private MesCompetencia(int ano, int mes)
    {
        Ano = ano;
        Mes = mes;
    }

    public int Ano { get; }
    public int Mes { get; }

    public int DiasNoMes => DateTime.DaysInMonth(Ano, Mes);
    public DateOnly PrimeiroDia => new(Ano, Mes, 1);
    public DateOnly UltimoDia => new(Ano, Mes, DiasNoMes);

    public static MesCompetencia De(int ano, int mes)
    {
        if (ano is < 2000 or > 2100 || mes is < 1 or > 12)
        {
            throw new ExcecaoDominio($"Mês de competência inválido: {ano}-{mes}.");
        }

        return new MesCompetencia(ano, mes);
    }

    public static bool TryParse(string? texto, out MesCompetencia mes)
    {
        mes = default;
        if (texto is null || texto.Length != 7 || texto[4] != '-')
        {
            return false;
        }

        if (!int.TryParse(texto.AsSpan(0, 4), NumberStyles.None, CultureInfo.InvariantCulture, out var ano) ||
            !int.TryParse(texto.AsSpan(5, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var m))
        {
            return false;
        }

        if (ano is < 2000 or > 2100 || m is < 1 or > 12)
        {
            return false;
        }

        mes = new MesCompetencia(ano, m);
        return true;
    }

    public static MesCompetencia Parse(string texto) =>
        TryParse(texto, out var mes)
            ? mes
            : throw new ExcecaoDominio($"Mês '{texto}' inválido. Use o formato AAAA-MM, por exemplo 2026-09.");

    public int CompareTo(MesCompetencia outro) => (Ano, Mes).CompareTo((outro.Ano, outro.Mes));

    public static bool operator <(MesCompetencia a, MesCompetencia b) => a.CompareTo(b) < 0;
    public static bool operator >(MesCompetencia a, MesCompetencia b) => a.CompareTo(b) > 0;
    public static bool operator <=(MesCompetencia a, MesCompetencia b) => a.CompareTo(b) <= 0;
    public static bool operator >=(MesCompetencia a, MesCompetencia b) => a.CompareTo(b) >= 0;

    public override string ToString() => $"{Ano:D4}-{Mes:D2}";
}
