using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

internal sealed class ArquivoImportadoConfiguracao : IEntityTypeConfiguration<ArquivoImportado>
{
    public void Configure(EntityTypeBuilder<ArquivoImportado> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.EnviadoPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ExcluidoPorId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.NomeOriginal).HasMaxLength(255).IsRequired();
        b.Property(x => x.CaminhoStorage).HasMaxLength(500).IsRequired();
        b.Property(x => x.Sha256).HasMaxLength(64).IsFixedLength().IsRequired();

        // Reenvio do mesmo arquivo (mesmo hash) na mesma competência não cria nova versão.
        b.HasIndex(x => new { x.CompetenciaId, x.Tipo, x.Sha256 });
    }
}

internal sealed class CartaoPontoConfiguracao : IEntityTypeConfiguration<CartaoPonto>
{
    public void Configure(EntityTypeBuilder<CartaoPonto> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ArquivoImportado>().WithMany().HasForeignKey(x => x.ArquivoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.NomeLido).HasMaxLength(200);
        b.Property(x => x.MatriculaLida).HasMaxLength(40);
        b.Property(x => x.CargoLido).HasMaxLength(100);
        b.Property(x => x.CpfLido).HasMaxLength(14);
        b.Property(x => x.Lotacao).HasMaxLength(200);
        b.Property(x => x.Jornada).HasMaxLength(100);

        b.HasMany(x => x.Dias).WithOne().HasForeignKey(d => d.CartaoPontoId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.CompetenciaId, x.ColaboradorId });
    }
}

internal sealed class DiaPontoConfiguracao : IEntityTypeConfiguration<DiaPonto>
{
    public void Configure(EntityTypeBuilder<DiaPonto> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.CoberturaColaboradorId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.DiaSemana).HasMaxLength(10).IsRequired();
        b.Property(x => x.Posto).HasMaxLength(100);
        b.Property(x => x.Batidas).ComoJsonb().IsRequired();
        b.Property(x => x.CoberturaNomeLido).HasMaxLength(200);
        b.HasIndex(x => new { x.CartaoPontoId, x.Data }).IsUnique();
    }
}
