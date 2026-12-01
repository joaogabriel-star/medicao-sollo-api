namespace MedicaoSollo.Api.Auditoria;

/// <summary>
/// Metadados de auditoria de uma ação.
/// <list type="bullet">
/// <item>Escritas (POST, PUT, PATCH, DELETE) são sempre auditadas; o atributo só dá o nome da entidade.</item>
/// <item>Leituras (GET) só são auditadas com <see cref="RegistrarLeitura"/> = true, ou seja,
/// as que devolvem dados de colaborador (cláusula 11.10).</item>
/// </list>
/// O nome é "Auditar" (e não "Auditoria") para não colidir com o namespace MedicaoSollo.Api.Auditoria.
/// </summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class AuditarAttribute(string entidade) : Attribute
{
    public string Entidade { get; } = entidade;

    /// <summary>Grava LogAcesso também em GET.</summary>
    public bool RegistrarLeitura { get; set; }

    /// <summary>Nome do parâmetro de rota com o id da entidade (ex.: "colaboradorId").</summary>
    public string? ParametroId { get; set; }

    /// <summary>A ação grava o próprio log (ex.: login, que acontece antes de haver usuário autenticado).</summary>
    public bool Ignorar { get; set; }
}
