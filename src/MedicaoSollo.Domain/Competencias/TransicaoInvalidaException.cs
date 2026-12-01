using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Competencias;

/// <summary>A ação não é permitida para o status atual e o perfil. A API responde 409.</summary>
public sealed class TransicaoInvalidaException(StatusCompetencia status, Perfil perfil, AcaoCompetencia acao)
    : ExcecaoDominio($"A ação '{acao.ParaCodigo()}' não é permitida para o perfil {perfil} com a competência em {status}.")
{
    public StatusCompetencia Status { get; } = status;
    public Perfil Perfil { get; } = perfil;
    public AcaoCompetencia Acao { get; } = acao;
}
