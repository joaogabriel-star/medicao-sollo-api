using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R09 (seção 2, uma por colaborador, Q4), a partir da <see cref="DivergenciaDias"/> (corte de 1 dia nos dois sentidos):
/// <list type="bullet">
/// <item>faturado A MAIS: pendência (P), com a proposta do Conferidor em <see cref="DadosPendencia.Proposta"/> e as
/// datas sem cobertura do ponto;</item>
/// <item>faturado ABAIXO do ponto: aviso (A) "faturado abaixo do ponto", fora do ofício, sem proposta.</item>
/// </list>
/// As duas variantes têm chaves diferentes: se o sentido mudar ao reprocessar, uma resolve e a outra nasce.
/// </summary>
public static class RegraR09
{
    public const string TituloAMais = "Divergência planilha × ponto";
    public const string TituloAbaixo = "Faturado abaixo do ponto";

    public static IEnumerable<PendenciaGerada> Gerar(LinhaConferida linha)
    {
        if (linha.Dias is not { } d)
        {
            yield break;
        }

        var n = linha.Linha.LinhaPlanilha;
        var dados = new DadosPendencia { DiasPagosMedicao = d.DiasPagosMedicao, DiasPagosPonto = d.DiasPagosPonto };
        var conta = $"A linha {n} da planilha fatura {TextoPendencia.Dias(d.DiasPagosMedicao)} e o ponto comprova " +
                    $"{TextoPendencia.Dias(d.DiasPagosPonto)}.";

        if (!d.FaturadoAMais)
        {
            yield return new PendenciaGerada(
                RegraId.R09, "abaixo", Severidade.Aviso, linha.Linha.ColaboradorId, [], TituloAbaixo,
                $"{conta} O sistema não aumenta o faturado: valem os dias lançados pela Sollo.",
                LinhaPlanilha: n, Dados: dados);
            yield break;
        }

        dados.Proposta = new PropostaCorrecao
        {
            CoberturaDias = d.CoberturaProposta is { } c && c != d.CoberturaSollo ? c : null,
            FaltaDias = d.FaltaProposta is { } f && f != d.FaltaSollo ? f : null,
        };

        var partes = new List<string>();
        if (dados.Proposta.CoberturaDias is { } cobertura)
        {
            partes.Add($"cobertura de {TextoPendencia.Dias(d.CoberturaSollo)} para {TextoPendencia.Dias(cobertura)}");
        }

        if (dados.Proposta.FaltaDias is { } falta)
        {
            partes.Add($"falta de {TextoPendencia.Dias(d.FaltaSollo)} para {TextoPendencia.Dias(falta)}");
        }

        var proposta = partes.Count == 0 ? "" : $" Proposta de correção: {string.Join(" e ", partes)}.";
        yield return new PendenciaGerada(
            RegraId.R09, "a-mais", Severidade.Pendencia, linha.Linha.ColaboradorId, d.AusenciasSemCobertura, TituloAMais,
            conta + proposta, LinhaPlanilha: n, Dados: dados);
    }
}
