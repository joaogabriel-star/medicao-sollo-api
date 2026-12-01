using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Competencias;

/// <summary>
/// Uma transição de status. Guarda "as datas de cada transição" (docs/01 seção 10)
/// numa tabela própria, porque o saneamento pode ter várias rodadas e
/// uma coluna por status perderia as anteriores.
/// </summary>
public sealed class HistoricoStatusCompetencia : EntidadeBase
{
    private HistoricoStatusCompetencia()
    {
        // Usado pelo EF Core.
    }

    internal HistoricoStatusCompetencia(Guid competenciaId, StatusCompetencia? de, StatusCompetencia para, Guid usuarioId, DateTimeOffset em)
    {
        CompetenciaId = competenciaId;
        De = de;
        Para = para;
        UsuarioId = usuarioId;
        Em = em;
    }

    public Guid CompetenciaId { get; private set; }

    /// <summary>Nulo na criação da competência.</summary>
    public StatusCompetencia? De { get; private set; }

    public StatusCompetencia Para { get; private set; }
    public Guid UsuarioId { get; private set; }
    public DateTimeOffset Em { get; private set; }
}
