using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Pendencias;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

internal sealed class PendenciaConfiguracao : IEntityTypeConfiguration<Pendencia>
{
    public void Configure(EntityTypeBuilder<Pendencia> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.CienteFiscalPorId).OnDelete(DeleteBehavior.Restrict);

        // List<DateOnly> vira date[] no Postgres.
        b.Property(x => x.Datas).IsRequired();
        b.Property(x => x.Titulo).HasMaxLength(200).IsRequired();
        b.Property(x => x.Texto).IsRequired();
        b.Property(x => x.ChaveIdentidade).HasMaxLength(500);
        // Default no banco para a coluna nova não quebrar ("" não é jsonb válido).
        b.Property(x => x.Dados).ComoJsonb().IsRequired().HasDefaultValueSql("'{}'::jsonb");
        // v0.8 (D32). A migration preenche a natureza das pendências antigas pela regra (seção 3.8).
        b.Property(x => x.Evidencias).ComoJsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb");

        // Identidade da pendência automática (docs/02 seção 3.8). Nulos não colidem no Postgres.
        b.HasIndex(x => new { x.CompetenciaId, x.ChaveIdentidade }).IsUnique();
        b.HasIndex(x => new { x.CompetenciaId, x.Status });

        b.HasMany(x => x.Interacoes).WithOne().HasForeignKey(i => i.PendenciaId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class PendenciaInteracaoConfiguracao : IEntityTypeConfiguration<PendenciaInteracao>
{
    public void Configure(EntityTypeBuilder<PendenciaInteracao> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.AutorId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Texto).HasMaxLength(PendenciaInteracao.TamanhoMaximoTexto).IsRequired();
        b.Property(x => x.AnexoIds).IsRequired();

        // docs/04 4-G (bloco final): as interações antigas ficam como "Mensagem" (default no banco para a coluna nova).
        b.Property(x => x.Tipo).IsRequired().HasDefaultValueSql("'Mensagem'");
        b.Property(x => x.Origem).HasMaxLength(PendenciaInteracao.TamanhoMaximoOrigem);
    }
}
