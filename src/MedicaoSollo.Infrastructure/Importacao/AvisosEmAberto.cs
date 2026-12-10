using System.Globalization;
using System.Text.RegularExpressions;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Importacao;

/// <summary>Um item de página anexa como está AGORA: faixa de páginas, status e se está ligado a uma ocorrência.</summary>
public sealed record PaginaAlvoAviso(int PaginaInicial, int PaginaFinal, StatusVinculo Status, bool LigadaAOcorrencia);

/// <summary>
/// O estado atual dos alvos dos avisos. <paramref name="LinhasResolvidas"/>: linhas da planilha <c>Confirmado</c> ou com
/// observação para o ofício (a mesma regra dos "nomes pendentes", 3c-B). <paramref name="CartoesResolvidos"/>: páginas de
/// cartão cujo dono hoje está confirmado numa linha da planilha.
/// </summary>
public sealed record EstadoAlvosAvisos(
    IReadOnlySet<int> LinhasResolvidas,
    IReadOnlyList<PaginaAlvoAviso> Paginas,
    IReadOnlySet<int> CartoesResolvidos);

/// <summary>
/// Bloco 3c-C, B2 (10/12): na LEITURA, sem reprocessar, tira da lista do último processamento os avisos cujo alvo já foi
/// resolvido na T03. O que fica gravado no processamento não muda.
/// <list type="bullet">
/// <item><c>PLAN_NOME_SEM_VINCULO</c>: a linha foi confirmada (ou anotada para o ofício);</item>
/// <item><c>PONTO_PAGINA_SEM_DONO</c>: a página foi confirmada para alguém ou descartada;</item>
/// <item><c>PONTO_CPF_SEM_POSTO</c>: o dono do cartão foi confirmado numa linha da planilha;</item>
/// <item><c>ANEXO_SEM_OCORRENCIA</c>: a página foi ligada a um dia, descartada ou deixou de estar confirmada.</item>
/// </list>
/// Os outros códigos ficam sempre (dependem de corrigir o arquivo e processar de novo). Alvo que não se acha
/// (local fora do formato, página que não existe mais) também fica: na dúvida, o aviso aparece.
/// </summary>
public static partial class AvisosEmAberto
{
    public static List<ErroImportacao> Filtrar(IEnumerable<ErroImportacao> avisos, EstadoAlvosAvisos estado) =>
        avisos.Where(a => !Resolvido(a, estado)).ToList();

    public static bool Resolvido(ErroImportacao aviso, EstadoAlvosAvisos estado)
    {
        switch (aviso.Codigo)
        {
            case CodigosAvisoPlanilha.NomeSemVinculo:
                return Numero(LinhaPlanilha(), aviso.Local) is { } linha && estado.LinhasResolvidas.Contains(linha);

            case CodigosAvisoPonto.PaginaSemDono:
                return Item(aviso, estado) is { Status: StatusVinculo.Confirmado or StatusVinculo.Descartado };

            case CodigosAvisoPonto.CpfSemPosto:
                return Numero(PaginaPonto(), aviso.Local) is { } pagina && estado.CartoesResolvidos.Contains(pagina);

            case CodigosAvisoAnexo.SemOcorrencia:
                return Item(aviso, estado) is { } item && (item.Status != StatusVinculo.Confirmado || item.LigadaAOcorrencia);

            default:
                return false;
        }
    }

    private static PaginaAlvoAviso? Item(ErroImportacao aviso, EstadoAlvosAvisos estado) =>
        Numero(PaginaPonto(), aviso.Local) is { } pagina
            ? estado.Paginas.FirstOrDefault(p => p.PaginaInicial <= pagina && pagina <= p.PaginaFinal)
            : null;

    private static int? Numero(Regex regra, string local) =>
        regra.Match(local) is { Success: true } m && int.TryParse(m.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? n
            : null;

    // Os formatos do ProcessadorCompetencia (DaPlanilha, DoPonto e o ANEXO_SEM_OCORRENCIA).
    [GeneratedRegex(@"\APlanilha linha (\d{1,7})(?:,|\z)", RegexOptions.CultureInvariant)]
    private static partial Regex LinhaPlanilha();

    [GeneratedRegex(@"\APonto pág\. (\d{1,7})\z", RegexOptions.CultureInvariant)]
    private static partial Regex PaginaPonto();
}
