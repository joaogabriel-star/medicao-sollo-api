using System.Text;
using MedicaoSollo.Infrastructure.Seed;

namespace MedicaoSollo.Api.Producao;

/// <summary>Senha digitada no terminal dos comandos locais (seed de produção, redefinir-senha): sem eco, duas vezes.</summary>
public static class EntradaSenha
{
    private const int Tentativas = 3;

    /// <summary>Pede a senha duas vezes, sem eco; até 3 tentativas, senão lança <see cref="InvalidOperationException"/>.</summary>
    public static string Pedir(string quem, string seDesistir)
    {
        for (var tentativa = 1; tentativa <= Tentativas; tentativa++)
        {
            var senha = Ler($"{quem} - senha (mínimo de {CadastroUsuarioProducao.TamanhoMinimoSenha} caracteres): ");
            try
            {
                CadastroUsuarioProducao.ExigirSenhaValida(senha);
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine(ex.Message);
                continue;
            }

            if (senha == Ler($"{quem} - repita a senha: "))
            {
                return senha;
            }

            Console.Error.WriteLine("As senhas não conferem.");
        }

        throw new InvalidOperationException($"{quem}: senha não definida depois de {Tentativas} tentativas. {seDesistir}");
    }

    /// <summary>Lê sem mostrar o que é digitado (nem asteriscos). Backspace apaga.</summary>
    private static string Ler(string rotulo)
    {
        Console.Write(rotulo);
        var senha = new StringBuilder();
        while (true)
        {
            var tecla = Console.ReadKey(intercept: true);
            if (tecla.Key == ConsoleKey.Enter)
            {
                break;
            }

            if (tecla.Key == ConsoleKey.Backspace)
            {
                if (senha.Length > 0)
                {
                    senha.Length--;
                }

                continue;
            }

            if (!char.IsControl(tecla.KeyChar))
            {
                senha.Append(tecla.KeyChar);
            }
        }

        Console.WriteLine();
        return senha.ToString();
    }
}
