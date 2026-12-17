using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

internal sealed class ContratoConfiguracao : IEntityTypeConfiguration<Contrato>
{
    public void Configure(EntityTypeBuilder<Contrato> b)
    {
        b.HasKey(x => x.Id);
        b.Property(x => x.Numero).HasMaxLength(30).IsRequired();
        b.HasIndex(x => x.Numero).IsUnique();
        b.Property(x => x.Contratante).HasMaxLength(200).IsRequired();
        b.Property(x => x.Contratada).HasMaxLength(200).IsRequired();
        b.Property(x => x.CnpjContratada).HasMaxLength(18).IsRequired();
        b.Property(x => x.Objeto).HasMaxLength(500).IsRequired();
        b.Property(x => x.Parametros).ComoJsonb().IsRequired();
    }
}

internal sealed class CargoConfiguracao : IEntityTypeConfiguration<Cargo>
{
    public void Configure(EntityTypeBuilder<Cargo> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Nome).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.ContratoId, x.Nome }).IsUnique();

        // List<string> vira text[] no Postgres.
        b.Property(x => x.Aliases).IsRequired();
        b.Property(x => x.Requisitos).ComoJsonb().IsRequired();

        // docs/04 4-B: ValorPostoContrato e RemuneracaoContrato (tabela do contrato, sem vigência), anuláveis:
        // decimal(18,2) pela convenção global; colunas valor_posto_contrato e remuneracao_contrato.
        // docs/04 4-H: VaDiaContrato (coluna va_dia_contrato), anulável, também decimal(18,2).

        b.HasMany(x => x.Valores).WithOne().HasForeignKey(v => v.CargoId).OnDelete(DeleteBehavior.Cascade);
        b.Navigation(x => x.Valores).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class ValorCargoConfiguracao : IEntityTypeConfiguration<ValorCargo>
{
    public void Configure(EntityTypeBuilder<ValorCargo> b)
    {
        b.HasKey(x => x.Id);
        // ValorPosto, Remuneracao e VaDia: decimal(18,2) pela convenção global.
        b.HasIndex(x => new { x.CargoId, x.VigenciaInicio }).IsUnique();
    }
}

internal sealed class ColaboradorConfiguracao : IEntityTypeConfiguration<Colaborador>
{
    public void Configure(EntityTypeBuilder<Colaborador> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Cargo>().WithMany().HasForeignKey(x => x.CargoAtualId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.Cpf).HasMaxLength(14).IsRequired();
        b.HasIndex(x => new { x.ContratoId, x.Cpf }).IsUnique();
        b.Property(x => x.Nome).HasMaxLength(200).IsRequired();
        b.Property(x => x.NomeNormalizado).HasMaxLength(200).IsRequired();
        b.HasIndex(x => x.NomeNormalizado);
        b.Property(x => x.Matriculas).IsRequired();
        // text[], como Matriculas. O default '{}' preenche os colaboradores que já existem quando a coluna é criada.
        b.Property(x => x.NomesAlternativos).IsRequired().HasDefaultValueSql("'{}'");
        b.Property(x => x.Qualificacoes).ComoJsonb().IsRequired();

        // docs/04 4-H: OptanteVt (bool, a migration cria com default false: todos os que já existem ficam não optantes) e
        // VtGo (decimal(18,2) anulável, pela convenção global).
    }
}
