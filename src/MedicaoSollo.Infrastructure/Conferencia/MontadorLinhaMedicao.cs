using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Domain.Medicao;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Infrastructure.Conferencia;

/// <summary>R19 (b): valor da linha fora da tabela do cargo (Conferidor, verificações 9 a 11), lado a lado.</summary>
public sealed record DivergenciaValorCargo(CampoPlanilha Campo, decimal Tabela, decimal Sollo);

/// <summary>
/// Conta da medição (K − L + O como a Sollo lançou) diferente da do ponto em 1 dia ou mais, base da R09 (07/12):
/// <list type="bullet">
/// <item>faturado A MAIS (<see cref="FaturadoAMais"/>): pendência (P), com a proposta do Conferidor (primeiro tira a
/// cobertura que o ponto não comprova, depois aumenta a falta). As datas sem cobertura são as da R01;</item>
/// <item>faturado ABAIXO do ponto: aviso (A) "faturado abaixo do ponto", fora do ofício, sem proposta (o sistema nunca
/// aumenta o faturado).</item>
/// </list>
/// </summary>
public sealed record DivergenciaDias(
    decimal DiasPagosMedicao, decimal DiasPagosPonto, decimal FaltaSollo, decimal CoberturaSollo,
    decimal? FaltaProposta, decimal? CoberturaProposta,
    IReadOnlyList<DateOnly> AusenciasSemCobertura, IReadOnlyList<DateOnly> CobertasForaDoVinculo)
{
    /// <summary>Corte de 1 dia, nos dois sentidos.</summary>
    public const decimal CorteDias = 1m;

    public decimal Diferenca => DiasPagosMedicao - DiasPagosPonto;

    public bool FaturadoAMais => Diferenca > 0;
}

/// <summary>A linha calculada e tudo o que a conferência achou nela (vira pendência ou aviso no passo 5).</summary>
public sealed record LinhaConferida(
    LinhaMedicao Linha,
    ContaPonto? Conta,
    DivergenciaDias? Dias,
    IReadOnlyList<DivergenciaCalculo> Calculo,
    IReadOnlyList<DivergenciaValorCargo> ValoresCargo);

/// <summary>
/// Monta a linha da medição de um colaborador confirmado na planilha (docs/02 seção 3.6, passo 6):
/// <list type="number">
/// <item>Conta do ponto (<see cref="ContadorDiasPonto"/>) no vínculo da planilha (admissão da linha ou do cadastro;
/// demissão da linha). Não viram falta: férias de cargo da R17 enquanto o Q28 estiver desligado, e dispensa antes da
/// competência de <c>vigenciaGlosaDispensa</c> (D5).</item>
/// <item>Dias: prevalece o ponto, mas o sistema nunca aumenta o faturado. Se o ponto paga MAIS dias que a Sollo
/// lançou, ficam K, L e O da Sollo (e, com 1 dia ou mais, o aviso R09 "faturado abaixo do ponto"). Sem cartão, também
/// ficam os da Sollo, sem R09 (só a R14). M e N vêm sempre da planilha.</item>
/// <item>Valores: E e VA/dia = o menor entre a tabela do cargo e a planilha (nunca aumenta); F = tabela (não é faturado,
/// serve às provisões); V = planilha. Dias de VA = o menor entre a conta do ponto (Q27.1) e a planilha.</item>
/// <item>C01–C05 (<see cref="CalculadoraMedicao"/>), R19 (a) com as colunas da própria linha e R19 (b) contra a tabela.</item>
/// </list>
/// </summary>
public static class MontadorLinhaMedicao
{
    /// <param name="dispensas">Datas em que a ausência do colaborador ficou com tratamento Dispensa (Q5). Antes de
    /// <c>vigenciaGlosaDispensa</c> (D5) elas não viram falta; dali em diante, sim (dispensa não é cobertura).</param>
    public static LinhaConferida Montar(
        Guid competenciaId, MesCompetencia mes, LancamentoPlanilha lancamento, Colaborador colaborador, Guid cargoId,
        ValorCargo tabela, CartaoConferencia? cartao, ResultadoConciliacao conciliacao, ParametrosContrato p,
        DateTimeOffset agora, IReadOnlySet<DateOnly>? dispensas = null) =>
        Montar(competenciaId, mes, lancamento, colaborador, cargoId, ValoresCargoNoMes.Fixa(tabela, mes), cartao, conciliacao,
            p, agora, dispensas);

