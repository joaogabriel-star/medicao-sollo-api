using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

/// <summary>docs/04 4-D (M3-a): importação do Excel do ponto.</summary>
internal sealed class ImportacaoPontoConfiguracao : IEntityTypeConfiguration<ImportacaoPonto>
{
    public void Configure(EntityTypeBuilder<ImportacaoPonto> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ImportadoPorId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Sha256).HasMaxLength(64).IsFixedLength().IsRequired();

        // docs/04 4-H: quem ficou sem vínculo. O default '[]' preenche as importações que já existem.
        b.Property(x => x.PessoasNaoVinculadas).ComoJsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb");

        // Histórico por mês.
        b.HasIndex(x => new { x.ContratoId, x.Mes });
    }
}

internal sealed class DiaPontoExcelConfiguracao : IEntityTypeConfiguration<DiaPontoExcel>
{
    public void Configure(EntityTypeBuilder<DiaPontoExcel> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ImportacaoPonto>().WithMany().HasForeignKey(x => x.ImportacaoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);

        // Textos brutos do Excel: sem limite (tipo text), para nunca cortar o que veio.

        // Um dia por colaborador; a reimportação apaga e regrava. Corrida entre duas importações = 409.
        b.HasIndex(x => new { x.ColaboradorId, x.Data })
            .IsUnique()
            .HasDatabaseName(IndicesUnicos.DiaPontoExcel);

        // Resumo e dias do mês.
        b.HasIndex(x => new { x.ContratoId, x.Data });
    }
}

/// <summary>docs/04 4-E (M3-b): uma decisão por colaborador e dia.</summary>
internal sealed class DecisaoConferenciaConfiguracao : IEntityTypeConfiguration<DecisaoConferencia>
{
    public void Configure(EntityTypeBuilder<DecisaoConferencia> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.DecididoPorId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Anotacao).HasMaxLength(DecisaoConferencia.TamanhoMaximoAnotacao);

        // Chave do contrato (colaborador + data). Dois PUT ao mesmo tempo = 409.
        b.HasIndex(x => new { x.ColaboradorId, x.Data })
            .IsUnique()
            .HasDatabaseName(IndicesUnicos.DecisaoConferencia);

        // Decisões do mês.
        b.HasIndex(x => new { x.ContratoId, x.Data });
    }
}

internal sealed class TraducaoOcorrenciaPontoConfiguracao : IEntityTypeConfiguration<TraducaoOcorrenciaPonto>
{
    public void Configure(EntityTypeBuilder<TraducaoOcorrenciaPonto> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.Texto).HasMaxLength(TraducaoOcorrenciaPonto.TamanhoMaximoTexto).IsRequired();
        b.Property(x => x.Chave).HasMaxLength(TraducaoOcorrenciaPonto.TamanhoMaximoTexto).IsRequired();

        // Um texto por contrato (comparado pela chave). Dois PUT ao mesmo tempo = 409.
        b.HasIndex(x => new { x.ContratoId, x.Chave })
            .IsUnique()
            .HasDatabaseName(IndicesUnicos.TraducaoOcorrenciaPonto);
    }
}
