namespace MedicaoSollo.Api.Auditoria;

/// <summary>
/// docs/04 4-G, Auditoria (T10): a <c>acao</c> do LogAcesso em texto legível, sem nome, CPF, observação nem motivo.
/// Formato: <c>"{descrição} ({MÉTODO} /{rota})"</c>, por exemplo
/// <c>"Registro de ausência: criar (POST /api/v1/registros-ausencia)"</c>. O método e a rota continuam no texto (a
/// auditoria antiga e os filtros por rota seguem valendo); rota sem descrição fica como antes (<c>"GET /api/v1/..."</c>).
/// <para>
/// Descrição variável (ex.: "(forçada)") vem de <see cref="FiltroAuditoria.ChaveAcao"/>, que o controller preenche só
/// com texto fixo, nunca com dado digitado.
/// </para>
/// </summary>
public static class AcoesLegiveis
{
    /// <summary>Tamanho da coluna <c>log_acesso.acao</c>.</summary>
    public const int TamanhoMaximo = 300;

    public const string Login = "Login (POST /api/v1/auth/login)";

    /// <summary>Os eventos da 4-G (e outras escritas do fluxo novo), pela chave <c>"{MÉTODO} /{rota}"</c> do ASP.NET.</summary>
    public static readonly IReadOnlyDictionary<string, string> Descricoes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        // Registro de ausência
        ["POST /api/v1/registros-ausencia"] = "Registro de ausência: criar",
        ["PUT /api/v1/registros-ausencia/{registroId:guid}"] = "Registro de ausência: editar",
        ["DELETE /api/v1/registros-ausencia/{registroId:guid}"] = "Registro de ausência: excluir",
        ["POST /api/v1/registros-ausencia/{registroId:guid}/confirmar"] = "Registro de ausência: confirmar",
        ["POST /api/v1/registros-ausencia/{registroId:guid}/devolver"] = "Registro de ausência: devolver",

        // Conferência e ponto
        ["PUT /api/v1/conferencia/decisao"] = "Conferência: decisão do dia",
        ["POST /api/v1/ponto/importar"] = "Ponto: importação",
        ["PUT /api/v1/ponto/traducoes"] = "Ponto: tabela de traduções",

        // Cadastros
        ["PUT /api/v1/cargos/{cargoId:guid}/valores"] = "Cargo: valores do posto, remuneração e VA",
        ["POST /api/v1/contratos/{contratoId:guid}/cargos/{cargoId:guid}/valores"] = "Cargo: valor vigente",
        ["PUT /api/v1/contratos/{contratoId:guid}/parametros"] = "Contrato: parâmetros",
        ["POST /api/v1/colaboradores"] = "Colaborador: cadastrar",
        ["PUT /api/v1/colaboradores/{colaboradorId:guid}"] = "Colaborador: editar",
        ["POST /api/v1/colaboradores/importar-planilha"] = "Colaboradores: importação da planilha",
        ["POST /api/v1/colaboradores/importar-ativos"] = "Colaboradores: importação da aba ATIVOS",
        ["POST /api/v1/usuarios"] = "Usuário: criar",
        ["PUT /api/v1/usuarios/{usuarioId:guid}"] = "Usuário: editar",
        ["POST /api/v1/usuarios/{usuarioId:guid}/redefinir-senha"] = "Usuário: redefinir senha",

        // Medição
        ["PUT /api/v1/medicao/parametros"] = "Medição: parâmetros do mês (obsoleto)",
        ["GET /api/v1/medicao/planilha.xlsx"] = "Medição: geração da planilha",
        ["GET /api/v1/medicao/atestados.pdf"] = "Medição: PDF dos atestados",
        ["GET /api/v1/medicao/pontos-cobertura.pdf"] = "Medição: PDF dos pontos das coberturas",

        // Leituras com dado de colaborador (4-H)
        ["GET /api/v1/alertas"] = "Alertas do mês",
        ["GET /api/v1/conferencia/colaboradores"] = "Conferência: por colaborador",
        ["GET /api/v1/ponto/atualizacao-colaboradores"] = "Ponto: atualização de colaboradores",

        // Pendências, saídas e fechamento (4-G)
        ["POST /api/v1/competencias/{id:guid}/pendencias"] = "Pendência: criar manual",
        ["POST /api/v1/competencias/{id:guid}/pendencias/decisao-lote"] = "Pendências: decisão em lote",
        ["POST /api/v1/pendencias/{pendenciaId:guid}/resposta-sollo"] = "Pendência: resposta da Sollo",
        ["POST /api/v1/pendencias/{pendenciaId:guid}/decisao"] = "Pendência: decisão",
        ["POST /api/v1/pendencias/{pendenciaId:guid}/reabrir"] = "Pendência: reabrir",
        ["POST /api/v1/competencias/{id:guid}/saidas/oficio"] = "Ofício: geração da minuta",
        ["POST /api/v1/competencias/{id:guid}/saidas/relatorio-pendencias"] = "Relatório de pendências: geração",
        ["POST /api/v1/competencias/{id:guid}/fechar"] = "Competência: fechar o mês",
    };

    /// <summary>
    /// A <c>acao</c> do log. <paramref name="descricao"/> (de <see cref="FiltroAuditoria.ChaveAcao"/>) substitui a do mapa.
    /// </summary>
    public static string Montar(string metodo, string? template, string? descricao = null)
    {
        var rota = $"{metodo} /{template}";
        var texto = descricao ?? Descricoes.GetValueOrDefault(rota);
        var acao = texto is null ? rota : $"{texto} ({rota})";
        return acao.Length <= TamanhoMaximo ? acao : acao[..TamanhoMaximo];
    }
}
