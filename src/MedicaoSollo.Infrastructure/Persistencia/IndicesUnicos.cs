using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace MedicaoSollo.Infrastructure.Persistencia;

/// <summary>
/// Índices únicos que a API traduz em resposta de negócio quando dois pedidos simultâneos passam pela mesma
/// checagem e só o banco percebe o conflito (docs/02 seção 3.5-A: 422 também na disputa simultânea).
/// </summary>
public static class IndicesUnicos
{
    /// <summary>Um colaborador só fica Confirmado em uma linha da mesma planilha.</summary>
    public const string ColaboradorConfirmadoNaPlanilha = "ix_lancamento_planilha_colaborador_confirmado";

    /// <summary>O CPF é único por contrato (D10).</summary>
    public const string CpfNoContrato = "ix_colaborador_contrato_id_cpf";

    /// <summary>O e-mail do usuário é único (D35, POST /usuarios).</summary>
    public const string EmailUsuario = "ix_usuario_email";

    /// <summary>Um dia do Excel do ponto por colaborador e data (docs/04 4-D; duas importações ao mesmo tempo = 409).</summary>
    public const string DiaPontoExcel = "ix_dia_ponto_excel_colaborador_id_data";

    /// <summary>Um texto (pela chave normalizada) por contrato na tabela de traduções do ponto (docs/04 4-D).</summary>
    public const string TraducaoOcorrenciaPonto = "ix_traducao_ocorrencia_ponto_contrato_id_chave";

    /// <summary>Uma decisão da conferência por colaborador e data (docs/04 4-E; dois PUT ao mesmo tempo = 409).</summary>
    public const string DecisaoConferencia = "ix_decisao_conferencia_colaborador_id_data";

    /// <summary>Um conjunto de parâmetros da medição por contrato e mês (docs/04 4-F; dois PUT ao mesmo tempo = 409).</summary>
    public const string ParametrosMedicaoMes = "ix_parametros_medicao_mes_contrato_id_mes";

    /// <summary>O <see cref="DbUpdateException"/> veio da violação do índice único <paramref name="indice"/>.</summary>
    public static bool Violou(DbUpdateException erro, string indice) =>
        erro.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg &&
        string.Equals(pg.ConstraintName, indice, StringComparison.Ordinal);
}
