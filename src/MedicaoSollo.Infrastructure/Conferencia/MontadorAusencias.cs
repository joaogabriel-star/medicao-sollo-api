using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>
/// v0.8 (docs/02 seção 3.7): os dias de ausência de um titular com linha na medição, gravados pelo processamento
/// (<see cref="AusenciaDia"/>). Só dias ÚTEIS dentro do vínculo usado na conta do ponto, os mesmos do L:
/// <list type="bullet">
/// <item>dia ausente (ocorrência, motivo não reconhecido, sem marcação ou sem registro): fração 1; isento quando a conta
/// o isentou (férias da R17 ou dispensa antes da vigência, D5);</item>
/// <item>compensação sem batida (não é falta, mas depende do e-mail, R04);</item>
/// <item>meio período que não virou ausência (com batida, D14/R10): fração 0,5, não exige cobertura.</item>
/// </list>
/// Tratamento = o da ocorrência; sem ocorrência, Cobertura se o titular tem cobertura no dia, senão Sem cobertura.
/// A cobertura do dia é a efetiva, se houver mais de uma (como em <see cref="ConciliadorCoberturas.AplicarNasOcorrencias"/>).
/// </summary>
public static class MontadorAusencias
{
    public static List<AusenciaDia> Montar(
        Guid competenciaId, Guid colaboradorId, ContaPonto conta, IReadOnlyList<DiaAvaliado> dias,
        IEnumerable<Ocorrencia> ocorrencias, IEnumerable<Cobertura> coberturas)
    {
        if (conta.Vinculo is not { } vinculo)
        {
            return [];
        }

        var isentas = conta.AusenciasIsentas.ToHashSet();
        var ocorrenciaPorData = ocorrencias
            .Where(o => o.ColaboradorId == colaboradorId && o.Origem == OrigemOcorrencia.Ponto)
            .GroupBy(o => o.DataInicio)
            .ToDictionary(g => g.Key, g => g.First());
        var coberturaPorData = coberturas
            .Where(c => c.TitularId == colaboradorId)
            .GroupBy(c => c.Data)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Efetiva).First());

        var lista = new List<AusenciaDia>();
        foreach (var dia in dias.Where(d => d.Util && vinculo.Contem(d.Data)).OrderBy(d => d.Data))
        {
            var o = ocorrenciaPorData.GetValueOrDefault(dia.Data);
            var cobertura = coberturaPorData.GetValueOrDefault(dia.Data);
            var item = new AusenciaDia
            {
                CompetenciaId = competenciaId,
                ColaboradorId = colaboradorId,
                Data = dia.Data,
                OcorrenciaId = o?.Id,
                CoberturaId = cobertura?.Id,
                Motivo = o?.Tipo,
            };

            if (dia.Ausente)
            {
                item.Origem = o is not null ? OrigemAusenciaDia.Ocorrencia : dia.Motivo switch
                {
                    MotivoAusencia.SemMarcacao => OrigemAusenciaDia.SemMarcacao,
                    MotivoAusencia.SemRegistro => OrigemAusenciaDia.SemRegistro,
                    _ => OrigemAusenciaDia.NaoReconhecido,
                };
                item.Tratamento = o?.Tratamento ?? (cobertura is not null ? Tratamento.Cobertura : Tratamento.SemCobertura);
                item.Isencao = !isentas.Contains(dia.Data) ? null
                    : item.Tratamento == Tratamento.Dispensa ? IsencaoAusencia.DispensaAntesVigencia
                    : IsencaoAusencia.FeriasR17;
            }
            else if (o is { Tratamento: Tratamento.Compensacao } && dia.Compensado)
            {
                item.Origem = OrigemAusenciaDia.Ocorrencia;
                item.Tratamento = Tratamento.Compensacao;
                item.Fracao = o.Fracao;
            }
            else if (o is { Fracao: < 1m })
            {
                item.Origem = OrigemAusenciaDia.Ocorrencia;
                item.Tratamento = o.Tratamento;
                item.Fracao = o.Fracao;
                item.Isencao = IsencaoAusencia.MeioPeriodo;
            }
            else
            {
                continue;
            }

            lista.Add(item);
        }

        return lista;
    }
}
