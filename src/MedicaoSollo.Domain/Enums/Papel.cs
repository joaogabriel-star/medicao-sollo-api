namespace MedicaoSollo.Domain.Enums;

/// <summary>
/// D35 (docs/04 seção 2): o papel do usuário no fluxo da preposta. Vem no login e no <c>/auth/me</c> (campo
/// <c>papel</c>), ao lado do <c>perfil</c> antigo, que continua para o front publicado não quebrar (D33).
/// </summary>
public enum Papel
{
    Admin,
    Fiscalizacao,
    Preposta,
    Leitura,
    Sollo,
}

/// <summary>Mapeamento único perfil → papel (coordenação, 10/12). As políticas das rotas novas partem daqui.</summary>
public static class Papeis
{
    public static Papel De(Perfil perfil) => perfil switch
    {
        Perfil.Gestor => Papel.Admin,
        Perfil.Fiscal or Perfil.Operador => Papel.Fiscalizacao,
        Perfil.Preposta => Papel.Preposta,
        Perfil.Leitura => Papel.Leitura,
        Perfil.Sollo => Papel.Sollo,
        _ => throw new ArgumentOutOfRangeException(nameof(perfil), perfil, "Perfil sem papel definido."),
    };

    /// <summary>Os perfis que têm algum dos papéis dados (para montar as políticas por role do JWT).</summary>
    public static IReadOnlyList<Perfil> PerfisCom(params Papel[] papeis) =>
        Enum.GetValues<Perfil>().Where(p => papeis.Contains(De(p))).ToList();
}
