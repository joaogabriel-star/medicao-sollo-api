using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// D35 (docs/04 seção 4, item 4): administração de usuários. O nome em C# é UsuarioAdminDto porque o UsuarioDto do
// login (docs/02 3.1) continua existindo; no JSON, os campos são os do UsuarioDto do docs/04.

/// <param name="Papel">Só Admin, Fiscalizacao ou Preposta (os papéis que a tela gerencia).</param>
public sealed record UsuarioAdminDto(Guid Id, string Nome, string Email, Papel Papel, bool Ativo, bool DeveTrocarSenha);

/// <summary>POST /usuarios. Campos anuláveis para o 400 dizer qual falta.</summary>
public sealed record CriarUsuarioRequest(string? Nome, string? Email, Papel? Papel);

/// <summary>PUT /usuarios/{id}: só o que vier muda (campo ausente ou null = mantém).</summary>
public sealed record AtualizarUsuarioRequest(string? Nome, Papel? Papel, bool? Ativo);

/// <summary>
/// Resposta do POST /usuarios (201) e do POST /usuarios/{id}/redefinir-senha (200): os campos do usuário e a
/// <c>senhaTemporaria</c> no mesmo nível (coordenação 11/12, item 8). A senha aparece só aqui, uma vez (resposta com
/// <c>Cache-Control: no-store</c>).
/// </summary>
public sealed record UsuarioComSenhaTemporariaDto(
    Guid Id, string Nome, string Email, Papel Papel, bool Ativo, bool DeveTrocarSenha, string SenhaTemporaria)
{
    public static UsuarioComSenhaTemporariaDto De(UsuarioAdminDto u, string senhaTemporaria) =>
        new(u.Id, u.Nome, u.Email, u.Papel, u.Ativo, u.DeveTrocarSenha, senhaTemporaria);
}

/// <summary>POST /auth/trocar-senha.</summary>
public sealed record TrocarSenhaRequest(string? SenhaAtual, string? NovaSenha);
