using System.Data;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Infrastructure.Importacao.PontoExcel;

/// <summary>Contagens da conferência de sanidade do Excel do ponto (4-D bis, passo 3). Nenhum nome nem matrícula.</summary>
public sealed record RelatorioVerificacaoPonto(
    string Mes,
    int LinhasLidas,
    int Colaboradores,
    int Vinculados,
    int NaoVinculados,
    int LinhasNaoVinculadas,
    int DiasAceitos,
    DateOnly? DataCorte,
    int DiasComBatidaEditada,
    int FolgasPorCargaZero,
    IReadOnlyList<(SituacaoDiaPonto Situacao, int Quantidade)> Situacoes,
    IReadOnlyList<(string Motivo, int Quantidade)> Rejeicoes,
    IReadOnlyList<TextoCargaContado> NaoReconhecidas);

/// <summary>
/// 4-D bis, passo 3: a parte pura do comando <c>verificar-ponto</c>. Usa a MESMA leitura
/// (<see cref="LeitorPontoExcel"/>) e a MESMA regra (<see cref="ImportacaoPontoExcel"/>) da rota de importação, mas não
/// grava nada: só conta. A saída nunca traz nome nem matrícula; os textos não reconhecidos só aparecem se pedidos
/// (são texto livre do arquivo).
/// </summary>
public static class VerificacaoPonto
{
    /// <summary>Os códigos de rejeição, na ordem de verificação (4-D bis, regra 11).</summary>
    private static readonly string[] Motivos =
    [
        MotivosRejeicaoPonto.DataInvalida, MotivosRejeicaoPonto.DataForaDoMes,
        MotivosRejeicaoPonto.HoraInvalida, MotivosRejeicaoPonto.DiaRepetido,
    ];

