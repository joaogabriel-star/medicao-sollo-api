using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Usuarios;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MedicaoSollo.Infrastructure.Persistencia.Configuracoes;

/// <summary>D35 (M1): registro de ausência. O vínculo com os arquivos fica do lado do <c>ArquivoImportado</c>.</summary>
internal sealed class RegistroAusenciaConfiguracao : IEntityTypeConfiguration<RegistroAusencia>
{
    public void Configure(EntityTypeBuilder<RegistroAusencia> b)
    {
        b.HasKey(x => x.Id);
        b.HasOne<Contrato>().WithMany().HasForeignKey(x => x.ContratoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.ColaboradorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Colaborador>().WithMany().HasForeignKey(x => x.SubstitutoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.RegistradoPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.AtualizadoPorId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ExcluidoPorId).OnDelete(DeleteBehavior.Restrict);

        b.Property(x => x.Fracao).HasPrecision(18, 6);
        b.Property(x => x.Observacao).HasMaxLength(RegrasRegistroAusencia.TamanhoColunaObservacao);

        // docs/04 4-C (14/12): cobertura por quem não está na lista. Anuláveis: os registros antigos ficam como estão.
        b.Property(x => x.SubstitutoNome).HasMaxLength(RegrasRegistroAusencia.TamanhoColunaSubstitutoNome);
        b.Property(x => x.SubstitutoFuncao).HasMaxLength(RegrasRegistroAusencia.TamanhoColunaSubstitutoFuncao);

        // docs/04 4-E (M3-b): confirmação e devolução pela fiscalização.
        b.HasOne<Usuario>().WithMany().HasForeignKey(x => x.ConferidoPorId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.MotivoDevolucao).HasMaxLength(RegrasRegistroAusencia.TamanhoColunaMotivoDevolucao);

        // Lista por mês (data de início) e conferência de sobreposição por colaborador.
        b.HasIndex(x => new { x.ContratoId, x.DataInicio });
        b.HasIndex(x => new { x.ColaboradorId, x.DataInicio });
    }
}
