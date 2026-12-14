using MedicaoSollo.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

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

    // ---- D35 (docs/04): rotas novas, por papel (Papeis.De). "A F P" da tabela = Admin, Fiscalização, Preposta. ----

    /// <summary>A: usuários.</summary>
    public const string PapelAdmin = nameof(PapelAdmin);

    /// <summary>A P: importar a planilha, admitir e desligar, registrar e corrigir ausências.</summary>
    public const string PapelAdminOuPreposta = nameof(PapelAdminOuPreposta);

    /// <summary>A F P: listas de colaboradores, cargos e registros de ausência.</summary>
    public const string PapelAdminFiscalizacaoOuPreposta = nameof(PapelAdminFiscalizacaoOuPreposta);

    /// <summary>A F: ver a tabela de traduções do ponto (docs/04 4-D). Fora da preposta.</summary>
    public const string PapelAdminOuFiscalizacao = nameof(PapelAdminOuFiscalizacao);

    /// <summary>As políticas das rotas D35 que incluem a preposta (<see cref="TravaRotasPreposta"/>).</summary>
    public static readonly IReadOnlySet<string> DoFluxoPreposta =
        new HashSet<string> { PapelAdminOuPreposta, PapelAdminFiscalizacaoOuPreposta };

    public static IServiceCollection AddPoliticasAutorizacao(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, TravaRotasPreposta>();
        services.AddAuthorizationBuilder()
            // O [Authorize] da ApiControllerBase: autenticado e, para a preposta, só nas rotas dela (D35).
            .SetDefaultPolicy(new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .AddRequirements(new RequisitoRotaDaPreposta())
                .Build())
            .AddPolicy(SomenteSollo, p => p.RequireRole(Nomes(Perfil.Sollo)))
            .AddPolicy(SolloECoseg, p => p.RequireRole(Nomes(Perfil.Sollo, Perfil.Operador, Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(OperarEnvio, p => p.RequireRole(Nomes(Perfil.Sollo, Perfil.Operador, Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(VerVinculos, p => p.RequireRole(Nomes(Perfil.Sollo, Perfil.Operador, Perfil.Fiscal, Perfil.Gestor, Perfil.Leitura)))
            .AddPolicy(Coseg, p => p.RequireRole(Nomes(Perfil.Operador, Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(CosegELeitura, p => p.RequireRole(Nomes(Perfil.Operador, Perfil.Fiscal, Perfil.Gestor, Perfil.Leitura)))
            .AddPolicy(FiscalOuGestor, p => p.RequireRole(Nomes(Perfil.Fiscal, Perfil.Gestor)))
            .AddPolicy(SomenteGestor, p => p.RequireRole(Nomes(Perfil.Gestor)))
            .AddPolicy(PapelAdmin, p => p.RequireRole(Nomes(Papel.Admin)))
            .AddPolicy(PapelAdminOuPreposta, p => p.RequireRole(Nomes(Papel.Admin, Papel.Preposta)))
            .AddPolicy(PapelAdminFiscalizacaoOuPreposta, p => p.RequireRole(Nomes(Papel.Admin, Papel.Fiscalizacao, Papel.Preposta)))
            .AddPolicy(PapelAdminOuFiscalizacao, p => p.RequireRole(Nomes(Papel.Admin, Papel.Fiscalizacao)));

        return services;
    }

    private static string[] Nomes(params Perfil[] perfis) => perfis.Select(p => p.ToString()).ToArray();

    /// <summary>O token traz o perfil como role; o papel vira a lista dos perfis que o têm.</summary>
    private static string[] Nomes(params Papel[] papeis) => Nomes(Papeis.PerfisCom(papeis).ToArray());
}
