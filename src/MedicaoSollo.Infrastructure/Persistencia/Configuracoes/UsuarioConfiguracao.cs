using MedicaoSollo.Domain.Auditoria;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

internal sealed class UsuarioConfiguracao : IEntityTypeConfiguration<Usuario>
{
    public void Configure(EntityTypeBuilder<Usuario> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Email).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.Email).IsUnique();
        b.Property(x => x.SenhaHash).HasMaxLength(500).IsRequired();

        b.HasMany(x => x.Contratos).WithOne().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Contratos).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class UsuarioContratoConfiguracao : IEntityTypeConfiguration<UsuarioContrato>
{
    public void Configure(EntityTypeBuilder<UsuarioContrato> b)
    {
        b.HasKey(x => new { x.UsuarioId, x.ContratoId });
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LogAcessoConfiguracao : IEntityTypeConfiguration<LogAcesso>
{
    public void Configure(EntityTypeBuilder<LogAcesso> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.UsuarioId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.UsuarioNome).HasMaxLength(200).IsRequired();
        b.Property(x => x.Acao).HasMaxLength(300).IsRequired();
        b.Property(x => x.Entidade).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntidadeId).HasMaxLength(100);
        b.Property(x => x.Finalidade).HasMaxLength(300);
        b.Property(x => x.Ip).HasMaxLength(45).IsRequired();
        b.Property(x => x.Detalhes).HasColumnType("jsonb");

        b.HasIndex(x => x.Em);
        b.HasIndex(x => new { x.UsuarioId, x.Em });
        b.HasIndex(x => new { x.Entidade, x.Em });
    }
}
