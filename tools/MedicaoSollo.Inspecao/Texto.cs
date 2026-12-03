using System.Globalization;
using System.Text;

namespace MedicaoSollo.Inspecao;

internal static class Texto
{
    /// <summary>Sem acentos, maiúsculas, espaços únicos. Só para comparar rótulos.</summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var decomposto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        var espacoAnterior = false;
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (!espacoAnterior && sb.Length > 0)
                {
                    sb.Append(' ');
                }

                espacoAnterior = true;
                continue;
            }

            sb.Append(char.ToUpperInvariant(c));
            espacoAnterior = false;
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// Normaliza e troca tudo o que não é letra ou dígito por espaço ("SILVA," → "SILVA").
    /// Serve para comparar nomes com o texto de uma página palavra a palavra.
    /// </summary>
    public static string Limpar(string? texto)
    {
        var normalizado = Normalizar(texto);
        var sb = new StringBuilder(normalizado.Length);
        foreach (var c in normalizado)
        {
            sb.Append(char.IsLetterOrDigit(c) ? c : ' ');
        }

        return Normalizar(sb.ToString());
    }

    /// <summary>"12, 15-18, 40" a partir de números ordenados.</summary>
    public static string Intervalos(IEnumerable<int> numeros)
    {
        var lista = numeros.Distinct().Order().ToList();
        if (lista.Count == 0)
        {
            return "(nenhum)";
        }

        var partes = new List<string>();
        var inicio = lista[0];
        var anterior = lista[0];
        foreach (var n in lista.Skip(1).Append(int.MinValue))
        {
            if (n == anterior + 1)
            {
                anterior = n;
                continue;
            }

            partes.Add(inicio == anterior ? $"{inicio}" : $"{inicio}-{anterior}");
            inicio = n;
            anterior = n;
        }

        return string.Join(", ", partes);
    }
}
