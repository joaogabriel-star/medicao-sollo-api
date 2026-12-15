using System.Diagnostics;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;

namespace MedicaoSollo.Api.ComandosLocais;

/// <summary>
/// "-- verificar-conferencia &lt;AAAA-MM&gt;" (docs/04 4-E, M3-b, passo 4): a conferência do mês do contrato 22/2025, SÓ
/// LEITURA (transação <c>READ ONLY</c>: o banco recusa qualquer escrita), com a mesma montagem das rotas
/// (<see cref="ConsultaConferencia"/>). Imprime só contagens: dias por resultado, glosas por motivo, pendentes,
/// confirmados e devolvidos, e o tempo de leitura e cálculo. Nunca nome, matrícula, observação ou anotação.
/// Com <c>--launch-profile Producao</c>, lê o banco de produção (cofre do seed).
/// </summary>
public static class ComandoVerificarConferencia
{
    public const string Nome = "verificar-conferencia";

    private const string Uso = "Uso: -- verificar-conferencia <AAAA-MM>  (só leitura; saída só com contagens)";

    /// <summary>O mês depois de "verificar-conferencia". Null se faltar, sobrar argumento ou o mês for inválido.</summary>
    public static MesCompetencia? LerMes(IReadOnlyList<string> args)
    {
        var posicao = args.ToList().FindIndex(a => string.Equals(a, Nome, StringComparison.OrdinalIgnoreCase));
        if (posicao < 0)
        {
            return null;
        }

        var resto = args.Skip(posicao + 1).ToList();
        return resto.Count == 1 && MesCompetencia.TryParse(resto[0], out var mes) ? mes : null;
    }

    public static async Task<int> ExecutarAsync(
        IServiceProvider services, IReadOnlyList<string> args, TextWriter saida, TextWriter erro, CancellationToken ct = default)
    {
        if (LerMes(args) is not { } mes)
        {
            await erro.WriteLineAsync(Uso);
            return 1;
        }

        await using var escopo = services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
        var cronometro = Stopwatch.StartNew();
        var conferencia = await ConsultaConferencia.CarregarDoSeedAsync(db, mes, ct);
        cronometro.Stop();
        if (conferencia is null)
        {
            await erro.WriteLineAsync("O contrato do seed não existe neste banco. Nada foi gravado.");
            return 1;
        }

        foreach (var linha in ConsultaConferencia.Linhas(mes, ConsultaConferencia.Resumir(conferencia), cronometro.Elapsed))
        {
            await saida.WriteLineAsync(linha);
        }

        await saida.WriteLineAsync("Nada foi gravado.");
        return 0;
    }
}
