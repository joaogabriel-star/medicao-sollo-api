using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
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

internal sealed class ProcessamentoConfiguracao : IEntityTypeConfiguration<Processamento>
{
    public void Configure(EntityTypeBuilder<Processamento> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ArquivoImportado>().WithMany().HasForeignKey(x => x.ArquivoPlanilhaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ArquivoImportado>().WithMany().HasForeignKey(x => x.ArquivoPontoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ExecutadoPorId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.ErrosLayout).ComoJsonb().IsRequired();
        b.Property(x => x.Avisos).ComoJsonb().IsRequired();
        b.Property(x => x.Contagens).ComoJsonb().IsRequired();

        // O Detalhe da competência busca a última execução.
        b.HasIndex(x => new { x.CompetenciaId, x.ExecutadoEm });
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

internal sealed class LancamentoPlanilhaConfiguracao : IEntityTypeConfiguration<LancamentoPlanilha>
{
    public void Configure(EntityTypeBuilder<LancamentoPlanilha> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ArquivoImportado>().WithMany().HasForeignKey(x => x.ArquivoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ConfirmadoPorId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.NomeNaPlanilha).HasMaxLength(200).IsRequired();
        b.Property(x => x.NomeNormalizado).HasMaxLength(200).IsRequired();
        b.Property(x => x.MatriculaNaPlanilha).HasMaxLength(40);
        b.Property(x => x.CargoNaPlanilha).HasMaxLength(100);
        b.Property(x => x.PostoNaPlanilha).HasMaxLength(100);
        b.Property(x => x.Observacao).HasMaxLength(2000);

        // Lançamentos podem ter fração (meio dia, por exemplo): precisão de intermediário, não de dinheiro.
        b.Property(x => x.FaltaDias).HasPrecision(18, 6);
        b.Property(x => x.FaltaHoras).HasPrecision(18, 6);
        b.Property(x => x.FaltaMinutos).HasPrecision(18, 6);
        b.Property(x => x.Cobertura).HasPrecision(18, 6);
        // ValorVtDia: decimal(18,2) pela convenção global (é dinheiro).

        b.Property(x => x.Calculados).ComoJsonb().IsRequired();
        b.Property(x => x.Sugestoes).ComoJsonb().IsRequired();

        b.HasIndex(x => new { x.ArquivoId, x.LinhaPlanilha }).IsUnique();
        b.HasIndex(x => x.CompetenciaId);

        // Um colaborador só pode estar CONFIRMADO em uma linha da mesma planilha (docs/02 seção 3.5-A).
        // O PUT confere antes e responde 422; o índice é a garantia no banco. Nomes em snake_case (ConvencoesModelo).
        b.HasIndex(x => new { x.ArquivoId, x.ColaboradorId })
            .IsUnique()
            .HasFilter("status_vinculo = 'Confirmado'")
            .HasDatabaseName(IndicesUnicos.ColaboradorConfirmadoNaPlanilha);
    }
}

internal sealed class PaginaAnexaConfiguracao : IEntityTypeConfiguration<PaginaAnexa>
{
    public void Configure(EntityTypeBuilder<PaginaAnexa> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Competencia>().WithMany().HasForeignKey(x => x.CompetenciaId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ArquivoImportado>().WithMany().HasForeignKey(x => x.ArquivoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorSugeridoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.DecididoPorId).OnDelete(DeleteBehavior.Restrict);

        b.Ignore(x => x.Paginas);
        b.Property(x => x.Datas).ComoJsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb"); // v0.8
        b.Property(x => x.DatasLidas).ComoJsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb"); // 3c-B
        b.Property(x => x.TituloDetectado).HasMaxLength(60); // 3c-C, B3: só títulos do catálogo fixo
        b.HasIndex(x => new { x.ArquivoId, x.PaginaInicial }).IsUnique();
        b.HasIndex(x => x.CompetenciaId);
    }
}

internal sealed class DecisaoPaginaAnexaConfiguracao : IEntityTypeConfiguration<DecisaoPaginaAnexa>
{
    public void Configure(EntityTypeBuilder<DecisaoPaginaAnexa> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.DecididoPorId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.Sha256Pdf).HasMaxLength(64).IsFixedLength().IsRequired();
        b.Property(x => x.Datas).ComoJsonb().IsRequired().HasDefaultValueSql("'[]'::jsonb"); // v0.8
        b.Property(x => x.Devolvida).HasDefaultValue(false); // 3c-C, B6

        // A chave da seção 3.5-A: SHA-256 do PDF + página (no contrato).
        b.HasIndex(x => new { x.ContratoId, x.Sha256Pdf, x.Pagina }).IsUnique();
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
