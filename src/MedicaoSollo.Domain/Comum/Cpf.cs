namespace MedicaoSollo.Domain.Comum;

/// <summary>Por que um CPF digitado foi recusado (docs/02 3.5-A, <c>cadastrar-colaborador</c>: 400).</summary>
public enum ProblemaCpf
{
    Nenhum,
    Tamanho,
    TodosIguais,
    DigitoVerificador,
}

public static class Cpf
{
    /// <summary>
    /// Máscara do CPF na resposta da API: os 2 últimos caracteres viram "XX" (D8).
    /// No protótipo a base já é anonimizada, então isto é só uma defesa extra.
    /// O contrato usa "cpfMascarado" para que a troca por dados reais não mude os DTOs.
    /// </summary>
    public static string Mascarar(string? cpf)
    {
        if (string.IsNullOrEmpty(cpf) || cpf.Length < 2)
        {
            return cpf ?? string.Empty;
        }

        return cpf[..^2] + "XX";
    }

    /// <summary>Só os dígitos ("123.456.789-09" → "12345678909"). Pontos, hífen e espaços são aceitos na digitação.</summary>
    public static string Digitos(string? texto) => new((texto ?? string.Empty).Where(char.IsAsciiDigit).ToArray());

    /// <summary>
    /// Confere o CPF digitado: 11 dígitos (pontuação é ignorada; qualquer outro caractere conta como erro de tamanho),
    /// não todos iguais e com os 2 dígitos verificadores certos.
    /// </summary>
    public static ProblemaCpf Validar(string? texto)
    {
        var semPontuacao = (texto ?? string.Empty).Where(c => c is not ('.' or '-' or ' ')).ToArray();
        if (semPontuacao.Length != 11 || !semPontuacao.All(char.IsAsciiDigit))
        {
            return ProblemaCpf.Tamanho;
        }

        var d = semPontuacao.Select(c => c - '0').ToArray();
        if (d.All(x => x == d[0]))
        {
            return ProblemaCpf.TodosIguais;
        }

        return d[9] == DigitoVerificador(d, 9) && d[10] == DigitoVerificador(d, 10)
            ? ProblemaCpf.Nenhum
            : ProblemaCpf.DigitoVerificador;
    }

    /// <summary>
    /// Dígito verificador da posição <paramref name="posicao"/> (9 ou 10), a partir dos dígitos anteriores: pesos de
    /// posicao + 1 até 2, resto da soma × 10 por 11, e 10 vira 0.
    /// </summary>
    public static int DigitoVerificador(IReadOnlyList<int> digitos, int posicao)
    {
        var soma = 0;
        for (var i = 0; i < posicao; i++)
        {
            soma += digitos[i] * (posicao + 1 - i);
        }

        var resto = soma * 10 % 11;
        return resto == 10 ? 0 : resto;
    }

    /// <summary>"12345678909" → "123.456.789-09", o formato em que o CPF do cartão é gravado no cadastro.</summary>
    public static string Formatar(string digitos) =>
        digitos.Length == 11 ? $"{digitos[..3]}.{digitos[3..6]}.{digitos[6..9]}-{digitos[9..]}" : digitos;
}
