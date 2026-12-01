using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Auditoria;

/// <summary>
/// Registro de acesso exigido pelo Contrato, cláusula 11.10 (docs/01 seção 10).
/// Gravado em toda escrita e em todo GET que devolve dados de colaborador.
/// Nunca é alterado nem apagado.
/// </summary>
public sealed class LogAcesso : EntidadeBase
{
    public Guid UsuarioId { get; set; }

    /// <summary>Nome do usuário no momento do acesso (desnormalizado de propósito).</summary>
    public string UsuarioNome { get; set; } = string.Empty;

    public Perfil Perfil { get; set; }

    /// <summary>Método + rota. Ex.: "PUT /api/v1/contratos/{contratoId:guid}/parametros".</summary>
    public string Acao { get; set; } = string.Empty;

    public string Entidade { get; set; } = string.Empty;
    public string? EntidadeId { get; set; }
    public string? Finalidade { get; set; }
    public string Ip { get; set; } = string.Empty;
    public DateTimeOffset Em { get; set; }

    /// <summary>Código HTTP da resposta. Nulo se a ação terminou em exceção.</summary>
    public int? StatusHttp { get; set; }

    /// <summary>JSON livre com detalhes (ex.: valor antigo e novo dos parâmetros).</summary>
    public string? Detalhes { get; set; }
}
