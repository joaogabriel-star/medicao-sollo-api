using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Contratos;

/// <summary>
/// Parâmetros das regras e dos cálculos, por contrato (docs/02 ParametrosDto).
/// Ficam parametrizáveis para corrigir sem alterar código (D16) e porque outros contratos virão.
/// Valores percentuais são números "humanos": 8,33 significa 8,33%.
/// </summary>
public sealed class ParametrosContrato
{
    /// <summary>Divisor de horas por dia na fórmula C01 (8,8).</summary>
    public decimal DivisorHoraDia { get; set; }

    /// <summary>Percentuais das provisões (C05, D16).</summary>
    public PercentuaisProvisao Percentuais { get; set; } = new();

    /// <summary>Faixas de desconto do IMR (C06, D11).</summary>
    public List<FaixaImr> ImrFaixas { get; set; } = new();

    /// <summary>Pontos por ocorrência de cada indicador do IMR (Anexo IV).</summary>
    public Dictionary<IndicadorImr, int> ImrPontos { get; set; } = new();

    /// <summary>Tolerância do saldo do banco de horas, em minutos (D12: zero).</summary>
    public int ToleranciaSaldoHorasMinutos { get; set; }

    /// <summary>Atraso máximo da primeira batida do substituto, em minutos (R18: 60).</summary>
    public int ToleranciaChegadaCoberturaMinutos { get; set; }

    /// <summary>Ids dos cargos cujas férias não exigem cobertura (R17).</summary>
    public List<Guid> CargosSemCoberturaFerias { get; set; } = new();

    /// <summary>Competência a partir da qual a dispensa gera glosa, "AAAA-MM" (D5).</summary>
    public string VigenciaGlosaDispensa { get; set; } = string.Empty;

    /// <summary>
    /// D24 (docs/02 v0.6): quando <c>true</c>, a Sollo não recebe glosa, IMR e afins antes de <c>Fechada</c>
    /// (os campos vêm nulos e <c>valoresRestritos</c> é <c>true</c>). Padrão <c>false</c>: a Sollo vê os mesmos valores
    /// que a fiscalização. Parâmetros gravados antes deste campo existir são lidos como <c>false</c>.
    /// </summary>
    public bool RestringirValoresSollo { get; set; }

    /// <summary>
    /// docs/02 v0.7 (revisão de 03/12): quando <c>true</c> (Fase 3 em diante, D26), a Sollo também cria competência,
    /// envia e exclui arquivos, processa, envia e vê vínculos e páginas anexas. Padrão <c>false</c> (a fiscalização
    /// opera o envio). Parâmetros gravados antes deste campo existir são lidos como <c>false</c>.
    /// Regra em <see cref="OperacaoEnvio"/>.
    /// </summary>
    public bool SolloOperaEnvio { get; set; }

    /// <summary>Desconto percentual do IMR para uma pontuação, segundo as faixas.</summary>
    public decimal DescontoImrPercentual(int pontos)
    {
        var faixa = ImrFaixas.FirstOrDefault(f => pontos >= f.De && (f.Ate is null || pontos <= f.Ate));
        return faixa?.DescontoPercentual ?? 0m;
    }

    /// <summary>
    /// Valida a consistência interna. Devolve pares (campo, mensagem), com o campo em camelCase
    /// como no JSON, para a API montar o ValidationProblemDetails.
    /// </summary>
    public IReadOnlyList<(string Campo, string Mensagem)> Validar()
    {
        var erros = new List<(string, string)>();

        if (DivisorHoraDia <= 0)
        {
            erros.Add(("divisorHoraDia", "Deve ser maior que zero."));
        }

        if (Percentuais is null)
        {
            erros.Add(("percentuais", "Obrigatório."));
        }
        else
        {
            foreach (var (nome, valor) in Percentuais.Itens())
            {
                if (valor is < 0 or > 100)
                {
                    erros.Add(($"percentuais.{nome}", "Deve estar entre 0 e 100."));
                }
            }
        }

        ValidarFaixas(erros);

        foreach (var indicador in Enum.GetValues<IndicadorImr>())
        {
            if (ImrPontos is null || !ImrPontos.TryGetValue(indicador, out var pontos))
            {
                erros.Add(($"imrPontos.{indicador}", "Informe os pontos deste indicador."));
            }
            else if (pontos < 0)
            {
                erros.Add(($"imrPontos.{indicador}", "Não pode ser negativo."));
            }
        }

        if (ToleranciaSaldoHorasMinutos < 0)
        {
            erros.Add(("toleranciaSaldoHorasMinutos", "Não pode ser negativa."));
        }

        if (ToleranciaChegadaCoberturaMinutos < 0)
        {
            erros.Add(("toleranciaChegadaCoberturaMinutos", "Não pode ser negativa."));
        }

        if (!MesCompetencia.TryParse(VigenciaGlosaDispensa, out _))
        {
            erros.Add(("vigenciaGlosaDispensa", "Use o formato AAAA-MM, por exemplo 2026-09."));
        }

        return erros;
    }

    private void ValidarFaixas(List<(string, string)> erros)
    {
        if (ImrFaixas is null || ImrFaixas.Count == 0)
        {
            erros.Add(("imrFaixas", "Informe ao menos uma faixa."));
            return;
        }

        var ordenadas = ImrFaixas.OrderBy(f => f.De).ToList();
        if (ordenadas[0].De != 0)
        {
            erros.Add(("imrFaixas", "A primeira faixa deve começar em 0 ponto."));
        }

        for (var i = 0; i < ordenadas.Count; i++)
        {
            var faixa = ordenadas[i];
            var ultima = i == ordenadas.Count - 1;

            if (faixa.DescontoPercentual is < 0 or > 100)
            {
                erros.Add(($"imrFaixas[{i}].descontoPercentual", "Deve estar entre 0 e 100."));
            }

            if (faixa.Ate is not null && faixa.Ate < faixa.De)
            {
                erros.Add(($"imrFaixas[{i}].ate", "Não pode ser menor que 'de'."));
            }

            if (!ultima)
            {
                var proxima = ordenadas[i + 1];
                if (faixa.Ate is null || proxima.De != faixa.Ate + 1)
                {
                    erros.Add(("imrFaixas", $"As faixas devem ser contínuas e sem sobreposição (veja a faixa que começa em {faixa.De})."));
                }
            }
            else if (faixa.Ate is not null)
            {
                erros.Add(("imrFaixas", "A última faixa deve ser aberta (ate = null)."));
            }
        }
    }
}

public sealed class PercentuaisProvisao
{
    public decimal DecimoTerceiro { get; set; }
    public decimal Ferias { get; set; }
    public decimal FgtsRescisao { get; set; }
    public decimal GrupoA { get; set; }

    /// <summary>Soma dos itens. Com os padrões da D16 dá 32,82.</summary>
    public decimal Total => DecimoTerceiro + Ferias + FgtsRescisao + GrupoA;

    internal IEnumerable<(string Nome, decimal Valor)> Itens()
    {
        yield return ("decimoTerceiro", DecimoTerceiro);
        yield return ("ferias", Ferias);
        yield return ("fgtsRescisao", FgtsRescisao);
        yield return ("grupoA", GrupoA);
    }
}

public sealed class FaixaImr
{
    public int De { get; set; }

    /// <summary>Limite superior inclusivo. Nulo na última faixa (≥ 75).</summary>
    public int? Ate { get; set; }

    public decimal DescontoPercentual { get; set; }
}
