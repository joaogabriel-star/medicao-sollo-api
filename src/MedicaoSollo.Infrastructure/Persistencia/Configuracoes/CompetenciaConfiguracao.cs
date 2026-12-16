using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

internal sealed class CompetenciaConfiguracao : IEntityTypeConfiguration<Competencia>
{
    public void Configure(EntityTypeBuilder<Competencia> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.Mes).HasMaxLength(7).IsRequired();
        // 409 ao criar a mesma competência duas vezes: garantido também pelo banco.
        b.HasIndex(x => new { x.ContratoId, x.Mes }).IsUnique();

        b.Property(x => x.NumeroOficio).HasMaxLength(60);
        b.Property(x => x.NumeroNf).HasMaxLength(60);
        b.Property(x => x.NumeroProcessoSei).HasMaxLength(60);

        b.HasMany(x => x.Historico).WithOne().HasForeignKey(h => h.CompetenciaId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Historico).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class HistoricoStatusCompetenciaConfiguracao : IEntityTypeConfiguration<HistoricoStatusCompetencia>
{
    public void Configure(EntityTypeBuilder<HistoricoStatusCompetencia> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompetenciaId, x.Em });

        // docs/04 4-G: fechamento forçado (as transições antigas ficam com false e sem motivo).
        b.Property(x => x.Motivo).HasMaxLength(FechamentoMes.MotivoMaximo);
    }
}
