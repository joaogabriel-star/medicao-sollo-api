using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicaoSollo.Infrastructure.Seed;

/// <summary>Um usuário nomeado do arquivo local <c>usuarios-producao.json</c> (nunca no Git).</summary>
public sealed record UsuarioProducao(string Nome, string Email, Perfil Perfil);

/// <summary>
/// Usuários de produção (D31): lidos de um arquivo local, criados pelo seed rodado da máquina do responsável, com a senha
/// de cada um digitada na hora. A API na Railway não cria usuários. Usuário que já existe não é alterado (troca de senha é
/// outra funcionalidade). O log leva só id e perfil: nome e e-mail de pessoa real ficam fora dos logs.
/// </summary>
public sealed class CadastroUsuarioProducao(
    MedicaoSolloDbContext db,
    IPasswordHasher<Usuario> hasher,
    TimeProvider tempo,
    ILogger<CadastroUsuarioProducao> logger)
{
    /// <summary>Mais longa que a do seed de dev (8): pessoas reais, dados reais, API na internet.</summary>
    public const int TamanhoMinimoSenha = 12;

    /// <summary>Chave (user-secrets do seed ou variável) com o caminho completo do arquivo.</summary>
    public const string ChaveArquivo = "Producao:ArquivoUsuarios";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        // O arquivo é editado à mão: vírgula sobrando no fim e comentários não são erro.
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>Formato do arquivo, tudo anulável: campo ausente vira erro de validação, nunca um padrão (perfil 0 = Sollo).</summary>
    internal sealed record ItemArquivo(string? Nome, string? Email, Perfil? Perfil);

    /// <summary>
    /// Lê e valida o arquivo inteiro ANTES de qualquer senha ou gravação: lista não vazia, cada item válido e e-mails
    /// sem repetição. Mensagens dizem o item (1, 2, ...), nunca o conteúdo.
    /// </summary>
    public static IReadOnlyList<UsuarioProducao> LerArquivo(string json)
    {
        List<ItemArquivo?>? lidos;
        try
        {
            lidos = JsonSerializer.Deserialize<List<ItemArquivo?>>(json, Json);
        }
        catch (JsonException ex)
        {
            // Só a posição e o caminho do campo (ex.: $[2].perfil), nunca o texto do arquivo.
            var onde = ex.LineNumber is { } linha
                ? $" Problema na linha {linha + 1}, posição {(ex.BytePositionInLine ?? 0) + 1}" +
                  (string.IsNullOrEmpty(ex.Path) || ex.Path == "$" ? "." : $", campo {ex.Path}.")
                : string.Empty;
            throw new InvalidOperationException(
                "O arquivo de usuários não é um JSON válido no formato do usuarios-producao.example.json " +
                $"(lista de {{ nome, email, perfil }}).{onde} Perfis aceitos: {string.Join(", ", Enum.GetNames<Perfil>())}.");
        }

        if (lidos is null || lidos.Count == 0)
        {
            throw new InvalidOperationException("O arquivo de usuários está vazio.");
        }

        var usuarios = new List<UsuarioProducao>();
        for (var i = 0; i < lidos.Count; i++)
        {
            var item = lidos[i] ?? throw new InvalidOperationException($"Usuário {i + 1}: item vazio.");
            try
            {
                if (item.Perfil is not { } perfil)
                {
                    throw new InvalidOperationException("informe o perfil.");
                }

                ExigirValido(item.Nome, item.Email, perfil);
                usuarios.Add(new UsuarioProducao(item.Nome!.Trim(), Usuario.NormalizarEmail(item.Email!), perfil));
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"Usuário {i + 1}: {ex.Message}");
            }
        }

        var repetidos = usuarios.GroupBy(u => u.Email).Count(g => g.Count() > 1);
        if (repetidos > 0)
        {
            throw new InvalidOperationException($"O arquivo de usuários repete {repetidos} e-mail(s).");
        }

        return usuarios;
    }

    /// <summary>Regras de cada usuário. Mensagens sem repetir o que foi digitado.</summary>
    public static void ExigirValido(string? nome, string? email, Perfil perfil)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new InvalidOperationException("informe o nome.");
        }

        var normalizado = Usuario.NormalizarEmail(email ?? string.Empty);
        var arroba = normalizado.IndexOf('@');
        if (arroba <= 0 || arroba != normalizado.LastIndexOf('@') || arroba == normalizado.Length - 1 || normalizado.Contains(' '))
        {
            throw new InvalidOperationException("e-mail inválido.");
        }

        if (normalizado.EndsWith(TravasProducao.DominioTeste, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"e-mails {TravasProducao.DominioTeste} são do seed de desenvolvimento.");
        }

        if (!Enum.IsDefined(perfil))
        {
            throw new InvalidOperationException("perfil inválido.");
        }
    }

    public static void ExigirSenhaValida(string? senha)
    {
        if (string.IsNullOrWhiteSpace(senha) || senha.Length < TamanhoMinimoSenha)
        {
            throw new InvalidOperationException($"A senha precisa ter ao menos {TamanhoMinimoSenha} caracteres.");
        }
    }

    /// <summary>
    /// Cria os usuários que ainda não existem, com acesso ao contrato do seed. <paramref name="senhaDe"/> só é chamado
    /// para quem vai ser criado (quem já existe não precisa digitar). Devolve quantos foram criados e quantos já existiam.
    /// </summary>
    public async Task<(int Criados, int Existentes)> CriarFaltantesAsync(
        IReadOnlyList<UsuarioProducao> usuarios, Func<UsuarioProducao, string> senhaDe, CancellationToken ct = default)
    {
        var contrato = await db.Contratos.SingleOrDefaultAsync(c => c.Numero == DadosSeed.NumeroContrato, ct)
            ?? throw new InvalidOperationException("O contrato ainda não existe neste banco. Rode o seed antes.");

        var emails = usuarios.Select(u => u.Email).ToList();
        var existentes = (await db.Usuarios.Where(u => emails.Contains(u.Email)).Select(u => u.Email).ToListAsync(ct)).ToHashSet();

        var criados = 0;
        foreach (var dados in usuarios.Where(u => !existentes.Contains(u.Email)))
        {
            var senha = senhaDe(dados);
            ExigirSenhaValida(senha);

            var usuario = new Usuario(dados.Nome, dados.Email, dados.Perfil, tempo.GetUtcNow());
            usuario.DefinirSenhaHash(hasher.HashPassword(usuario, senha));
            usuario.ConcederAcesso(contrato.Id);
            db.Usuarios.Add(usuario);
            await db.SaveChangesAsync(ct); // um por vez: se o próximo falhar, os anteriores ficam

            logger.LogInformation("Usuário de produção criado: {UsuarioId}, perfil {Perfil}.", usuario.Id, usuario.Perfil);
            criados++;
        }

        return (criados, existentes.Count);
    }
}
