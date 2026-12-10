namespace MedicaoSollo.Domain.Enums;

/// <summary>
/// Perfis de usuário (docs/01 seção 3; docs/02 seção 2). Gravados como texto: acrescentar um valor não pede migration.
/// D35 (docs/04 seção 2): as rotas novas usam o <see cref="Papel"/>, derivado do perfil por <see cref="Papeis.De"/>.
/// </summary>
public enum Perfil
{
    Sollo,
    Operador,
    Fiscal,
    Gestor,
    Leitura,

    /// <summary>D35: RH no prédio. Colaboradores ativos, registro de ausências, Excel do ponto, pacote do dia 28.</summary>
    Preposta,
}
