using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R16 (A, fora do ofício, uma por colaborador): divergência cadastral entre a linha da planilha e o cartão de ponto
/// (o primeiro do colaborador). Compara só quando os dois lados têm o dado:
/// <list type="bullet">
/// <item>nome: normalizado (sem acento, caixa e espaços extras);</item>
/// <item>admissão: as duas datas;</item>
/// <item>cargo: o cargo que o cargo do cartão reconhece (nome ou alias) diferente do cargo da linha;</item>
/// <item>matrícula: só os dígitos, sem zeros à esquerda.</item>
/// </list>
/// O texto diz QUAIS campos divergem, nunca os valores (seriam dados pessoais).
/// </summary>
public static class RegraR16
{
    public const string Titulo = "Divergência cadastral planilha × ponto";

    public static IEnumerable<PendenciaGerada> Gerar(
        IEnumerable<LinhaConferida> linhas, IReadOnlyList<LancamentoPlanilha> lancamentos, IEnumerable<CartaoRegras> cartoes,
        IReadOnlyList<Cargo> cargos)
    {
        var cartaoDe = cartoes.GroupBy(c => c.ColaboradorId).ToDictionary(g => g.Key, g => g.MinBy(c => c.Cartao.Pagina)!.Cartao);
        var lancamentoDa = lancamentos.GroupBy(l => l.LinhaPlanilha).ToDictionary(g => g.Key, g => g.First());

        foreach (var linha in linhas.OrderBy(l => l.Linha.LinhaPlanilha))
        {
            if (!cartaoDe.TryGetValue(linha.Linha.ColaboradorId, out var cartao) ||
                !lancamentoDa.TryGetValue(linha.Linha.LinhaPlanilha, out var lancamento))
            {
                continue;
            }

            var campos = Divergencias(lancamento, cartao, linha.Linha.CargoId, cargos);
            if (campos.Count == 0)
            {
                continue;
            }

            yield return new PendenciaGerada(
                RegraId.R16, null, Severidade.Aviso, linha.Linha.ColaboradorId, [], Titulo,
                $"A linha {linha.Linha.LinhaPlanilha} da planilha e o cartão de ponto da pág. {cartao.Pagina} divergem em: " +
                $"{string.Join(", ", campos)}.",
                LinhaPlanilha: linha.Linha.LinhaPlanilha,
                Paginas: [new PaginaEvidencia(cartao.Pagina, "Cartão de ponto, cabeçalho")]);
        }
    }

    public static List<string> Divergencias(LancamentoPlanilha lancamento, CartaoLido cartao, Guid cargoDaLinha, IReadOnlyList<Cargo> cargos)
    {
        var campos = new List<string>();
        if (!string.IsNullOrWhiteSpace(cartao.Nome) && !string.IsNullOrWhiteSpace(lancamento.NomeNaPlanilha) &&
            TextoNormalizado.NormalizarNome(cartao.Nome) != TextoNormalizado.NormalizarNome(lancamento.NomeNaPlanilha))
        {
            campos.Add("nome");
        }

        if (lancamento.Admissao is { } a && cartao.Admissao is { } b && a != b)
        {
            campos.Add("admissão");
        }

        if (cargos.FirstOrDefault(c => c.Corresponde(cartao.Cargo)) is { } cargoDoCartao && cargoDoCartao.Id != cargoDaLinha)
        {
            campos.Add("cargo");
        }

        var matriculaPlanilha = Digitos(lancamento.MatriculaNaPlanilha);
        var matriculaCartao = Digitos(cartao.Matricula);
        if (matriculaPlanilha.Length > 0 && matriculaCartao.Length > 0 && matriculaPlanilha != matriculaCartao)
        {
            campos.Add("matrícula");
        }

        return campos;
    }

    private static string Digitos(string? texto) =>
        new string((texto ?? "").Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
}
