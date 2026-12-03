using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

internal static class TextoPdf
{
    /// <summary>
    /// O Tirvu imita negrito escrevendo cada letra 3 vezes: "CCCPPPFFF:::" → "CPF:".
    /// Só desfaz quando TODOS os caracteres vêm em trincas iguais.
    /// </summary>
    public static string Destriplicar(string texto)
    {
        if (texto.Length < 3 || texto.Length % 3 != 0)
        {
            return texto;
        }

        for (var i = 0; i < texto.Length; i += 3)
        {
            if (texto[i] != texto[i + 1] || texto[i] != texto[i + 2])
            {
                return texto;
            }
        }

        return string.Concat(Enumerable.Range(0, texto.Length / 3).Select(i => texto[i * 3]));
    }

    /// <summary>Forma de comparação: sem acentos, maiúsculas, espaços únicos.</summary>
    public static string Norm(string texto) => TextoNormalizado.Normalizar(texto);

    /// <summary>Normaliza e troca tudo o que não é letra ou dígito por espaço ("SILVA," → "SILVA"). Para achar nomes.</summary>
    public static string Limpar(string texto) =>
        Norm(new string(Norm(texto).Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()));
}
