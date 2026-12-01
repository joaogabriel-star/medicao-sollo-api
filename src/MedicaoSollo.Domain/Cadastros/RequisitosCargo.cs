using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Cadastros;

/// <summary>Requisitos do cargo (Anexo I). Usados pela regra R07.</summary>
public sealed class RequisitosCargo
{
    public Escolaridade Escolaridade { get; set; } = Escolaridade.Medio;
    public bool ExigeRegistroProfissional { get; set; }
    public bool ExigeIdiomaAvancado { get; set; }
    public int ExperienciaMesesMin { get; set; }
    public int ExperienciaAdmPublicaMesesMin { get; set; }
    public List<string> Cursos { get; set; } = new();
}
