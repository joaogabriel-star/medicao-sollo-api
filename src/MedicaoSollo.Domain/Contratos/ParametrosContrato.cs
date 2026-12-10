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

    /// <summary>60. Sem efeito: a R18 foi removida (07/12). Mantido só por compatibilidade do contrato.</summary>
    public int ToleranciaChegadaCoberturaMinutos { get; set; }

    /// <summary>Ids dos cargos cujas férias não exigem cobertura (R17).</summary>
    public List<Guid> CargosSemCoberturaFerias { get; set; } = new();

    // Etapa 3a (07/12): decisões em aberto viram parâmetros (docs/02 ParametrosDto).
    // Os inicializadores são os padrões: parâmetros gravados antes destes campos existirem são lidos com eles.

    /// <summary>Q27.1: VA só nos dias úteis do vínculo, menos falta, licença, férias e desligamento.</summary>
    public bool DescontoVaFalta { get; set; } = true;

    /// <summary>Q27.2: meio período sem nenhuma batida no dia conta como ausência. Com batida, vale a D14.</summary>
    public bool MeioPeriodoSemBatidaEhAusencia { get; set; } = true;

    /// <summary>Q27.3: a partir de quantos dias de licença no mês o fato é registrado (só registro na 3a).</summary>
    public int DiasLicencaRegistro { get; set; } = 10;

    /// <summary>Q18-bis: o desconto do IMR incide sobre a fatura (postos + VA) depois da glosa.</summary>
    public bool ImrSobreFaturaPosGlosa { get; set; } = true;

    /// <summary>Q28: férias dos cargos da R17 sem cobertura geram glosa? Padrão: não.</summary>
    public bool FeriasIsentasGeramGlosa { get; set; }

    /// <summary>Feriados além dos detectados pelo ponto (dia útil em que metade ou mais dos cartões marca feriado).</summary>
    public List<DateOnly> FeriadosExtras { get; set; } = new();

    /// <summary>Diferença em R$ abaixo disso não gera R19 (0,05, como o Conferidor).</summary>
    public decimal ToleranciaValoresReais { get; set; } = 0.05m;

    /// <summary>
    /// v0.8 (R12 ampliada): trecho de trabalho contínuo ACIMA disso, entre uma entrada e a saída seguinte, gera R12.
    /// 360 (6 horas). Parâmetros gravados antes deste campo existir são lidos com 360.
    /// </summary>
    public int LimiteJornadaContinuaMinutos { get; set; } = 360;

    /// <summary>
    /// Q34 (09/12, provisório): a R12 só sai se o trecho passar de <see cref="LimiteJornadaContinuaMinutos"/> + isto.
    /// 10 (analogia com a CLT, art. 58, §1º). Parâmetros gravados antes deste campo existir são lidos com 10.
    /// </summary>
    public int ToleranciaJornadaContinuaMinutos { get; set; } = 10;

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

        if (DiasLicencaRegistro < 1)
        {
            erros.Add(("diasLicencaRegistro", "Deve ser maior que zero."));
        }

        if (ToleranciaValoresReais < 0)
        {
            erros.Add(("toleranciaValoresReais", "Não pode ser negativa."));
        }

        if (LimiteJornadaContinuaMinutos is < 1 or > 1440)
        {
            erros.Add(("limiteJornadaContinuaMinutos", "Deve estar entre 1 e 1440 minutos."));
        }

        if (ToleranciaJornadaContinuaMinutos < 0)
        {
            erros.Add(("toleranciaJornadaContinuaMinutos", "Não pode ser negativa."));
        }
        else if (LimiteJornadaContinuaMinutos + ToleranciaJornadaContinuaMinutos > 1440)
        {
            erros.Add(("toleranciaJornadaContinuaMinutos", "Limite mais tolerância não pode passar de 1440 minutos."));
        }

        if (FeriadosExtras is null)
        {
            erros.Add(("feriadosExtras", "Obrigatório (use uma lista vazia)."));
        }
        else if (FeriadosExtras.Count != FeriadosExtras.Distinct().Count())
        {
            erros.Add(("feriadosExtras", "Há datas repetidas."));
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

    /// <summary>Limite superior inclusivo. Nulo na última faixa (acima de 100, D29).</summary>
    public int? Ate { get; set; }

    public decimal DescontoPercentual { get; set; }
}
