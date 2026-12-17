using System.Reflection;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Comum;
using Microsoft.AspNetCore.Mvc.Routing;

namespace MedicaoSollo.Tests.Auditoria;

/// <summary>docs/04 4-G, Auditoria (T10): <c>acao</c> legível para cada evento, presa às rotas que existem.</summary>
public sealed class AcoesLegiveisTests
{
    /// <summary>
    /// Todas as rotas dos controllers, como o filtro monta a chave: <c>"{MÉTODO} /{template}"</c> (com o <c>[Route]</c> do
    /// controller na frente, quando há).
    /// </summary>
    private static readonly HashSet<string> Rotas = typeof(ApiControllerBase).Assembly.GetTypes()
        .Where(t => t.IsSubclassOf(typeof(ApiControllerBase)) && !t.IsAbstract)
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .Where(a => a.Template is not null)
            .SelectMany(a => a.HttpMethods.Select(metodo =>
                $"{metodo} /{Combinar(t.GetCustomAttribute<Microsoft.AspNetCore.Mvc.RouteAttribute>()?.Template, a.Template!)}")))
        .ToHashSet(StringComparer.Ordinal);

    private static string Combinar(string? prefixo, string template) =>
        string.IsNullOrEmpty(prefixo) || template.StartsWith('/') || template.StartsWith('~') ? template.TrimStart('~', '/') : $"{prefixo}/{template}";

    public static TheoryData<string, string> EventosDa4G => new()
    {
        { "POST /api/v1/registros-ausencia", "Registro de ausência: criar" },
        { "PUT /api/v1/registros-ausencia/{registroId:guid}", "Registro de ausência: editar" },
        { "DELETE /api/v1/registros-ausencia/{registroId:guid}", "Registro de ausência: excluir" },
        { "POST /api/v1/registros-ausencia/{registroId:guid}/confirmar", "Registro de ausência: confirmar" },
        { "POST /api/v1/registros-ausencia/{registroId:guid}/devolver", "Registro de ausência: devolver" },
        { "PUT /api/v1/conferencia/decisao", "Conferência: decisão do dia" },
        { "POST /api/v1/ponto/importar", "Ponto: importação" },
        { "PUT /api/v1/ponto/traducoes", "Ponto: tabela de traduções" },
        { "PUT /api/v1/cargos/{cargoId:guid}/valores", "Cargo: valores do posto, remuneração e VA" },
        { "PUT /api/v1/medicao/parametros", "Medição: parâmetros do mês (obsoleto)" },
        { "GET /api/v1/medicao/planilha.xlsx", "Medição: geração da planilha" },
        { "POST /api/v1/competencias/{id:guid}/saidas/oficio", "Ofício: geração da minuta" },
        { "POST /api/v1/competencias/{id:guid}/saidas/relatorio-pendencias", "Relatório de pendências: geração" },
        { "POST /api/v1/competencias/{id:guid}/fechar", "Competência: fechar o mês" },
    };

    [Theory]
    [MemberData(nameof(EventosDa4G))]
    public void Evento_da_4G_tem_acao_legivel_com_a_rota(string rota, string descricao)
    {
        Rotas.ShouldContain(rota, $"A rota {rota} não existe mais: atualize o mapa.");
        var partes = rota.Split(' ', 2);

        AcoesLegiveis.Montar(partes[0], partes[1][1..]).ShouldBe($"{descricao} ({rota})");
    }

    [Fact]
    public void Toda_chave_do_mapa_e_uma_rota_que_existe()
    {
        AcoesLegiveis.Descricoes.Keys.Where(k => !Rotas.Contains(k)).ShouldBeEmpty();
    }

    [Fact]
    public void Login_e_legivel()
    {
        AcoesLegiveis.Login.ShouldBe("Login (POST /api/v1/auth/login)");
        Rotas.ShouldContain("POST /api/v1/auth/login");
    }

    [Fact]
    public void Rota_sem_descricao_fica_como_antes()
    {
        AcoesLegiveis.Montar("GET", "api/v1/contratos").ShouldBe("GET /api/v1/contratos");
    }

    [Fact]
    public void Descricao_do_controller_substitui_a_do_mapa()
    {
        AcoesLegiveis.Montar("GET", "api/v1/medicao/planilha.xlsx", "Medição: geração da planilha (forçada)")
            .ShouldBe("Medição: geração da planilha (forçada) (GET /api/v1/medicao/planilha.xlsx)");
    }

    [Fact]
    public void Acao_longa_e_cortada_no_tamanho_da_coluna()
    {
        AcoesLegiveis.Montar("GET", new string('a', 400)).Length.ShouldBe(AcoesLegiveis.TamanhoMaximo);
    }
}
