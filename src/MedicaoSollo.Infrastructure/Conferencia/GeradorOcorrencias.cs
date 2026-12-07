using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// Docs/02 seção 3.6, passo 4 (primeira metade): cada dia ÚTIL com motivo reconhecido vira uma <see cref="Ocorrencia"/>
/// de origem Ponto, um dia por ocorrência (o agrupamento em períodos é das regras, Q4). Ficam de fora: folga, feriado,
/// fim de semana, motivo desconhecido, licença sem tipo próprio, sem marcação e sem registro. Esses dias continuam
/// avaliados pelo <see cref="AvaliadorDias"/> e entram na conta do ponto (passo 4) e nas regras (passo 5).
/// <list type="bullet">
/// <item>Fração: 0,5 para meio período que não é ausência (com batida, D14; ou com o parâmetro Q27.2 desligado);
/// 1 nos demais (meio período sem batida, com o parâmetro ligado, é o dia todo).</item>
/// <item>Tratamento inicial: Compensação para compensação; Cobertura quando o dia é ausência e o titular tem "Cob.:";
/// senão Sem cobertura. A Dispensa vem do e-mail ligado (<see cref="VinculadorAnexos"/>); a conciliação, do passo 3.</item>
/// <item>Horas e minutos ficam 0: M e N vêm da planilha (Q6).</item>
/// </list>
/// </summary>
public static class GeradorOcorrencias
{
    public static List<Ocorrencia> Gerar(
        Guid competenciaId, Guid colaboradorId, int paginaCartao, IEnumerable<DiaAvaliado> dias,
        IReadOnlyDictionary<DateOnly, Guid> diaPontoPorData)
    {
        var ocorrencias = new List<Ocorrencia>();
        foreach (var d in dias)
        {
            if (!d.Util || d.Dia is not { } dia || d.Classificacao?.Tipo is not { } tipo)
            {
                continue;
            }

            var meioPeriodo = d.Classificacao.EhMeioPeriodo && !d.Ausente;
            ocorrencias.Add(new Ocorrencia
            {
                CompetenciaId = competenciaId,
                ColaboradorId = colaboradorId,
                DataInicio = d.Data,
                DataFim = d.Data,
                Tipo = tipo,
                Fracao = meioPeriodo ? 0.5m : 1m,
                Tratamento = tipo == TipoOcorrencia.Compensacao ? Tratamento.Compensacao
                    : d.Ausente && dia.CoberturaTipo == TipoCoberturaPonto.Cob ? Tratamento.Cobertura
                    : Tratamento.SemCobertura,
                Origem = OrigemOcorrencia.Ponto,
                LocalOrigem = $"Ponto pág. {paginaCartao}, linha {dia.Linha}",
                DiaPontoId = diaPontoPorData.TryGetValue(d.Data, out var id) ? id : null,
                DocumentoExigido = d.Classificacao.Documento,
                ContaComoAusencia = d.Ausente,
            });
        }

        return ocorrencias;
    }
}
