using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Importacao;

/// <summary>
/// Uma linha da planilha da Sollo, com os valores COMO VIERAM (docs/01 seção 10; docs/02 seção 3.5-A).
/// É recriada a cada processamento; o que sobrevive ao reprocessamento é o nome alternativo gravado no
/// <see cref="MedicaoSollo.Domain.Cadastros.Colaborador"/> quando a fiscalização confirma o vínculo. Serve à R09 e à R19.
/// </summary>
public sealed class LancamentoPlanilha : EntidadeBase
{
    public Guid CompetenciaId { get; set; }

    /// <summary>A versão da planilha (ArquivoImportado) de onde a linha veio.</summary>
    public Guid ArquivoId { get; set; }

    /// <summary>Número da linha no Excel, para a fiscalização achar.</summary>
    public int LinhaPlanilha { get; set; }

    // Cadastro, como veio.
    public string NomeNaPlanilha { get; set; } = string.Empty;
    public string NomeNormalizado { get; set; } = string.Empty;
    public string? MatriculaNaPlanilha { get; set; }
    public string? CargoNaPlanilha { get; set; }
    public string? PostoNaPlanilha { get; set; }
    public DateOnly? MesReferencia { get; set; }
    public DateOnly? Admissao { get; set; }
    public DateOnly? Demissao { get; set; }

    /// <summary>Q23: número na coluna OPTANTE DE VT = optante, e o número é o valor por dia. Null = ilegível.</summary>
    public bool? OptanteVt { get; set; }
    public decimal? ValorVtDia { get; set; }

    // Lançamentos do mês (L, M, N, O), como vieram.
    public decimal? FaltaDias { get; set; }
    public decimal? FaltaHoras { get; set; }
    public decimal? FaltaMinutos { get; set; }
    public decimal? Cobertura { get; set; }

    /// <summary>Texto livre da Sollo. Exibido ao fiscal; pode sugerir algo ("dispensa"), nunca é fonte única.</summary>
    public string? Observacao { get; set; }

    /// <summary>O que a Sollo calculou na planilha (para a R19). Não é fonte: o sistema recalcula.</summary>
    public ValoresPlanilhaSollo Calculados { get; set; } = new();

    // Vínculo com o colaborador.

    /// <summary>O colaborador confirmado ou, com <see cref="StatusVinculo.Sugerido"/>, o primeiro sugerido.</summary>
    public Guid? ColaboradorId { get; private set; }

    public StatusVinculo StatusVinculo { get; private set; } = StatusVinculo.SemSugestao;

    /// <summary>Até 3 candidatos, do mais para o menos parecido.</summary>
    public List<SugestaoVinculo> Sugestoes { get; private set; } = new();

    /// <summary>Null quando o vínculo foi automático (nome idêntico).</summary>
    public Guid? ConfirmadoPorId { get; private set; }
    public DateTimeOffset? ConfirmadoEm { get; private set; }

    public const int MaximoSugestoes = 3;

    /// <summary>Vínculo automático: nome ou nome alternativo idêntico (docs/02 seção 3.5-A, item 1).</summary>
    public void VincularAutomaticamente(Guid colaboradorId)
    {
        ColaboradorId = colaboradorId;
        StatusVinculo = StatusVinculo.Confirmado;
        Sugestoes = new();
        ConfirmadoPorId = null;
        ConfirmadoEm = null;
    }

    /// <summary>Guarda os candidatos. Sem candidatos, fica <see cref="StatusVinculo.SemSugestao"/>.</summary>
    public void Sugerir(IEnumerable<SugestaoVinculo> sugestoes)
    {
        var lista = sugestoes.OrderByDescending(s => s.Similaridade).Take(MaximoSugestoes).ToList();
        if (lista.Any(s => s.Similaridade is < 0 or > 1))
        {
            throw new ExcecaoDominio("A similaridade fica entre 0 e 1.");
        }

        Sugestoes = lista;
        ColaboradorId = lista.FirstOrDefault()?.ColaboradorId;
        StatusVinculo = lista.Count > 0 ? StatusVinculo.Sugerido : StatusVinculo.SemSugestao;
        ConfirmadoPorId = null;
        ConfirmadoEm = null;
    }

    /// <summary>
    /// Confirmação pela fiscalização (PUT da seção 3.5-A). Quem chama também grava o nome alternativo no colaborador
    /// e confere que ele não está ligado a outra linha da mesma planilha (422).
    /// </summary>
    public void Confirmar(Guid colaboradorId, Guid usuarioId, DateTimeOffset em)
    {
        ColaboradorId = colaboradorId;
        StatusVinculo = StatusVinculo.Confirmado;
        ConfirmadoPorId = usuarioId;
        ConfirmadoEm = em;
    }
}

/// <summary>Candidato a dono de uma linha da planilha, com a similaridade do nome (0 a 1).</summary>
public sealed class SugestaoVinculo
{
    public Guid ColaboradorId { get; set; }
    public decimal Similaridade { get; set; }
}

/// <summary>
/// Colunas calculadas pela Sollo (E, F, K, P, R a W, Y a AD), guardadas em jsonb com a precisão que vieram.
/// </summary>
public sealed class ValoresPlanilhaSollo
{
    public decimal? ValorPosto { get; set; }
    public decimal? Remuneracao { get; set; }
    public decimal? DiasFaturados { get; set; }
    public decimal? TotalPosto { get; set; }
    public decimal? ValorVaDia { get; set; }
    public decimal? DiasVa { get; set; }
    public decimal? TotalVa { get; set; }
    public decimal? DescontoVaDias { get; set; }
    public decimal? ValorVtGo { get; set; }
    public decimal? DescontoVtDias { get; set; }
    public decimal? SalarioBruto { get; set; }
    public decimal? DecimoTerceiro { get; set; }
    public decimal? Ferias { get; set; }
    public decimal? AdicionalFgts { get; set; }
    public decimal? GrupoA { get; set; }
    public decimal? TotalProvisionado { get; set; }
}