    /// <param name="tabela">Valores do cargo no mês (Q29: média ponderada com duas vigências; VA dia a dia).</param>
    public static LinhaConferida Montar(
        Guid competenciaId, MesCompetencia mes, LancamentoPlanilha lancamento, Colaborador colaborador, Guid cargoId,
        TabelaCargoMes tabela, CartaoConferencia? cartao, ResultadoConciliacao conciliacao, ParametrosContrato p,
        DateTimeOffset agora, IReadOnlySet<DateOnly>? dispensas = null)
    {
        var c = lancamento.Calculados;
        var kSollo = c.DiasFaturados ?? mes.DiasNoMes; // como o Conferidor: sem K, o mês inteiro
        var lSollo = lancamento.FaltaDias ?? 0;
        var oSollo = lancamento.Cobertura ?? 0;
        var pagosMedicao = kSollo - lSollo + oSollo;

        // 1. Conta do ponto.
        ContaPonto? conta = null;
        var licencaDias = 0;
        if (cartao is not null)
        {
            var vinculo = VinculoMes.NoMes(mes, lancamento.Admissao ?? colaborador.Admissao, lancamento.Demissao)
                          ?? VinculoMes.Vazio(mes);
            var isentaFerias = p.CargosSemCoberturaFerias.Contains(cargoId) && !p.FeriasIsentasGeramGlosa;
            var dispensaSemGlosa = MesCompetencia.TryParse(p.VigenciaGlosaDispensa, out var vigencia) && mes < vigencia;
            conta = ContadorDiasPonto.Contar(
                vinculo, cartao.Dias, data => conciliacao.Coberto(colaborador.Id, data),
                d => (isentaFerias && d.Classificacao?.Categoria == CategoriaMotivo.Ferias)
                     || (dispensaSemGlosa && dispensas?.Contains(d.Data) == true),
                p.DescontoVaFalta);
            licencaDias = cartao.Dias.Count(d => d.Classificacao?.Categoria == CategoriaMotivo.Licenca);
        }

        // 2. Dias: o ponto prevalece, sem nunca aumentar o faturado.
        var usaPonto = conta is not null && conta.DiasPagos <= pagosMedicao;
        var (k, l, o) = usaPonto
            ? ((decimal)conta!.DiasVinculo, (decimal)conta.Faltas, (decimal)conta.Coberturas)
            : (kSollo, lSollo, oSollo);
        DivergenciaDias? divergenciaDias = null;
        if (conta is not null && pagosMedicao - conta.DiasPagos >= DivergenciaDias.CorteDias)
        {
            divergenciaDias = Propor(pagosMedicao, conta, lSollo, oSollo);
        }
        else if (conta is not null && conta.DiasPagos - pagosMedicao >= DivergenciaDias.CorteDias)
        {
            divergenciaDias = new DivergenciaDias(
                pagosMedicao, conta.DiasPagos, lSollo, oSollo, null, null, conta.AusenciasSemCobertura, conta.CobertasForaDoVinculo);
        }

        // 3. Valores.
        var valorPosto = Menor(tabela.ValorPosto, c.ValorPosto);
        var vaDia = Menor(tabela.VaDiaMedio(conta?.DiasComVa), c.ValorVaDia);
        var vaDias = conta is null ? c.DiasVa ?? 0 : Menor(conta.VaDias, c.DiasVa);
        var entrada = new EntradaCalculo(
            mes.DiasNoMes, valorPosto, tabela.Remuneracao, k, l, lancamento.FaltaHoras ?? 0, lancamento.FaltaMinutos ?? 0,
            o, c.ValorVtGo ?? 0, vaDia, vaDias);
        var valores = CalculadoraMedicao.Calcular(entrada, p.DivisorHoraDia, p.Percentuais);

        var linha = new LinhaMedicao
        {
            CompetenciaId = competenciaId,
            ColaboradorId = colaborador.Id,
            CargoId = cargoId,
            LinhaPlanilha = lancamento.LinhaPlanilha,
            DiasPagosPonto = conta?.DiasPagos ?? pagosMedicao,
            DiasPagosMedicao = pagosMedicao,
            FaltaDiasSollo = lancamento.FaltaDias,
            CoberturaDiasSollo = lancamento.Cobertura,
            LicencaDias = licencaDias,
            ValorPosto = valorPosto,
            Remuneracao = tabela.Remuneracao,
            DiasFaturados = k,
            FaltaDias = l,
            FaltaHoras = (int)(lancamento.FaltaHoras ?? 0),
            FaltaMinutos = (int)(lancamento.FaltaMinutos ?? 0),
            CoberturaDias = o,
            TotalPosto = valores.TotalPosto,
            Glosa = valores.Glosa,
            OptanteVt = lancamento.OptanteVt ?? false,
            VtValor = c.ValorVtGo ?? 0,
            VaDia = vaDia,
            VaDias = (int)vaDias,
            VaTotal = valores.VaTotal,
            SalarioBruto = valores.SalarioBruto,
            ProvisaoDecimoTerceiro = valores.DecimoTerceiro,
            ProvisaoFerias = valores.Ferias,
            ProvisaoFgtsRescisao = valores.FgtsRescisao,
            ProvisaoGrupoA = valores.GrupoA,
            ProvisaoTotal = valores.ProvisaoTotal,
            CalculadaEm = agora,
        };

        return new LinhaConferida(
            linha, conta, divergenciaDias,
            ConferenciaFormulasPlanilha.Conferir(lancamento, mes.DiasNoMes, p.DivisorHoraDia, p.Percentuais, p.ToleranciaValoresReais),
            ValoresForaDaTabela(c, tabela, p.ToleranciaValoresReais));
    }

