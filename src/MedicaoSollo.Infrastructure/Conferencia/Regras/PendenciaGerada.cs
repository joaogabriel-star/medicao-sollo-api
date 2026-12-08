using System.Globalization;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// O que uma regra achou, antes de virar <see cref="Pendencia"/>. Sem nome nem CPF: o texto cita só datas, linha da
/// planilha, página do PDF e valores; o colaborador vai no <see cref="ColaboradorId"/>.
/// </summary>
/// <param name="Variante">
/// Distingue achados diferentes da mesma regra para o mesmo colaborador (R09 "a-mais" × "abaixo"; R14 "sem-cartao" ×
/// "sem-linha"; R19 "calculo" × "tabela"). Entra na chave; nulo nas demais.
/// </param>
public sealed record PendenciaGerada(
    RegraId Regra,
    string? Variante,
    Severidade Severidade,
    Guid? ColaboradorId,
    IReadOnlyList<DateOnly> Datas,
    string Titulo,
    string Texto,
    int? LinhaPlanilha = null,
    DadosPendencia? Dados = null,
    decimal? GlosaSugerida = null,
    bool Advertencia = false)
{
    public int SecaoOficio => CatalogoRegras.SecaoOficio(Regra);

    public string Chave => ChavePendencia.Montar(Regra, Variante, ColaboradorId, CatalogoRegras.ChaveComDatas(Regra) ? Datas : Array.Empty<DateOnly>());
}

/// <summary>
/// Identidade da pendência automática (docs/02 seção 3.8): regra, colaborador e datas ordenadas, dentro da competência
/// (o índice único é (competência, chave)). Granularidade de cada regra no <see cref="CatalogoRegras"/> (Q4): nas regras
/// por colaborador, as datas ficam FORA da chave, para a pendência continuar a mesma quando os dias mudam.
/// Formato: <c>R01|{colaboradorId}|2026-11-03</c>; com variante, <c>R09:a-mais|{colaboradorId}|</c>.
/// </summary>
public static class ChavePendencia
{
    public static string Montar(RegraId regra, string? variante, Guid? colaboradorId, IEnumerable<DateOnly> datas)
    {
        var prefixo = variante is null ? regra.ToString() : $"{regra}:{variante}";
        var dias = string.Join(",", datas.Distinct().Order().Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        return $"{prefixo}|{colaboradorId?.ToString() ?? "-"}|{dias}";
    }
}

/// <summary>
/// Seção do ofício (docs/02 seção 3.8, estrutura do Ofício 33) e granularidade da chave (Q4) de cada regra.
/// O ofício só leva severidade Pendência: avisos (R09 "abaixo", R16, R19, R20) ficam fora, salvo se promovidos a manual.
/// </summary>
public static class CatalogoRegras
{
    /// <summary>
    /// Mapa da seção 3.8 (coordenação, 08/12): a R14 vai para a seção 2, e os avisos R16, R19 e R20 também, porque só
    /// entram no ofício quando promovidos a pendência manual, e aí vão para a seção 2.
    /// </summary>
    public static int SecaoOficio(RegraId regra) => regra switch
    {
        RegraId.R07 => 1,
        RegraId.R01 or RegraId.R10 => 3,
        RegraId.R11 or RegraId.R12 => 4,
        _ => 2, // R02, R04, R05, R06, R08, R09, R13, R14, R15, R21; avisos R16, R19, R20
    };

    /// <summary>
    /// Q4: por dia (R01, R05, R06, R12, R21) e por período contínuo (R02, R08, R10) levam as datas na chave;
    /// por colaborador (R04 desde 08/12, R07, R09, R11, R13, R14, R15, R16, R19) não.
    /// </summary>
    public static bool ChaveComDatas(RegraId regra) => regra is
        RegraId.R01 or RegraId.R05 or RegraId.R06 or RegraId.R12 or RegraId.R21 or
        RegraId.R02 or RegraId.R08 or RegraId.R10;
}

/// <summary>Formatação dos textos padrão (pt-BR), igual em todas as regras.</summary>
internal static class TextoPendencia
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>"03/11/2026", "03/11/2026 e 05/11/2026" ou "03/11/2026, 05/11/2026 e 06/11/2026".</summary>
    public static string Lista(IReadOnlyList<DateOnly> datas) =>
        datas.Count <= 1
            ? string.Join("", datas.Select(Data))
            : $"{string.Join(", ", datas.Take(datas.Count - 1).Select(Data))} e {Data(datas[^1])}";

    public static string Dias(decimal dias) => dias == 1m ? "1 dia" : $"{dias.ToString("0.##", PtBr)} dias";

    public static string Reais(decimal valor) => $"R$ {valor.ToString("N2", PtBr)}";
}
