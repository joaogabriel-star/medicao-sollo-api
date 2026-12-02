using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Api.Autenticacao;

/// <summary>
/// Policies de autorização, a partir da matriz de permissões (docs/02 seção 6).
/// O backend é quem aplica a matriz; o front só esconde botões.
/// </summary>
public static class Politicas
{
    /// <summary>S: responder pendência, enviar NF.</summary>
    public const string SomenteSollo = nameof(SomenteSollo);

    /// <summary>
    /// S O F G: criar competência, enviar arquivos, processar, enviar (v0.7: na Fase 1 a fiscalização opera o envio),
    /// interações.
    /// </summary>
    public const string SolloECoseg = nameof(SolloECoseg);

    /// <summary>O F G: conferência, saneamento, decisões, ajustes, saídas, qualificações.</summary>
    public const string Coseg = nameof(Coseg);

    /// <summary>O F G L: parâmetros (leitura), colaboradores, ajustes (leitura), IMR (leitura).</summary>
    public const string CosegELeitura = nameof(CosegELeitura);

    /// <summary>F G: ciente do fiscal, IMR manual.</summary>
    public const string FiscalOuGestor = nameof(FiscalOuGestor);

    /// <summary>G: fechar, autorizar NF, editar cargos, valores e parâmetros, ver auditoria.</summary>
    public const string SomenteGestor = nameof(SomenteGestor);

    public static IServiceCollection AddPoliticasAutorizacao(this IServiceCollection services)
    {
        services.AddAuthorizationBuilder()
            .AddPolicy(SomenteSollo, p => p.RequireRole(Nomes(Perfil.Sollo)))
            .AddPolicy(SolloECoseg, p => p.RequireRole(Nomes(Perfil.Sollo, Perfil.Operador, Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(Coseg, p => p.RequireRole(Nomes(Perfil.Operador, Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(CosegELeitura, p => p.RequireRole(Nomes(Perfil.Operador, Perfil.Fiscal, Perfil.Gestor, Perfil.Leitura)))
            .AddPolicy(FiscalOuGestor, p => p.RequireRole(Nomes(Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(SomenteGestor, p => p.RequireRole(Nomes(Perfil.Gestor)));

        return services;
    }

    private static string[] Nomes(params Perfil[] perfis) => perfis.Select(p => p.ToString()).ToArray();
}
