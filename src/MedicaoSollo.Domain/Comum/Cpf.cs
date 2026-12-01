namespace MedicaoSollo.Domain.Comum;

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
}
