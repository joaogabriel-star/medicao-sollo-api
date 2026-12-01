using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Dtos;

// docs/02 seção 3.12

public sealed record LogAcessoDto(
    Guid Id,
    string Usuario,
    Perfil Perfil,
    string Acao,
    string Entidade,
    string? EntidadeId,
    string? Finalidade,
    string Ip,
    DateTimeOffset Em);
