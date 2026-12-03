using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Contratos;

/// <summary>
/// Quem opera o envio da competência (docs/02 v0.7, revisão de 03/12; seção 6).
/// Nas Fases 1 e 2 a fiscalização (O F G) opera o envio. A Sollo só opera quando o contrato tem
/// <c>solloOperaEnvio = true</c> (Fase 3 em diante, D26). Regra única, usada pela máquina de estados
/// (<c>acoesPermitidas</c>), pelos controllers (403) e pelo <c>ContratoDto.acoesPermitidas</c>.
/// </summary>
public static class OperacaoEnvio
{
    /// <summary>
    /// Criar competência, enviar e excluir arquivos, processar (em qualquer status) e <c>enviar</c>.
    /// </summary>
    public static bool Permitida(Perfil perfil, bool solloOperaEnvio) => perfil switch
    {
        Perfil.Operador or Perfil.Fiscal or Perfil.Gestor => true,
        Perfil.Sollo => solloOperaEnvio,
        _ => false,
    };

    /// <summary>Ver vínculos da planilha e páginas anexas: O F G L sempre; a Sollo só com <c>solloOperaEnvio</c>.</summary>
    public static bool PodeVerVinculosEPaginas(Perfil perfil, bool solloOperaEnvio) =>
        perfil == Perfil.Leitura || Permitida(perfil, solloOperaEnvio);
}
