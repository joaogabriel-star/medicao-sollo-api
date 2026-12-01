using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Cadastros;

/// <summary>Qualificações comprovadas do colaborador. A R07 compara com os requisitos do cargo coberto.</summary>
public sealed class QualificacoesColaborador
{
    public Escolaridade Escolaridade { get; set; } = Escolaridade.Medio;
    public bool RegistroProfissional { get; set; }
    public bool IdiomaAvancado { get; set; }
    public int ExperienciaMeses { get; set; }
    public int ExperienciaAdmPublicaMeses { get; set; }

    /// <summary>Ids dos arquivos (ArquivoImportado) que comprovam as qualificações.</summary>
    public List<Guid> ComprovanteArquivoIds { get; set; } = new();
}
