using System.Globalization;
using System.Text;
using System.Text.Json;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Tests.Importacao.Ponto;

/// <summary>
/// Fixture JSON do ponto fictício: uma palavra por linha, para dar para revisar e comparar no diff.
/// Para regerar depois de mudar o <see cref="GeradorFixturePonto"/>:
/// <c>$env:GERAR_FIXTURES_PONTO = "1"</c> e rodar o teste <c>Fixture_json_corresponde_ao_gerador</c>.
/// </summary>
internal static class FixturePonto
{
    public const string VariavelGerar = "GERAR_FIXTURES_PONTO";

    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web);

    public static string Caminho =>
        Path.Combine(Repositorio.Raiz, "tests", "MedicaoSollo.Tests", "Importacao", "Ponto", "Fixtures", "ponto-ficticio.json");

    public static IReadOnlyList<PaginaPdf> Carregar()
    {
        if (!File.Exists(Caminho))
        {
            throw new FileNotFoundException(
                $"Fixture não encontrada. Gere com $env:{VariavelGerar} = \"1\" e o teste Fixture_json_corresponde_ao_gerador.", Caminho);
        }

        return JsonSerializer.Deserialize<List<PaginaPdf>>(File.ReadAllText(Caminho), Opcoes)
               ?? throw new InvalidDataException("Fixture vazia.");
    }

    public static string Serializar(IReadOnlyList<PaginaPdf> paginas)
    {
        var sb = new StringBuilder("[\n");
        for (var i = 0; i < paginas.Count; i++)
        {
            var p = paginas[i];
            sb.Append("  {\n");
            sb.Append(CultureInfo.InvariantCulture, $"    \"numero\": {p.Numero}, \"largura\": {p.Largura}, \"altura\": {p.Altura},\n");
            Lista(sb, "palavras", p.Palavras, ",");
            Lista(sb, "palavrasGiradas", p.PalavrasGiradas, string.Empty);
            sb.Append(i < paginas.Count - 1 ? "  },\n" : "  }\n");
        }

        sb.Append("]\n");
        return sb.ToString();
    }

    private static void Lista(StringBuilder sb, string nome, IReadOnlyList<PalavraPdf> palavras, string sufixo)
    {
        if (palavras.Count == 0)
        {
            sb.Append(CultureInfo.InvariantCulture, $"    \"{nome}\": []{sufixo}\n");
            return;
        }

        sb.Append(CultureInfo.InvariantCulture, $"    \"{nome}\": [\n");
        for (var j = 0; j < palavras.Count; j++)
        {
            sb.Append("      ").Append(JsonSerializer.Serialize(palavras[j], Opcoes)).Append(j < palavras.Count - 1 ? ",\n" : "\n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"    ]{sufixo}\n");
    }
}
