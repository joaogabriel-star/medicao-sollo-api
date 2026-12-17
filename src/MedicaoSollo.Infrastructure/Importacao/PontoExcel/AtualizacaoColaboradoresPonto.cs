using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>Alguém do Excel do ponto que não está no cadastro (nome e matrícula como vieram no arquivo).</summary>
public sealed record PessoaSemCadastro(string? Nome, string? Matricula);

/// <summary>Colaborador ativo no mês sem nenhum dia no ponto (possível desligamento).</summary>
public sealed record AtivoSemPonto(Guid Id, string Nome, string? Matricula);

public sealed record ResultadoAtualizacaoColaboradores(IReadOnlyList<PessoaSemCadastro> SemCadastro, IReadOnlyList<AtivoSemPonto> AtivosSemPonto);

/// <summary>
/// docs/04 4-H (16/12): a atualização de colaboradores ao importar o ponto. Regra pura; NADA é aplicado sozinho (a tela
/// mostra e a preposta decide).
/// <list type="bullet">
/// <item><b>semCadastro</b>: os não vinculados das importações do mês SEM nenhum candidato no cadastro de hoje (nem pela
/// matrícula, com a regra do vínculo do ponto, nem pelo nome). Quem foi admitido depois da importação sai da lista; quem
/// tem dois candidatos (nome repetido) está no cadastro e também não entra. Sem repetição (matrícula e nome normalizados),
/// por nome sem acento.</item>
/// <item><b>ativosSemPonto</b>: colaboradores com vínculo no mês (admissão até o último dia, ou desconhecida; sem
/// desligamento ou desligamento a partir do dia 1) e nenhum dia do ponto no mês, por nome sem acento.</item>
/// </list>
/// </summary>
public static class AtualizacaoColaboradoresPonto
{
    public static ResultadoAtualizacaoColaboradores Calcular(
        IEnumerable<PessoaSemCadastro> naoVinculados,
        IReadOnlyCollection<Colaborador> colaboradores,
        IReadOnlySet<Guid> comPonto,
        MesCompetencia mes)
    {
        var matriculas = colaboradores
            .SelectMany(c => c.Matriculas.Select(ImportacaoPontoExcel.ChaveMatricula))
            .Where(ImportacaoPontoExcel.VinculaPelaMatricula)
            .ToHashSet(StringComparer.Ordinal);

        bool TemCandidato(PessoaSemCadastro p) =>
            (p.Matricula is { } m && ImportacaoPontoExcel.ChaveMatricula(m) is var chave
                                  && ImportacaoPontoExcel.VinculaPelaMatricula(chave) && matriculas.Contains(chave))
            || (p.Nome is { } nome && colaboradores.Any(c => c.TemNome(nome)));

        var semCadastro = naoVinculados
            .Where(p => !string.IsNullOrWhiteSpace(p.Nome) || !string.IsNullOrWhiteSpace(p.Matricula))
            .GroupBy(p => (ImportacaoPontoExcel.ChaveMatricula(p.Matricula), TextoNormalizado.NormalizarNome(p.Nome ?? string.Empty)))
            .Select(g => g.First())
            .Where(p => !TemCandidato(p))
            .OrderBy(p => TextoNormalizado.Normalizar(p.Nome), StringComparer.Ordinal)
            .ThenBy(p => p.Matricula, StringComparer.Ordinal)
            .ToList();

        var ativosSemPonto = colaboradores
            .Where(c => (c.Admissao is null || c.Admissao <= mes.UltimoDia) && (c.Demissao is null || c.Demissao >= mes.PrimeiroDia)
                        && !comPonto.Contains(c.Id))
            .OrderBy(c => TextoNormalizado.Normalizar(c.Nome), StringComparer.Ordinal)
            .ThenBy(c => c.Id)
            .Select(c => new AtivoSemPonto(c.Id, c.Nome, c.Matriculas.FirstOrDefault()))
            .ToList();

        return new ResultadoAtualizacaoColaboradores(semCadastro, ativosSemPonto);
    }
}
