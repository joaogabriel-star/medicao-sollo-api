using System.ComponentModel.DataAnnotations;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.1

public sealed record LoginRequest(
    [Required, EmailAddress] string Email,
    [Required] string Senha);

public sealed record LoginResponse(string Token, DateTimeOffset ExpiraEm, UsuarioDto Usuario);

public sealed record UsuarioDto(Guid Id, string Nome, string Email, Perfil Perfil, IReadOnlyList<Guid> ContratoIds);