    /// <summary>
    /// Lê do banco, numa transação <c>READ ONLY</c> (o Postgres recusa qualquer escrita), os colaboradores e as traduções
    /// do contrato do seed (22/2025). Null se o contrato não existe neste banco. Nunca grava.
    /// </summary>
    public static async Task<(IReadOnlyList<Colaborador> Colaboradores, IReadOnlyList<TraducaoOcorrenciaPonto> Traducoes)?> LerDoBancoAsync(
        MedicaoSolloDbContext db, CancellationToken ct)
    {
        await using var transacao = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", ct);
        try
        {
            var contratoId = await db.Contratos.AsNoTracking()
                .Where(c => c.Numero == DadosSeed.NumeroContrato)
                .Select(c => (Guid?)c.Id)
                .SingleOrDefaultAsync(ct);
            if (contratoId is null)
            {
                return null;
            }

            var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => c.ContratoId == contratoId).ToListAsync(ct);
            var traducoes = await db.TraducoesOcorrenciaPonto.AsNoTracking().Where(t => t.ContratoId == contratoId).ToListAsync(ct);
            return (colaboradores, traducoes);
        }
        finally
        {
            await transacao.RollbackAsync(CancellationToken.None);
        }
    }

    /// <summary>O índice do seed da 4-D bis (opção <c>--traducoes-padrao</c>).</summary>
    public static IReadOnlyDictionary<string, TipoTraducaoPonto> IndiceSeed() => TraducaoOcorrenciaPonto.Seed
        .GroupBy(s => ClassificacaoDiaPonto.ChaveTexto(s.Texto))
        .ToDictionary(g => g.Key, g => g.First().Tipo);

    /// <summary>O mês com mais linhas datadas (empate: o mais antigo). Null sem nenhuma data.</summary>
    public static MesCompetencia? MesMaisFrequente(IEnumerable<LinhaPontoExcel> linhas) => linhas
        .Where(l => l.Data is not null)
        .GroupBy(l => (l.Data!.Value.Year, l.Data!.Value.Month))
        .OrderByDescending(g => g.Count())
        .ThenBy(g => g.Key)
        .Select(g => (MesCompetencia?)MesCompetencia.De(g.Key.Year, g.Key.Month))
        .FirstOrDefault();

    public static RelatorioVerificacaoPonto Montar(
        IReadOnlyList<LinhaPontoExcel> linhas, ResultadoImportacaoPonto resultado, MesCompetencia mes)
    {
        var pessoas = linhas
            .Select(l => (ImportacaoPontoExcel.ChaveMatricula(l.Matricula), TextoNormalizado.NormalizarNome(l.Nome)))
            .Distinct()
            .Count();
        var naoVinculados = resultado.NaoVinculados.Select(n => (n.Matricula, n.Nome)).ToHashSet();
        var porSituacao = resultado.Dias.GroupBy(d => d.Situacao).ToDictionary(g => g.Key, g => g.Count());
        var porMotivo = resultado.Rejeitadas.GroupBy(r => r.Motivo).ToDictionary(g => g.Key, g => g.Count());

        return new RelatorioVerificacaoPonto(
            mes.ToString(),
            linhas.Count,
            pessoas,
            resultado.Colaboradores.Count,
            resultado.NaoVinculados.Count,
            linhas.Count(l => naoVinculados.Contains((l.Matricula, l.Nome))),
            resultado.Dias.Count,
            resultado.DataCorte,
            resultado.Dias.Count(d => d.Dados.BatidaEditada),
            resultado.Dias.Count(d => d.Situacao == SituacaoDiaPonto.Folga && d.Dados.CargaMinutos == 0),
            Enum.GetValues<SituacaoDiaPonto>().Select(s => (s, porSituacao.GetValueOrDefault(s))).ToList(),
            Motivos.Select(m => (m, porMotivo.GetValueOrDefault(m)))
                .Concat(porMotivo.Where(p => !Motivos.Contains(p.Key)).Select(p => (p.Key, p.Value)))
                .ToList(),
            resultado.NaoReconhecidas);
    }

    /// <summary>
    /// As linhas da tela. Sem <paramref name="mostrarTextos"/>, cada texto não reconhecido aparece só como posição,
    /// quantidade e tamanho (o texto é livre e pode trazer dado pessoal).
    /// </summary>
    public static IReadOnlyList<string> Linhas(RelatorioVerificacaoPonto r, string origemTraducoes, int traducoes, bool mostrarTextos)
    {
        var saida = new List<string>
        {
            $"Mês considerado: {r.Mes}",
            $"Traduções usadas: {traducoes} ({origemTraducoes})",
            $"Linhas lidas: {r.LinhasLidas}",
            $"Colaboradores no arquivo (matrícula + nome distintos): {r.Colaboradores}",
            $"Vinculados (com pelo menos um dia aceito): {r.Vinculados}",
            $"Não vinculados: {r.NaoVinculados} ({r.LinhasNaoVinculadas} linhas)",
            $"Dias aceitos: {r.DiasAceitos}",
            $"Data de corte: {(r.DataCorte is { } corte ? corte.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture) : "nenhuma (sem batida)")}",
            $"Dias com batida editada (*): {r.DiasComBatidaEditada}",
            "Situação dos dias aceitos:",
        };
        saida.AddRange(r.Situacoes.Select(s => $"  {s.Situacao}: {s.Quantidade}"));
        saida.Add($"Folga por Carga 0:00 (sem batida, já contada em Folga): {r.FolgasPorCargaZero}");
        saida.Add($"Rejeições ({r.Rejeicoes.Sum(x => x.Quantidade)}):");
        saida.AddRange(r.Rejeicoes.Select(x => $"  {x.Motivo}: {x.Quantidade}"));
        saida.Add($"Ocorrências não reconhecidas: {r.NaoReconhecidas.Count} textos distintos, {r.NaoReconhecidas.Sum(t => t.Quantidade)} ocorrências");
        for (var i = 0; i < r.NaoReconhecidas.Count; i++)
        {
            var t = r.NaoReconhecidas[i];
            saida.Add(mostrarTextos
                ? $"  {i + 1}. \"{t.Texto}\": {t.Quantidade}"
                : $"  {i + 1}. texto com {t.Texto.Length} caracteres: {t.Quantidade}");
        }

        return saida;
    }
}
