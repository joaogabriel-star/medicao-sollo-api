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

    /// <summary>Senha sem eco; se desistir, os usuários anteriores ficam gravados.</summary>
    private static string PedirSenha(string quem) =>
        EntradaSenha.Pedir(quem, "Rode o seed de novo para continuar.");
}
