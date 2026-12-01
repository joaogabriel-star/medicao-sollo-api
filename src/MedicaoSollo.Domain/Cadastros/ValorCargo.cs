using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.Cadastros;

/// <summary>
/// Valores do cargo numa vigência (D6, D15). Dinheiro sempre em decimal.
/// </summary>
public sealed class ValorCargo : EntidadeBase
{
    private ValorCargo()
    {
        // Usado pelo EF Core.
    }

    internal ValorCargo(Guid cargoId, decimal valorPosto, decimal remuneracao, decimal vaDia, DateOnly vigenciaInicio)
    {
        CargoId = cargoId;
        ValorPosto = valorPosto;
        Remuneracao = remuneracao;
        VaDia = vaDia;
        VigenciaInicio = vigenciaInicio;
    }

    public Guid CargoId { get; private set; }

    /// <summary>E na fórmula C01.</summary>
    public decimal ValorPosto { get; private set; }

    /// <summary>F na fórmula C04.</summary>
    public decimal Remuneracao { get; private set; }

    /// <summary>VA por dia (D17).</summary>
    public decimal VaDia { get; private set; }

    public DateOnly VigenciaInicio { get; private set; }

    /// <summary>Último dia de vigência (inclusivo). Nulo enquanto estiver vigente.</summary>
    public DateOnly? VigenciaFim { get; private set; }

    public bool VigenteEm(DateOnly data) =>
        VigenciaInicio <= data && (VigenciaFim is null || data <= VigenciaFim);

    internal void Encerrar(DateOnly ultimoDia)
    {
        if (ultimoDia < VigenciaInicio)
        {
            throw new ExcecaoDominio("A vigência não pode terminar antes de começar.");
        }

        VigenciaFim = ultimoDia;
    }
}
