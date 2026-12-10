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

    /// <summary>S O F G: interações nas pendências.</summary>
    public const string SolloECoseg = nameof(SolloECoseg);

    /// <summary>
    /// Operar o envio (v0.7, revisão de 03/12): criar competência, enviar e excluir arquivos, processar (em qualquer
    /// status), enviar.
    /// <para>
    /// Em duas camadas: a policy barra pelo perfil (L → 403) e deixa passar S O F G. A Sollo só pode quando o contrato
    /// tem <c>solloOperaEnvio = true</c>, um dado do banco que a policy não enxerga; por isso o controller confere
    /// <c>OperacaoEnvio.Permitida</c> depois de carregar o contrato (ver <c>ApiControllerBase.ExigirOperacaoEnvioAsync</c>).
    /// </para>
    /// </summary>
    public const string OperarEnvio = nameof(OperarEnvio);

    /// <summary>
    /// Ver vínculos da planilha e páginas anexas (v0.7): O F G L; a Sollo só com <c>solloOperaEnvio = true</c>,
    /// conferido no controller por <c>OperacaoEnvio.PodeVerVinculosEPaginas</c>. Usada a partir do passo 5 da etapa 2.
    /// </summary>
    public const string VerVinculos = nameof(VerVinculos);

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
            .AddPolicy(OperarEnvio, p => p.RequireRole(Nomes(Perfil.Sollo, Perfil.Operador, Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(VerVinculos, p => p.RequireRole(Nomes(Perfil.Sollo, Perfil.Operador, Perfil.Fiscal, Perfil.Gestor, Perfil.Leitura)))
            .AddPolicy(Coseg, p => p.RequireRole(Nomes(Perfil.Operador, Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(CosegELeitura, p => p.RequireRole(Nomes(Perfil.Operador, Perfil.Fiscal, Perfil.Gestor, Perfil.Leitura)))
            .AddPolicy(FiscalOuGestor, p => p.RequireRole(Nomes(Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(SomenteGestor, p => p.RequireRole(Nomes(Perfil.Gestor)));

        return services;
    }

    private static string[] Nomes(params Perfil[] perfis) => perfis.Select(p => p.ToString()).ToArray();
}
