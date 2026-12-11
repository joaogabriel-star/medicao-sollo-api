using System.ComponentModel.DataAnnotations;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.1

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Senha);

public sealed record LoginResponse(string Token, DateTimeOffset ExpiraEm, UsuarioDto Usuario);

/// <param name="Papel">D35 (docs/04 seção 2, 10/12): papel derivado do perfil (<see cref="Papeis.De"/>).</param>
/// <param name="DeveTrocarSenha">
/// D35 (coordenação 11/12): true depois de senha temporária; enquanto true, só /auth/me e /auth/trocar-senha respondem
/// (as demais rotas dão 403 <c>TROCA_SENHA_OBRIGATORIA</c>).
/// </param>
public sealed record UsuarioDto(
    Guid Id, string Nome, string Email, Perfil Perfil, Papel Papel, IReadOnlyList<Guid> ContratoIds, bool DeveTrocarSenha);
