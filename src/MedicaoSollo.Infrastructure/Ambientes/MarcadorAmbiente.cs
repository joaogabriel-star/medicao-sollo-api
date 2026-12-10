using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Ambientes;

/// <summary>
/// Linha única (chave fixa "ambiente") que diz de qual ambiente é o banco: "producao" ou "dev" (testes contam como dev).
/// Gravada pelo seed na primeira execução e conferida ao subir (<see cref="TravasMarcador"/>). Nunca é trocada pelo código.
/// </summary>
public sealed class MarcadorAmbiente
{
    public const string ChaveUnica = "ambiente";

    /// <summary>Nome da tabela no banco (snake_case da convenção). Usado pela cópia de dados, que lê o catálogo.</summary>
    public const string Tabela = "marcador_ambiente";

    private MarcadorAmbiente()
    {
        // Usado pelo EF Core.
    }

    public MarcadorAmbiente(string ambiente, DateTimeOffset gravadoEm)
    {
        Ambiente = ambiente;
        GravadoEm = gravadoEm;
    }

    public string Chave { get; private set; } = ChaveUnica;
    public string Ambiente { get; private set; } = string.Empty;
    public DateTimeOffset GravadoEm { get; private set; }
}

internal sealed class MarcadorAmbienteConfiguracao : IEntityTypeConfiguration<MarcadorAmbiente>
{
    public void Configure(EntityTypeBuilder<MarcadorAmbiente> b)
    {
        b.HasKey(x => x.Chave);
        b.Property(x => x.Chave).HasMaxLength(20);
        b.Property(x => x.Ambiente).HasMaxLength(20).IsRequired();

        // O banco garante: uma linha só, e só os dois valores conhecidos.
        b.ToTable(t =>
        {
            t.HasCheckConstraint("ck_marcador_ambiente_chave", $"chave = '{MarcadorAmbiente.ChaveUnica}'");
            t.HasCheckConstraint(
                "ck_marcador_ambiente_ambiente",
                $"ambiente IN ('{AmbienteProducao.MarcadorProducao}', '{AmbienteProducao.MarcadorDev}')");
        });
    }
}
