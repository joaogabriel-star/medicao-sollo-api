using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

internal sealed class LinhaMedicaoConfiguracao : IEntityTypeConfiguration<LinhaMedicao>
{
    public void Configure(EntityTypeBuilder<LinhaMedicao> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Cargo>().WithMany().HasForeignKey(x => x.CargoId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompetenciaId, x.ColaboradorId }).IsUnique();

        // Quantidades de dias (K, L, O) são intermediárias: decimal(18,6).
        // Os campos em R$ ficam com decimal(18,2) pela convenção global.
        b.Property(x => x.DiasFaturados).HasPrecision(18, 6);
        b.Property(x => x.FaltaDias).HasPrecision(18, 6);
        b.Property(x => x.CoberturaDias).HasPrecision(18, 6);
        b.Property(x => x.DiasPagosPonto).HasPrecision(18, 6);
        b.Property(x => x.DiasPagosMedicao).HasPrecision(18, 6);
        b.Property(x => x.FaltaDiasSollo).HasPrecision(18, 6);
        b.Property(x => x.CoberturaDiasSollo).HasPrecision(18, 6);
    }
}

internal sealed class OcorrenciaConfiguracao : IEntityTypeConfiguration<Ocorrencia>
{
    public void Configure(EntityTypeBuilder<Ocorrencia> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.SubstitutoId).OnDelete(DeleteBehavior.Restrict);
        // Página anexa e dia do cartão são recriados a cada processamento (ExecuteDelete no banco):
        // a ligação cai sozinha (SET NULL), e as ocorrências do ponto são recriadas logo depois.
        b.HasOne<PaginaAnexa>().WithMany().HasForeignKey(x => x.PaginaAnexaId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<DiaPonto>().WithMany().HasForeignKey(x => x.DiaPontoId).OnDelete(DeleteBehavior.SetNull);

        b.Property(x => x.Fracao).HasPrecision(18, 6);
        b.Property(x => x.LocalOrigem).HasMaxLength(100);
        b.HasIndex(x => new { x.CompetenciaId, x.ColaboradorId, x.DataInicio });
    }
}

internal sealed class CoberturaConfiguracao : IEntityTypeConfiguration<Cobertura>
{
    public void Configure(EntityTypeBuilder<Cobertura> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.TitularId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.SubstitutoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<DiaPonto>().WithMany().HasForeignKey(x => x.TitularDiaPontoId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne<DiaPonto>().WithMany().HasForeignKey(x => x.SubstitutoDiaPontoId).OnDelete(DeleteBehavior.SetNull);

        b.Property(x => x.SubstitutoNomeLido).HasMaxLength(200).IsRequired();
        b.Property(x => x.Posto).HasMaxLength(100);
        b.HasIndex(x => new { x.CompetenciaId, x.Data });
    }
}

internal sealed class AusenciaDiaConfiguracao : IEntityTypeConfiguration<AusenciaDia>
{
    public void Configure(EntityTypeBuilder<AusenciaDia> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.Ignore(x => x.ExigeCobertura);
        b.Property(x => x.Fracao).HasPrecision(18, 6);
        b.HasIndex(x => new { x.CompetenciaId, x.ColaboradorId, x.Data }).IsUnique();
    }
}

internal sealed class AjusteManualConfiguracao : IEntityTypeConfiguration<AjusteManual>
{
    public void Configure(EntityTypeBuilder<AjusteManual> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<LinhaMedicao>().WithMany().HasForeignKey(x => x.LinhaMedicaoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.AutorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AjusteManual>().WithMany().HasForeignKey(x => x.ReverteAjusteId).OnDelete(DeleteBehavior.Restrict);

        // Pode ser dias ou R$ (vtValor): guarda com 6 casas para não perder precisão.
        b.Property(x => x.ValorCalculado).HasPrecision(18, 6);
        b.Property(x => x.ValorAjustado).HasPrecision(18, 6);
        b.Property(x => x.Justificativa).HasMaxLength(2000).IsRequired();
    }
}

internal sealed class ItemImrConfiguracao : IEntityTypeConfiguration<ItemImr>
{
    public void Configure(EntityTypeBuilder<ItemImr> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.CompetenciaId, x.Indicador }).IsUnique();
        b.Property(x => x.Observacao).HasMaxLength(2000);
        b.Property(x => x.PendenciaIds).IsRequired();
    }
}
