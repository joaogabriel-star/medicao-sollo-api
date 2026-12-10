using System.ComponentModel.DataAnnotations;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.1

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Senha);

public sealed record LoginResponse(string Token, DateTimeOffset ExpiraEm, UsuarioDto Usuario);

/// <param name="Papel">D35 (docs/04 seção 2, 10/12): papel derivado do perfil (<see cref="Papeis.De"/>).</param>
public sealed record UsuarioDto(Guid Id, string Nome, string Email, Perfil Perfil, Papel Papel, IReadOnlyList<Guid> ContratoIds);
