using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Pendencias;

/// <summary>Mensagem da "conversa" de uma pendência. Etapa 4.</summary>
public sealed class PendenciaInteracao : EntidadeBase
{
    public Guid PendenciaId { get; set; }
    public Guid AutorId { get; set; }
    public Perfil Perfil { get; set; }
    public string Texto { get; set; } = string.Empty;
    public List<Guid> AnexoIds { get; set; } = new();
    public DateTimeOffset Em { get; set; }
}