    /// <summary>
    /// R19 (b): valor do posto, remuneração e VA/dia da linha contra a tabela do cargo. Com duas vigências no mês (Q29),
    /// a linha é aceita se bater com QUALQUER valor vigente ou com a média ponderada; o aviso mostra a média.
    /// </summary>
    public static IReadOnlyList<DivergenciaValorCargo> ValoresForaDaTabela(ValoresPlanilhaSollo c, TabelaCargoMes tabela, decimal tolerancia)
    {
        var lista = new List<DivergenciaValorCargo>();
        void Comparar(CampoPlanilha campo, Func<ValorCargo, decimal> doValor, decimal media, decimal? sollo)
        {
            if (sollo is { } s && tabela.Aceitos(doValor, media).All(aceito => Math.Abs(s - aceito) >= tolerancia))
            {
                lista.Add(new DivergenciaValorCargo(campo, CalculadoraMedicao.Arredondar(media), s));
            }
        }

        Comparar(CampoPlanilha.ValorPosto, v => v.ValorPosto, tabela.ValorPosto, c.ValorPosto);
        Comparar(CampoPlanilha.Remuneracao, v => v.Remuneracao, tabela.Remuneracao, c.Remuneracao);
        Comparar(CampoPlanilha.ValorVaDia, v => v.VaDia, tabela.VaDiaCorrido, c.ValorVaDia);
        return lista;
    }
    /// <summary>
    /// Proposta do Conferidor: primeiro tira a cobertura lançada que o ponto não comprova (até o O do ponto), depois
    /// aumenta a falta com o que sobrar.
    /// </summary>
    private static DivergenciaDias Propor(decimal pagosMedicao, ContaPonto conta, decimal lSollo, decimal oSollo)
    {
        var resto = pagosMedicao - conta.DiasPagos;
        var cobertura = oSollo;
        if (oSollo > conta.Coberturas)
        {
            var reduzir = Math.Min(resto, oSollo - conta.Coberturas);
            cobertura -= reduzir;
            resto -= reduzir;
        }

        var falta = resto > 0 ? lSollo + resto : lSollo;
        return new DivergenciaDias(
            pagosMedicao, conta.DiasPagos, lSollo, oSollo, falta, cobertura,
            conta.AusenciasSemCobertura, conta.CobertasForaDoVinculo);
    }

    private static decimal Menor(decimal sistema, decimal? sollo) => sollo is { } s && s < sistema ? s : sistema;

    /// <summary>Copia os valores calculados para a linha já gravada: o id fica estável (AjusteManual da etapa 4).</summary>
    public static void CopiarValores(LinhaMedicao de, LinhaMedicao para)
    {
        para.CargoId = de.CargoId;
        para.LinhaPlanilha = de.LinhaPlanilha;
        para.DiasPagosPonto = de.DiasPagosPonto;
        para.DiasPagosMedicao = de.DiasPagosMedicao;
        para.FaltaDiasSollo = de.FaltaDiasSollo;
        para.CoberturaDiasSollo = de.CoberturaDiasSollo;
        para.LicencaDias = de.LicencaDias;
        para.ValorPosto = de.ValorPosto;
        para.Remuneracao = de.Remuneracao;
        para.DiasFaturados = de.DiasFaturados;
        para.FaltaDias = de.FaltaDias;
        para.FaltaHoras = de.FaltaHoras;
        para.FaltaMinutos = de.FaltaMinutos;
        para.CoberturaDias = de.CoberturaDias;
        para.TotalPosto = de.TotalPosto;
        para.Glosa = de.Glosa;
        para.OptanteVt = de.OptanteVt;
        para.VtValor = de.VtValor;
        para.VaDia = de.VaDia;
        para.VaDias = de.VaDias;
        para.VaTotal = de.VaTotal;
        para.SalarioBruto = de.SalarioBruto;
        para.ProvisaoDecimoTerceiro = de.ProvisaoDecimoTerceiro;
        para.ProvisaoFerias = de.ProvisaoFerias;
        para.ProvisaoFgtsRescisao = de.ProvisaoFgtsRescisao;
        para.ProvisaoGrupoA = de.ProvisaoGrupoA;
        para.ProvisaoTotal = de.ProvisaoTotal;
        para.CalculadaEm = de.CalculadaEm;
    }
}
