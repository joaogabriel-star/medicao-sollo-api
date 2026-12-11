using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Api.Comum;

/// <summary>
/// D35 (docs/04 seção 4): <c>GET /colaboradores?q=&amp;ativo=</c>. Puro, em memória (um contrato tem algumas centenas de
/// colaboradores). A busca vai no CPF completo do cadastro, mas a resposta só traz o <c>cpfMascarado</c>.
/// </summary>
public static class BuscaColaboradores
{
    /// <summary>Ativo = sem desligamento ou com desligamento de hoje em diante (o mesmo critério do <c>?ativo=</c> antigo).</summary>
    public static bool Ativo(Colaborador c, DateOnly hoje) => c.Demissao is null || c.Demissao >= hoje;

    /// <summary>Filtra e ordena por nome (sem acento), depois id.</summary>
    public static List<Colaborador> Filtrar(IEnumerable<Colaborador> todos, string? q, bool? ativo, DateOnly hoje) =>
        todos
            .Where(c => ativo is null || Ativo(c, hoje) == ativo)
            .Where(c => string.IsNullOrWhiteSpace(q) || Corresponde(c, q))
            .OrderBy(c => c.NomeNormalizado, StringComparer.Ordinal)
            .ThenBy(c => c.Id)
            .ToList();

    /// <summary>
    /// Nome (sem acento, em qualquer parte, também os nomes alternativos confirmados), matrícula (em qualquer parte) ou,
    /// quando o termo só tem dígitos e pontuação de CPF, os dígitos do CPF (a partir de 3).
    /// </summary>
    public static bool Corresponde(Colaborador c, string q)
    {
        var termo = q.Trim();
        if (termo.Length == 0)
        {
            return true;
        }

        var digitos = Cpf.Digitos(termo);
        var pareceCpf = termo.All(ch => char.IsAsciiDigit(ch) || ch is '.' or '-' or ' ');
        if (pareceCpf && digitos.Length >= 3 && Cpf.Digitos(c.Cpf).Contains(digitos, StringComparison.Ordinal))
        {
            return true;
        }

        var matricula = TextoNormalizado.LimparEspacos(termo);
        if (c.Matriculas.Any(m => m.Contains(matricula, StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        var nome = TextoNormalizado.Normalizar(termo);
        var nomeSemPontuacao = TextoNormalizado.NormalizarNome(termo);
        return c.NomeNormalizado.Contains(nome, StringComparison.Ordinal)
               || (nomeSemPontuacao.Length > 0 && c.NomesAlternativos.Any(n => n.Contains(nomeSemPontuacao, StringComparison.Ordinal)));
    }
}
