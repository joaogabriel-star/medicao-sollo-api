using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Seed;

namespace MedicaoSollo.Api.Producao;

/// <summary>
/// "-- redefinir-senha &lt;email&gt;" (D31): troca a senha de um usuário sem tela, rodado da máquina do responsável.
/// No perfil Producao lê o mesmo cofre do seed. Confere o marcador do banco antes, pede a nova senha sem eco (duas vezes)
/// e grava LogAcesso. A tela nunca repete o e-mail nem o nome: só o perfil.
/// </summary>
public static class ComandoRedefinirSenha
{
    public const string Nome = "redefinir-senha";

    /// <summary>O argumento logo depois de "redefinir-senha", se houver.</summary>
    public static string? EmailDosArgumentos(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], Nome, StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1];
            }
        }

        return null;
    }

    public static async Task<bool> ExecutarAsync(IServiceProvider services, string? email, bool producao, CancellationToken ct = default)
    {
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Rode num terminal interativo: a senha é digitada na hora.");
            return false;
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            Console.Error.WriteLine($"Informe o e-mail: -- {Nome} <email>");
            return false;
        }

        try
        {
            // Mesma trava de quem sobe a API: Producao só abre o banco marcado "producao" (e vice-versa).
            await TravasMarcador.VerificarAoSubirAsync(services, producao, ct);

            await using var escopo = services.CreateAsyncScope();
            var redefinicao = escopo.ServiceProvider.GetRequiredService<RedefinicaoSenha>();
            var usuario = await redefinicao.AcharAsync(email, ct);
            if (usuario is null)
            {
                Console.Error.WriteLine("Nenhum usuário ativo com este e-mail. Nada foi alterado.");
                return false;
            }

            Console.WriteLine($"Usuário encontrado (perfil {usuario.Perfil}).");
            var senha = EntradaSenha.Pedir("Nova senha", "Rode o comando de novo.");
            await redefinicao.RedefinirAsync(usuario, senha, Environment.UserName, ct);
        }
        catch (InvalidOperationException ex) // travas de ambiente, senha recusada ou igual à atual
        {
            Console.Error.WriteLine($"{ex.Message} Nada foi alterado.");
            return false;
        }

        Console.WriteLine("Senha redefinida e registrada no log de acesso.");
        return true;
    }
}
