using System.Globalization;
using System.Text;

namespace MedicaoSollo.Domain.Comum;

/// <summary>
/// Normalização de textos que divergem entre as fontes (nome, cargo, matrícula), docs/01 seção 7.
/// </summary>
public static class TextoNormalizado
{
    /// <summary>Remove espaços nas pontas e colapsa espaços repetidos. Mantém acentos e caixa.</summary>
    public static string LimparEspacos(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
        {
            return string.Empty;
        }

        var partes = texto.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', partes);
    }

    /// <summary>
    /// Forma de comparação: sem acentos, em maiúsculas e com espaços colapsados.
    /// Ex.: "  Técnico  em secretariado " → "TECNICO EM SECRETARIADO".
    /// </summary>
    public static string Normalizar(string? texto)
    {
        var limpo = LimparEspacos(texto);
        if (limpo.Length == 0)
        {
            return limpo;
        }

        var decomposto = limpo.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(char.ToUpperInvariant(c));
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>
    /// Forma de comparação de NOMES de pessoa (docs/02 seção 3.5-A, item 1): <see cref="Normalizar"/> e, além disso,
    /// sem pontuação. Ponto, vírgula e hífen viram espaço; apóstrofo some ("D'ÁVILA" → "DAVILA").
    /// Ex.: "Alfa Fictícia-de Teste M." → "ALFA FICTICIA DE TESTE M".
    /// </summary>
    public static string NormalizarNome(string? nome)
    {
        var normalizado = Normalizar(nome);
        if (normalizado.Length == 0)
        {
            return normalizado;
        }

        var sb = new StringBuilder(normalizado.Length);
        foreach (var c in normalizado)
        {
            switch (c)
            {
                case '.' or ',' or '-':
                    sb.Append(' ');
                    break;
                case '\'' or '’' or '`' or '´':
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        return LimparEspacos(sb.ToString());
    }
}
