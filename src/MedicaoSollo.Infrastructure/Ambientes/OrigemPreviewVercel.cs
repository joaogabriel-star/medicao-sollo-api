using System.Text.RegularExpressions;

namespace MedicaoSollo.Infrastructure.Ambientes;

/// <summary>
/// D33 (10/12): o CORS aceita, além de <c>Cors:Origins</c>, o link fixo do preview de cada branch do front deste projeto na
/// Vercel: <c>https://medicao-sollo-web-git-&lt;branch&gt;-joaogabriel-stars-projects.vercel.app</c>. Correspondência
/// exata: https, sem porta, sem caminho, sem barra no fim; o branch só com letras minúsculas, dígitos e hífens simples
/// (é como a Vercel monta o link). Nenhum outro subdomínio da Vercel passa.
/// </summary>
public static partial class OrigemPreviewVercel
{
    public const string Padrao = "https://medicao-sollo-web-git-*-joaogabriel-stars-projects.vercel.app";

    public static bool Aceita(string? origem) => origem is not null && Regra().IsMatch(origem);

    // \z (não $): o $ aceitaria um "\n" no fim.
    [GeneratedRegex(@"\Ahttps://medicao-sollo-web-git-[a-z0-9]+(?:-[a-z0-9]+)*-joaogabriel-stars-projects\.vercel\.app\z",
        RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 100)]
    private static partial Regex Regra();
}
