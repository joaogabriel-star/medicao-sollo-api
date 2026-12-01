namespace MedicaoSollo.Domain.Comum;

/// <summary>
/// Base das entidades. O Id é um UUID v7, gerado no próprio código:
/// é ordenado no tempo (bom para índices) e existe antes de salvar no banco.
/// </summary>
public abstract class EntidadeBase
{
    public Guid Id { get; protected init; } = Guid.CreateVersion7();
}
