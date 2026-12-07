using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Semelhança de nomes do Conferidor (nameSim, docs/03): compara sem espaços e sem pontuação; nome truncado com 10 ou
/// mais letras que é começo do outro vale 0,95 (o "Cob.:" do titular vem truncado); senão 1 − Levenshtein / maior tamanho.
/// </summary>
public static class SemelhancaNome
{
    /// <summary>Corte do Conferidor para achar o cartão de quem cobriu e o titular do "Sub.:".</summary>
    public const double Minima = 0.88;

    public static double Calcular(string? a, string? b)
    {
        var x = Compactar(a);
        var y = Compactar(b);
        if (x.Length == 0 || y.Length == 0)
        {
            return 0;
        }

        if (x == y)
        {
            return 1;
        }

        var (curto, longo) = x.Length < y.Length ? (x, y) : (y, x);
        if (curto.Length >= 10 && longo.StartsWith(curto, StringComparison.Ordinal))
        {
            return 0.95;
        }

        return 1 - (double)Levenshtein(x, y) / Math.Max(x.Length, y.Length);
    }

    /// <summary>Normalizado (sem acentos, maiúsculas) e só com letras e dígitos.</summary>
    public static string Compactar(string? nome) =>
        new(TextoNormalizado.Normalizar(nome ?? string.Empty).Where(char.IsLetterOrDigit).ToArray());

    private static int Levenshtein(string a, string b)
    {
        var anterior = Enumerable.Range(0, b.Length + 1).ToArray();
        var atual = new int[b.Length + 1];
        for (var i = 1; i <= a.Length; i++)
        {
            atual[0] = i;
            for (var j = 1; j <= b.Length; j++)
            {
                var custo = a[i - 1] == b[j - 1] ? 0 : 1;
                atual[j] = Math.Min(Math.Min(anterior[j] + 1, atual[j - 1] + 1), anterior[j - 1] + custo);
            }

            (anterior, atual) = (atual, anterior);
        }

        return anterior[b.Length];
    }
}
