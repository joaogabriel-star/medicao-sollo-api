using System.Globalization;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// 3c-C, B4 (docs/02 3.5-A, 10/12): filtros <c>?tipo=</c> e <c>?q=</c> de <c>GET /paginas-anexas</c>. Puros.
/// </summary>
public static class FiltroPaginasAnexas
{
    /// <summary>
    /// O tipo da página é o informado na confirmação; sem ele, o detectado (B3). "Comparecimento" inclui a declaração:
    /// <c>?tipo=AtestadoComparecimento</c> e <c>?tipo=DeclaracaoComparecimento</c> trazem as duas.
    /// </summary>
    public static bool TipoCorresponde(PaginaAnexa p, TipoAnexo tipo) =>
        (p.TipoAnexo ?? p.TipoDetectado) is { } daPagina && Grupo(daPagina) == Grupo(tipo);

    private static TipoAnexo Grupo(TipoAnexo t) =>
        t == TipoAnexo.DeclaracaoComparecimento ? TipoAnexo.AtestadoComparecimento : t;

    /// <summary>
    /// Busca entre as páginas sem dono: número da página (dentro do item), data lida ("23/11" ou "23/11/2026"), título
    /// detectado ou tipo ("médico", "comparecimento"). Sem acento e sem diferença de maiúsculas. A busca por NOME é a B5
    /// (ainda em proposta): o texto da página não está no banco.
    /// </summary>
    public static bool Busca(PaginaAnexa p, string q)
    {
        var termo = q.Trim();
        if (termo.Length == 0)
        {
            return true;
        }

        if (int.TryParse(termo, NumberStyles.None, CultureInfo.InvariantCulture, out var numero))
        {
            return p.PaginaInicial <= numero && numero <= p.PaginaFinal;
        }

        if (DateOnly.TryParseExact(termo, "dd/MM/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var data))
        {
            return p.DatasLidas.Contains(data);
        }

        if (DiaMesDe(termo) is { } diaMes)
        {
            return p.DatasLidas.Any(d => d.Day == diaMes.Dia && d.Month == diaMes.Mes);
        }

        var normalizado = TextoNormalizado.Normalizar(termo);
        return TextoNormalizado.Normalizar(p.TituloDetectado).Contains(normalizado, StringComparison.Ordinal)
               || ((p.TipoAnexo ?? p.TipoDetectado) is { } tipo && TextoNormalizado.Normalizar(Rotulo(tipo)).Contains(normalizado, StringComparison.Ordinal));
    }

    private static (int Dia, int Mes)? DiaMesDe(string termo)
    {
        var partes = termo.Split('/');
        return partes.Length == 2
               && int.TryParse(partes[0], NumberStyles.None, CultureInfo.InvariantCulture, out var dia)
               && int.TryParse(partes[1], NumberStyles.None, CultureInfo.InvariantCulture, out var mes)
               && dia is >= 1 and <= 31 && mes is >= 1 and <= 12
            ? (dia, mes)
            : null;
    }

    /// <summary>Rótulo em português do tipo, para a busca por palavra.</summary>
    public static string Rotulo(TipoAnexo tipo) => tipo switch
    {
        TipoAnexo.AtestadoMedico => "Atestado médico",
        TipoAnexo.AtestadoComparecimento => "Atestado de comparecimento",
        TipoAnexo.AtestadoAcompanhamento => "Atestado de acompanhamento",
        TipoAnexo.DeclaracaoComparecimento => "Declaração de comparecimento",
        TipoAnexo.AtestadoObito => "Atestado de óbito",
        TipoAnexo.EmailDispensa => "E-mail de dispensa",
        TipoAnexo.AcordoCompensacao => "Acordo de compensação",
        TipoAnexo.Trct => "TRCT termo de rescisão",
        TipoAnexo.ComprovanteQualificacao => "Comprovante de qualificação",
        _ => "Outro",
    };
}
