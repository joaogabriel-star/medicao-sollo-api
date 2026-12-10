namespace MedicaoSollo.Tests;

/// <summary>
/// CPF FICTÍCIO para testes (etapa 3c, decisão 6 do passo 0): os dígitos verificadores são calculados a partir de 9
/// dígitos inventados pelo próprio teste; nunca se usa CPF de exemplo de documentação. A conta é a fórmula clássica
/// (11 − resto; 10 ou 11 viram 0), escrita aqui de forma independente da validação do domínio.
/// </summary>
internal static class CpfFicticio
{
    /// <summary>"901234567" → "901.234.567-DD", com os dois dígitos verificadores certos.</summary>
    public static string Gerar(string noveDigitos)
    {
        if (noveDigitos.Length != 9 || !noveDigitos.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("Informe exatamente 9 dígitos.", nameof(noveDigitos));
        }

        var d = noveDigitos.Select(c => c - '0').ToList();
        d.Add(Verificador(d));
        d.Add(Verificador(d));
        var s = string.Concat(d);
        return $"{s[..3]}.{s[3..6]}.{s[6..9]}-{s[9..]}";
    }

    /// <summary>O mesmo CPF com o último dígito trocado (dígito verificador errado).</summary>
    public static string ComDigitoErrado(string cpf)
    {
        var ultimo = cpf[^1] - '0';
        return cpf[..^1] + (char)('0' + (ultimo + 1) % 10);
    }

    public static string SoDigitos(string cpf) => new(cpf.Where(char.IsAsciiDigit).ToArray());

    private static int Verificador(IReadOnlyList<int> anteriores)
    {
        var peso = anteriores.Count + 1;
        var soma = anteriores.Sum(x => x * peso--);
        var dv = 11 - soma % 11;
        return dv >= 10 ? 0 : dv;
    }
}
