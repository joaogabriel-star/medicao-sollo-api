namespace MedicaoSollo.Domain.Comum;

/// <summary>
/// Similaridade de Jaro-Winkler, de 0 (nada em comum) a 1 (idênticos). Usada no vínculo da planilha com o
/// colaborador (docs/02 seção 3.5-A, corte 0,85, decidido em 04/12). Dá peso extra ao começo igual, o que
/// combina com nomes abreviados no fim ("ALFA FICTICIA DE T." × "ALFA FICTICIA DE TESTE").
/// Compare sempre textos já normalizados (<see cref="TextoNormalizado.Normalizar"/>).
/// </summary>
public static class JaroWinkler
{
    private const double FatorPrefixo = 0.1;
    private const int PrefixoMaximo = 4;

    public static double Similaridade(string a, string b)
    {
        if (a.Length == 0 && b.Length == 0)
        {
            return 1;
        }

        if (a.Length == 0 || b.Length == 0)
        {
            return 0;
        }

        var jaro = Jaro(a, b);
        var prefixo = 0;
        while (prefixo < Math.Min(PrefixoMaximo, Math.Min(a.Length, b.Length)) && a[prefixo] == b[prefixo])
        {
            prefixo++;
        }

        return jaro + (prefixo * FatorPrefixo * (1 - jaro));
    }

    private static double Jaro(string a, string b)
    {
        // Dois caracteres iguais "casam" se estiverem a no máximo esta distância um do outro.
        var janela = Math.Max(0, (Math.Max(a.Length, b.Length) / 2) - 1);
        var casouA = new bool[a.Length];
        var casouB = new bool[b.Length];

        var casamentos = 0;
        for (var i = 0; i < a.Length; i++)
        {
            var inicio = Math.Max(0, i - janela);
            var fim = Math.Min(b.Length - 1, i + janela);
            for (var j = inicio; j <= fim; j++)
            {
                if (casouB[j] || a[i] != b[j])
                {
                    continue;
                }

                casouA[i] = true;
                casouB[j] = true;
                casamentos++;
                break;
            }
        }

        if (casamentos == 0)
        {
            return 0;
        }

        // Transposições: caracteres que casaram, mas em ordem diferente (contadas pela metade).
        var foraDeOrdem = 0;
        var k = 0;
        for (var i = 0; i < a.Length; i++)
        {
            if (!casouA[i])
            {
                continue;
            }

            while (!casouB[k])
            {
                k++;
            }

            if (a[i] != b[k])
            {
                foraDeOrdem++;
            }

            k++;
        }

        double m = casamentos;
        return ((m / a.Length) + (m / b.Length) + ((m - (foraDeOrdem / 2.0)) / m)) / 3;
    }
}
