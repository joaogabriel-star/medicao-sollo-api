using System.Text;
using MedicaoSollo.Infrastructure;
using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Seed;

namespace MedicaoSollo.Api.Producao;

/// <summary>
/// "-- seed" no perfil Producao (D31), rodado da máquina do responsável, nunca na Railway: lê e valida o arquivo local de
/// usuários (caminho em <c>Producao:ArquivoUsuarios</c>, fora do Git e do OneDrive), aplica as migrations, grava o
/// marcador "producao", cria contrato, cargos e parâmetros e pede, sem eco, a senha de cada usuário que ainda não existe.
/// A tela mostra só a posição no arquivo e o perfil (nem nome nem e-mail), para a saída poder ser colada sem dado pessoal.
/// </summary>
public static class ComandoSeedProducao
{
    private const int TentativasPorSenha = 3;

    public static async Task<bool> ExecutarAsync(IServiceProvider services, IConfiguration configuracao, CancellationToken ct = default)
    {
        if (Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Rode o seed de produção num terminal interativo: as senhas são digitadas na hora.");
            return false;
        }

        IReadOnlyList<UsuarioProducao> usuarios;
        try
        {
            var caminho = configuracao[CadastroUsuarioProducao.ChaveArquivo];
            TravasProducao.ExigirCaminhoSeguro(caminho, TravasProducao.PastasOneDriveDaMaquina(), CadastroUsuarioProducao.ChaveArquivo);
            if (!File.Exists(caminho))
            {
                Console.Error.WriteLine($"O arquivo indicado em {CadastroUsuarioProducao.ChaveArquivo} não existe.");
                return false;
            }

            usuarios = CadastroUsuarioProducao.LerArquivo(await File.ReadAllTextAsync(caminho!, ct));
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"{ex.Message} Nada foi gravado.");
            return false;
        }

        Console.WriteLine($"Arquivo de usuários válido: {usuarios.Count} usuário(s). Aplicando migrations e seed...");
        var posicao = usuarios.Select((u, i) => (u, i)).ToDictionary(x => x.u.Email, x => x.i + 1);

        int criados, existentes;
        try
        {
            (criados, existentes) = await InicializacaoBanco.AplicarMigrationsESeedProducaoAsync(
                services, usuarios, u => PedirSenha($"Usuário {posicao[u.Email]} do arquivo (perfil {u.Perfil})"), ct);
        }
        catch (InvalidOperationException ex) // travas de ambiente e senha não definida; os usuários anteriores ficam
        {
            Console.Error.WriteLine(ex.Message);
            return false;
        }

        Console.WriteLine($"Seed de produção concluído: {criados} usuário(s) criado(s), {existentes} já existia(m).");
        return true;
    }

    /// <summary>Pede a senha duas vezes, sem eco; até 3 tentativas, senão interrompe (os usuários anteriores ficam gravados).</summary>
    private static string PedirSenha(string quem)
    {
        for (var tentativa = 1; tentativa <= TentativasPorSenha; tentativa++)
        {
            var senha = LerSenha($"{quem} - senha (mínimo de {CadastroUsuarioProducao.TamanhoMinimoSenha} caracteres): ");
            try
            {
                CadastroUsuarioProducao.ExigirSenhaValida(senha);
            }
            catch (InvalidOperationException ex)
            {
                Console.Error.WriteLine(ex.Message);
                continue;
            }

            if (senha == LerSenha($"{quem} - repita a senha: "))
            {
                return senha;
            }

            Console.Error.WriteLine("As senhas não conferem.");
        }

        throw new InvalidOperationException($"{quem}: senha não definida depois de {TentativasPorSenha} tentativas. Rode o seed de novo para continuar.");
    }

    /// <summary>Lê sem mostrar o que é digitado (nem asteriscos). Backspace apaga.</summary>
    private static string LerSenha(string rotulo)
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
