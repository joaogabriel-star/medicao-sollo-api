using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Importacao.Planilha;

/// <summary>Campos lidos da planilha. A coluna de cada um é achada pelo TÍTULO, não pela letra (docs/01 seção 5.1).</summary>
public enum CampoPlanilha
{
    MesReferencia, Posto, Cargo, ValorPosto, Remuneracao, Matricula, Nome, Admissao, Demissao, DiasFaturados,
    FaltaDias, FaltaHoras, FaltaMinutos, Cobertura, TotalPosto, OptanteVt, ValorVaDia, DiasVa, TotalVa, DescontoVaDias,
    ValorVtGo, DescontoVtDias, Observacao, SalarioBruto, DecimoTerceiro, Ferias, AdicionalFgts, GrupoA, TotalProvisionado,
}

/// <summary>
/// Como reconhecer cada título (já normalizado: sem acento, maiúsculas, espaços únicos). Títulos de agosto/2026:
/// ver a saída da ferramenta de inspeção. Os percentuais ("13° SALARIO (8,33%)") podem mudar, então o casamento
/// é pelo começo do título. <see cref="Obrigatoria"/>: sem a coluna, o processamento para (PLAN_COLUNA_AUSENTE).
/// </summary>
internal sealed record DefinicaoColuna(CampoPlanilha Campo, string Titulo, bool Obrigatoria, bool Exato = false)
{
    public bool Casa(string tituloNormalizado) =>
        Exato ? tituloNormalizado == Titulo : tituloNormalizado.StartsWith(Titulo, StringComparison.Ordinal);
}

internal static class ColunasPlanilha
{
    public const string TituloNome = "NOME";
    public const string TituloFaltaDias = "FALTA (DIA)";

    public static readonly IReadOnlyList<DefinicaoColuna> Todas =
    [
        // Cadastro e lançamentos do mês: obrigatórios.
        new(CampoPlanilha.Nome, TituloNome, Obrigatoria: true, Exato: true),
        new(CampoPlanilha.Cargo, "CARGO", Obrigatoria: true, Exato: true),
        new(CampoPlanilha.Admissao, "DATA DE ADMISSAO", Obrigatoria: true),
        new(CampoPlanilha.Demissao, "DATA DE DEMISSAO", Obrigatoria: true),
        new(CampoPlanilha.FaltaDias, TituloFaltaDias, Obrigatoria: true),
        new(CampoPlanilha.FaltaHoras, "FALTA (HORA)", Obrigatoria: true),
        new(CampoPlanilha.FaltaMinutos, "FALTA (MINUTO)", Obrigatoria: true),
        new(CampoPlanilha.Cobertura, "COBERTURA", Obrigatoria: true, Exato: true),
        new(CampoPlanilha.OptanteVt, "OPTANTE DE VT", Obrigatoria: true),

        // Opcionais: ajudam no vínculo e na conferência, mas sem eles a leitura segue.
        new(CampoPlanilha.Matricula, "MATRICULA", Obrigatoria: false),
        new(CampoPlanilha.MesReferencia, "MES DE REFERENCIA", Obrigatoria: false),
        new(CampoPlanilha.Posto, "POSTOS EFETIVOS", Obrigatoria: false),
        new(CampoPlanilha.Observacao, "OBSERVAC", Obrigatoria: false), // OBSERVACAO ou OBSERVACOES

        // Calculadas pela Sollo (só para comparar, R19).
        new(CampoPlanilha.ValorPosto, "VALOR DO POSTO", Obrigatoria: false),
        new(CampoPlanilha.Remuneracao, "VALOR DA REMUNERACAO", Obrigatoria: false),
        new(CampoPlanilha.DiasFaturados, "QUANTIDADE DE DIAS", Obrigatoria: false),
        new(CampoPlanilha.TotalPosto, "TOTAL DO POSTO", Obrigatoria: false),
        new(CampoPlanilha.ValorVaDia, "VALOR DO VA", Obrigatoria: false),
        new(CampoPlanilha.DiasVa, "QNT DIAS VA", Obrigatoria: false),
        new(CampoPlanilha.TotalVa, "VALOR TOTAL DO VA", Obrigatoria: false),
        new(CampoPlanilha.DescontoVaDias, "DESCONTO DE VA", Obrigatoria: false),
        new(CampoPlanilha.ValorVtGo, "VALOR DO VT", Obrigatoria: false),
        new(CampoPlanilha.DescontoVtDias, "DESCONTO DE VT", Obrigatoria: false),
        new(CampoPlanilha.SalarioBruto, "SALARIO BRUTO", Obrigatoria: false),
        new(CampoPlanilha.DecimoTerceiro, "13", Obrigatoria: false),
        new(CampoPlanilha.Ferias, "FERIAS E ADICIONAL", Obrigatoria: false),
        new(CampoPlanilha.AdicionalFgts, "ADICIONAL DO FGTS", Obrigatoria: false),
        new(CampoPlanilha.GrupoA, "GRUPO A", Obrigatoria: false),
        new(CampoPlanilha.TotalProvisionado, "TOTAL A SER PROVISIONADO", Obrigatoria: false),
    ];

    /// <summary>A linha de cabeçalho é a que tem "NOME" e "FALTA (DIA)" (docs/02 seção 5).</summary>
    public static bool PareceCabecalho(IEnumerable<string> titulosNormalizados)
    {
        var titulos = titulosNormalizados.ToList();
        return titulos.Contains(TituloNome) && titulos.Any(t => t.StartsWith(TituloFaltaDias, StringComparison.Ordinal));
    }

    /// <summary>
    /// Para cada campo, a primeira coluna (da esquerda para a direita) cujo título casa. Uma coluna serve a um campo só,
    /// e as definições exatas e mais longas têm preferência ("VALOR TOTAL DO VA" não vira "VALOR DO VA").
    /// </summary>
    public static Dictionary<CampoPlanilha, (int Coluna, string Titulo)> Mapear(IReadOnlyList<(int Coluna, string Titulo)> cabecalho)
    {
        var usadas = new HashSet<int>();
        var mapa = new Dictionary<CampoPlanilha, (int, string)>();
        foreach (var def in Todas.OrderByDescending(d => d.Exato).ThenByDescending(d => d.Titulo.Length))
        {
            var achada = cabecalho.Where(c => !usadas.Contains(c.Coluna) && def.Casa(c.Titulo)).OrderBy(c => c.Coluna).ToList();
            if (achada.Count == 0)
            {
                continue;
            }

            mapa[def.Campo] = achada[0];
            usadas.Add(achada[0].Coluna);
        }

        return mapa;
    }

    public static string Normalizar(string? titulo) => TextoNormalizado.Normalizar(titulo);
}
