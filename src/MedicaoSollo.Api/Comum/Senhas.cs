using System.Security.Cryptography;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// D35 (docs/04, item 4): senha temporária gerada pelo servidor e regras da senha escolhida pelo usuário. A senha
/// temporária volta UMA vez na resposta e nunca vai para log, auditoria ou banco (só o hash).
/// </summary>
public static class Senhas
{
    /// <summary>docs/04: mínimo de 10 na troca. O máximo evita hash de texto gigante.</summary>
    public const int Minimo = 10;
    public const int Maximo = 128;

    /// <summary>14 caracteres de 55 possíveis (~81 bits). Sem 0/O, 1/l/I, para ditar ou digitar sem confusão.</summary>
    public const int TamanhoTemporaria = 14;
    private const string Alfabeto = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";

    public static string GerarTemporaria() => RandomNumberGenerator.GetString(Alfabeto, TamanhoTemporaria);

    /// <summary>Problema da nova senha, ou null se serve.</summary>
    public static string? ProblemaNovaSenha(string? nova, string? atual)
    {
        if (string.IsNullOrEmpty(nova) || nova.Length < Minimo)
        {
            return $"A nova senha precisa ter pelo menos {Minimo} caracteres.";
        }

        if (nova.Length > Maximo)
        {
            return $"A nova senha pode ter no máximo {Maximo} caracteres.";
        }

        if (nova.Trim().Length < Minimo)
        {
            return $"A nova senha precisa ter pelo menos {Minimo} caracteres além de espaços.";
        }

        return nova == atual ? "A nova senha precisa ser diferente da atual." : null;
    }
}

/// <summary>
/// D35 (docs/04): o contrato não pode ficar sem admin ativo. Bloqueia desativar o último admin ativo e tirar dele
/// o papel Admin. Puro.
/// </summary>
public static class RegraUltimoAdmin
{
    /// <param name="eraAdminAtivo">O alvo é hoje admin e está ativo.</param>
    /// <param name="continuaAdminAtivo">Depois da mudança, o alvo continua admin e ativo.</param>
    /// <param name="outrosAdminsAtivos">Admins ativos dos mesmos contratos, sem contar o alvo.</param>
    public static bool Bloqueia(bool eraAdminAtivo, bool continuaAdminAtivo, int outrosAdminsAtivos) =>
        eraAdminAtivo && !continuaAdminAtivo && outrosAdminsAtivos == 0;
}
