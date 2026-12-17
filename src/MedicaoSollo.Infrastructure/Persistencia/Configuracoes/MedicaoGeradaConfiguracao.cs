using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

/// <summary>docs/04 4-F (M4): parâmetros do mês (um por contrato e mês).</summary>
internal sealed class ParametrosMedicaoMesConfiguracao : IEntityTypeConfiguration<ParametrosMedicaoMes>
{
    public void Configure(EntityTypeBuilder<ParametrosMedicaoMes> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.AtualizadoPorId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.VtPorColaborador).ComoJsonb().IsRequired();

        // Dois PUT ao mesmo tempo no mesmo mês = 409.
        b.HasIndex(x => new { x.ContratoId, x.Mes })
            .IsUnique()
            .HasDatabaseName(IndicesUnicos.ParametrosMedicaoMes);
    }
}

/// <summary>docs/04 4-F: histórico das planilhas geradas.</summary>
internal sealed class GeracaoMedicaoConfiguracao : IEntityTypeConfiguration<GeracaoMedicao>
{
    public void Configure(EntityTypeBuilder<GeracaoMedicao> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.GeradoPorId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Sha256).HasMaxLength(64).IsFixedLength().IsRequired();
        b.Property(x => x.Motivo).HasMaxLength(GeracaoMedicao.MotivoMaximo);

        // docs/04 4-H: o VA e o VT usados. O default '[]' preenche as gerações que já existem quando a coluna é criada.
        b.Property(x => x.ValoresUsados).ComoJsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb");
        b.HasIndex(x => new { x.ContratoId, x.Mes });
    }
}
