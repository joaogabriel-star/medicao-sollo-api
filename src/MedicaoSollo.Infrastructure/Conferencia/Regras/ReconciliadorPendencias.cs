using System.Text.Json;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Pendencias;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>O que mudar no banco (<see cref="Novas"/> para incluir; as existentes já foram alteradas no lugar) e as contagens.</summary>
public sealed record ResultadoReconciliacao(IReadOnlyList<Pendencia> Novas, ContagemPendencias Contagem);

/// <summary>
/// Identidade da pendência automática (docs/02 seção 3.8). Ao reprocessar:
/// <list type="bullet">
/// <item>chave que continua: a mesma pendência, com status e interações preservados. Título, texto, datas, dados e
/// glosa sugerida são atualizados (o número de dias da R09 pode mudar), e <c>AtualizadaEm</c> só muda se algo mudou;</item>
/// <item>chave que sumiu: <c>Aberta</c> ou <c>Respondida</c> vira <c>ResolvidaPorReprocessamento</c>; os status
/// decididos pela fiscalização (Sanada, Mantida, AceitaPelaFiscalizacao) ficam como estão;</item>
/// <item>chave nova: pendência <c>Aberta</c>. Se a chave já existiu e foi resolvida por reprocessamento, a mesma linha
/// volta a <c>Aberta</c> (o índice único não deixa criar outra) e conta como nova;</item>
/// <item>pendências manuais (sem chave) nunca são tocadas.</item>
/// </list>
/// </summary>
public static class ReconciliadorPendencias
{
    public static ResultadoReconciliacao Reconciliar(
        Guid competenciaId, IReadOnlyList<Pendencia> existentes, IReadOnlyList<PendenciaGerada> geradas, DateTimeOffset agora)
    {
        var automaticas = existentes
            .Where(p => p.ChaveIdentidade is not null)
            .ToDictionary(p => p.ChaveIdentidade!, StringComparer.Ordinal);
        var unicas = geradas.DistinctBy(g => g.Chave).ToList();
        var contagem = new ContagemPendencias
        {
            PorRegra = unicas.GroupBy(g => g.Regra).ToDictionary(g => g.Key, g => g.Count()),
        };
        var novas = new List<Pendencia>();

        foreach (var gerada in unicas)
        {
            if (!automaticas.Remove(gerada.Chave, out var existente))
            {
                var nova = new Pendencia
                {
                    CompetenciaId = competenciaId,
                    ChaveIdentidade = gerada.Chave,
                    Status = StatusPendencia.Aberta,
                    CriadaEm = agora,
                    AtualizadaEm = agora,
                };
                Copiar(gerada, nova);
                novas.Add(nova);
                contagem.Novas++;
                continue;
            }

            var mudou = Copiar(gerada, existente);
            if (existente.Status == StatusPendencia.ResolvidaPorReprocessamento)
            {
                existente.Status = StatusPendencia.Aberta;
                mudou = true;
                contagem.Novas++;
            }
            else
            {
                contagem.Mantidas++;
            }

            if (mudou)
            {
                existente.AtualizadaEm = agora;
            }
        }

        foreach (var sumiu in automaticas.Values.Where(p => p.Status is StatusPendencia.Aberta or StatusPendencia.Respondida))
        {
            sumiu.Status = StatusPendencia.ResolvidaPorReprocessamento;
            sumiu.AtualizadaEm = agora;
            contagem.ResolvidasPorReprocessamento++;
        }

        return new ResultadoReconciliacao(novas, contagem);
    }

    /// <summary>Copia o conteúdo gerado (nunca status, interações, ciente ou datas de criação). Devolve se algo mudou.</summary>
    private static bool Copiar(PendenciaGerada g, Pendencia p)
    {
        var datas = g.Datas.Distinct().Order().ToList();
        var dados = g.Dados ?? new DadosPendencia();
        var mudou =
            p.Regra != g.Regra || p.Severidade != g.Severidade || p.ColaboradorId != g.ColaboradorId ||
            !p.Datas.SequenceEqual(datas) || p.Titulo != g.Titulo || p.Texto != g.Texto ||
            p.SecaoOficio != g.SecaoOficio || p.Advertencia != g.Advertencia || p.LinhaPlanilha != g.LinhaPlanilha ||
            p.GlosaSugerida != g.GlosaSugerida || JsonSerializer.Serialize(p.Dados) != JsonSerializer.Serialize(dados);

        p.Regra = g.Regra;
        p.Severidade = g.Severidade;
        p.ColaboradorId = g.ColaboradorId;
        p.Datas = datas;
        p.Titulo = g.Titulo;
        p.Texto = g.Texto;
        p.SecaoOficio = g.SecaoOficio;
        p.Advertencia = g.Advertencia;
        p.LinhaPlanilha = g.LinhaPlanilha;
        p.GlosaSugerida = g.GlosaSugerida;
        p.Dados = dados;
        return mudou;
    }
}
