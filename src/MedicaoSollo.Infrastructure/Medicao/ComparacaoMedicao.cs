using System.Globalization;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Conferencia;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;

namespace MedicaoSollo.Infrastructure.Medicao;

/// <summary>Diferenças de uma coluna entre a planilha gerada e a da Sollo, só nas linhas pareadas.</summary>
/// <param name="SomaDiferencas">Σ (sistema − Sollo).</param>
public sealed record DiferencaColuna(
    string Letra, string Titulo, int Comparadas, int Diferentes, decimal SomaDiferencas, decimal MaiorDiferenca,
    decimal TotalSistema, decimal TotalSollo);

/// <summary>
/// Diferença em E (valor do posto) das linhas pareadas de um cargo do sistema. <see cref="ESistema"/> é o valor do cargo
/// (null = sem valor); <see cref="ESolloMinimo"/>/<see cref="ESolloMaximo"/>, a faixa de E na planilha da Sollo.
/// <see cref="CargoDiferenteNaSollo"/> = linhas em que o texto do cargo da Sollo não é o do sistema.
/// </summary>
public sealed record DiferencaEPorCargo(
    string Cargo, int Linhas, int Diferentes, decimal SomaDiferencas, decimal? ESistema, decimal? ESolloMinimo,
    decimal? ESolloMaximo, int CargoDiferenteNaSollo);

/// <summary>Quantas linhas não pareadas têm um motivo (uma linha pode ter mais de um).</summary>
public sealed record ContagemMotivo(string Motivo, int Quantidade);

/// <summary>
/// O colaborador como está no cadastro (todos os do contrato, com ou sem vínculo no mês), só para explicar as linhas
/// que não parearam. <see cref="Matriculas"/>: a atual primeiro, depois as antigas.
/// </summary>
public sealed record CadastroComparacao(Guid Id, string Nome, IReadOnlyList<string> Matriculas, DateOnly? Admissao, DateOnly? Demissao);

/// <summary>Resultado da comparação: só contagens e somas, nunca nome, matrícula ou linha identificável por pessoa.</summary>
/// <param name="ColunasFaltasDaSollo">Com <c>--faltas-da-sollo</c>: E, F, P, Y e Z–AD recalculados com L, M, N e O da
/// Sollo (null sem a opção).</param>
/// <param name="SemValorFaltasDaSollo">Pares fora dessa conta porque o cargo do sistema não tem valor.</param>
public sealed record RelatorioComparacaoMedicao(
    int LinhasSollo,
    int LinhasSistema,
    int PareadasPorMatricula,
    int PareadasPorNome,
    int SoNaSollo,
    int SoNoSistema,
    int Ambiguas,
    IReadOnlyList<DiferencaColuna> Colunas,
    IReadOnlyList<(int Coluna, string Titulo)> CabecalhoSollo,
    IReadOnlyList<DiferencaEPorCargo> EPorCargo,
    IReadOnlyList<ContagemMotivo> MotivosSoNoSistema,
    IReadOnlyList<ContagemMotivo> MotivosSoNaSollo,
    IReadOnlyList<ContagemMotivo> AvisosSistema,
    IReadOnlyList<DiferencaColuna>? ColunasFaltasDaSollo,
    int SemValorFaltasDaSollo);

/// <summary>
/// docs/04 4-F (M4, passo 3): compara, linha a linha, a medição gerada com a planilha da Sollo do mesmo mês (é o que
/// valida novembro). Pareia pela matrícula (sem zeros à esquerda; só com 3 caracteres ou mais) e depois pelo nome
/// normalizado; mais de um candidato = ambígua (fica fora). Para cada coluna de valor, conta quantas linhas diferem
/// (dias: qualquer diferença; dinheiro: mais de meio centavo) e soma as diferenças. Vazio conta como zero. Puro.
/// <para>Também (15/12): a diferença em E por cargo, os motivos das linhas que só estão de um lado, os avisos do
/// sistema por código e, com <c>faltasDaSollo</c>, a nossa fórmula com as faltas da Sollo (isola o erro da fórmula do
/// erro dos dados).</para>
/// </summary>
public static class ComparacaoMedicao
{
    private const decimal ToleranciaMoeda = 0.005m;

    public const string SemCargoRotulo = "(sem cargo)";

    // Motivos das linhas só no sistema.
    public const string MotivoSemPonto = "sem ponto no mês (aviso SEM_PONTO)";
    public const string MotivoDesligadoNoMes = "desligado no mês";
    public const string MotivoAdmitidoNoMes = "admitido no mês";
    public const string MotivoSemMatricula = "sem matrícula (ou com menos de 3 caracteres)";
    public const string MotivoMatriculaNaoEstaNaSollo = "matrícula não aparece na planilha da Sollo";
    public const string MotivoMatriculaEmLinhaDeFora = "matrícula numa linha da Sollo que ficou de fora (ambígua ou repetida)";
    public const string MotivoMatriculaAntigaNaSollo = "a Sollo usa uma matrícula antiga do cadastro";
    public const string MotivoNomeParecidoSoNaSollo = "nome parecido com uma linha só na Sollo (matrícula diferente?)";
    public const string MotivoSemCargo = "sem cargo no cadastro";
    public const string MotivoNenhum = "nenhum motivo identificado";

    // Motivos das linhas só na Sollo.
    public const string MotivoForaDoCadastro = "não está no cadastro (nem pela matrícula, nem pelo nome)";
    public const string MotivoForaDoVinculo = "está no cadastro, mas sem vínculo no mês (admissão ou desligamento)";
    public const string MotivoMatriculaAntigaNoCadastro = "matrícula da Sollo é uma antiga do cadastro";
    public const string MotivoMatriculaDiferente = "achado no cadastro pelo nome, com outra matrícula";
    public const string MotivoNomeParecidoSoNoSistema = "nome parecido com uma linha só no sistema (matrícula diferente?)";
    public const string MotivoDemissaoAntesDoMes = "demissão na planilha antes do mês";
    public const string MotivoDemissaoNoMes = "demissão na planilha no mês";
    public const string MotivoAdmissaoNoMes = "admissão na planilha no mês";

    private sealed record Coluna(string Letra, string Titulo, bool Moeda, Func<LinhaMedicaoGerada, decimal?> Sistema, Func<LinhaPlanilhaLida, decimal?> Sollo);

    private static readonly Coluna[] Colunas =
    [
        new("E", "Valor do posto", true, l => l.Colaborador.ValorPosto, s => s.Calculados.ValorPosto),
        new("F", "Remuneração", true, l => l.Colaborador.Remuneracao, s => s.Calculados.Remuneracao),
        new("K", "Dias faturados", false, l => l.DiasFaturados, s => s.Calculados.DiasFaturados),
        new("L", "Falta (dia)", false, l => l.FaltaDias, s => s.FaltaDias),
        new("M", "Falta (hora)", false, l => l.FaltaHoras, s => s.FaltaHoras),
        new("N", "Falta (minuto)", false, l => l.FaltaMinutos, s => s.FaltaMinutos),
        new("O", "Cobertura", false, l => l.CoberturaDias, s => s.Cobertura),
        new("P", "Total do posto", true, l => l.Valores?.TotalPosto, s => s.Calculados.TotalPosto),
        new("R", "VA por dia", true, l => l.VaDia, s => s.Calculados.ValorVaDia),
        new("S", "Dias de VA", false, l => l.VaDias, s => s.Calculados.DiasVa),
        new("T", "VA total", true, l => l.VaTotal, s => s.Calculados.TotalVa),
        new("V", "VT GO", true, l => l.VtGo, s => s.Calculados.ValorVtGo ?? (s.OptanteVt == true ? s.ValorVtDia : null)),
        new("Y", "Salário bruto", true, l => l.Valores?.SalarioBruto, s => s.Calculados.SalarioBruto),
        new("Z", "13º", true, l => l.Valores?.DecimoTerceiro, s => s.Calculados.DecimoTerceiro),
        new("AA", "Férias", true, l => l.Valores?.Ferias, s => s.Calculados.Ferias),
        new("AB", "FGTS", true, l => l.Valores?.FgtsRescisao, s => s.Calculados.AdicionalFgts),
        new("AC", "Grupo A", true, l => l.Valores?.GrupoA, s => s.Calculados.GrupoA),
        new("AD", "Total provisionado", true, l => l.Valores?.ProvisaoTotal, s => s.Calculados.TotalProvisionado),
    ];

    /// <summary>As colunas do modo <c>--faltas-da-sollo</c> (pedido de 15/12).</summary>
    private static readonly string[] LetrasFaltasDaSollo = ["E", "F", "P", "Y", "Z", "AA", "AB", "AC", "AD"];

    /// <param name="cadastro">Todos os colaboradores do contrato (opcional): explica as linhas só na Sollo e a matrícula
    /// antiga. Sem ele, esses motivos não aparecem.</param>
    /// <param name="faltasDaSollo">Recalcula E, F, P, Y e Z–AD com L, M, N e O da Sollo (E, F, K e V do sistema).</param>
    public static RelatorioComparacaoMedicao Comparar(
        MedicaoMes medicao, ResultadoLeituraPlanilha sollo, IReadOnlyList<CadastroComparacao>? cadastro = null, bool faltasDaSollo = false)
    {
        var sistema = medicao.Linhas;
        var porMatricula = sistema
            .Where(l => l.Colaborador.Matricula is not null)
            .Select(l => (Chave: ImportacaoPontoExcel.ChaveMatricula(l.Colaborador.Matricula), Linha: l))
            .Where(x => ImportacaoPontoExcel.VinculaPelaMatricula(x.Chave))
            .GroupBy(x => x.Chave)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Linha).ToList());
        var porNome = sistema
            .GroupBy(l => TextoNormalizado.NormalizarNome(l.Colaborador.Nome))
            .ToDictionary(g => g.Key, g => g.ToList());

        var pares = new List<(LinhaMedicaoGerada Sistema, LinhaPlanilhaLida Sollo)>();
        var soNaSollo = new List<LinhaPlanilhaLida>();
        var usadas = new HashSet<Guid>();
        int pelaMatricula = 0, peloNome = 0, ambiguas = 0;
        foreach (var linha in sollo.Linhas)
        {
            LinhaMedicaoGerada? achada = null;
            var ambigua = false;
            var pelaChave = false;
            var chave = ImportacaoPontoExcel.ChaveMatricula(linha.Matricula);
            if (ImportacaoPontoExcel.VinculaPelaMatricula(chave) && porMatricula.TryGetValue(chave, out var candidatos))
            {
                ambigua = candidatos.Count > 1;
                achada = ambigua ? null : candidatos[0];
                pelaChave = achada is not null;
            }

            if (achada is null && !ambigua && porNome.TryGetValue(TextoNormalizado.NormalizarNome(linha.Nome), out var mesmoNome))
            {
                ambigua = mesmoNome.Count > 1;
                achada = ambigua ? null : mesmoNome[0];
            }

            if (achada is not null && usadas.Add(achada.Colaborador.Id))
            {
                pares.Add((achada, linha));
                if (pelaChave)
                {
                    pelaMatricula++;
                }
                else
                {
                    peloNome++;
                }
            }
            else if (achada is not null || ambigua)
            {
                // Mais de um candidato, ou uma segunda linha da Sollo no mesmo colaborador: fica fora.
                ambiguas++;
            }
            else
            {
                soNaSollo.Add(linha);
            }
        }

        var soNoSistema = sistema.Where(l => !usadas.Contains(l.Colaborador.Id)).ToList();

        List<DiferencaColuna>? colunasFaltasDaSollo = null;
        var semValor = 0;
        if (faltasDaSollo)
        {
            var recalculados = new List<(LinhaMedicaoGerada, LinhaPlanilhaLida)>();
            foreach (var (s, p) in pares)
            {
                if (ComFaltasDaSollo(s, p, medicao.Parametros) is { } recalculada)
                {
                    recalculados.Add((recalculada, p));
                }
                else
                {
                    semValor++;
                }
            }

            colunasFaltasDaSollo = Diferencas(Colunas.Where(c => LetrasFaltasDaSollo.Contains(c.Letra)), recalculados);
        }

        return new RelatorioComparacaoMedicao(
            sollo.Linhas.Count,
            sistema.Count,
            pelaMatricula,
            peloNome,
            soNaSollo.Count,
            soNoSistema.Count,
            ambiguas,
            Diferencas(Colunas, pares),
            sollo.Cabecalho ?? [],
            EPorCargo(pares),
            MotivosSoNoSistema(medicao, soNoSistema, soNaSollo, sollo.Linhas, cadastro),
            MotivosSoNaSollo(medicao.Mes, soNaSollo, soNoSistema, cadastro),
            medicao.Avisos.GroupBy(a => a.Codigo)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g => new ContagemMotivo(g.Key, g.Count()))
                .ToList(),
            colunasFaltasDaSollo,
            semValor);
    }

    /// <summary>
    /// A linha do sistema refeita com L, M, N e O da Sollo (vazio = 0); E, F, K, V e VA continuam os do sistema. Null
    /// se o cargo do sistema não tem valor (não há fórmula para aplicar).
    /// </summary>
    public static LinhaMedicaoGerada? ComFaltasDaSollo(LinhaMedicaoGerada s, LinhaPlanilhaLida p, ParametrosCalculoMedicao parametros)
    {
        if (s.Colaborador.ValorPosto is not { } e || s.Colaborador.Remuneracao is not { } f)
        {
            return null;
        }

        var faltaDias = p.FaltaDias ?? 0;
        var faltaHoras = p.FaltaHoras ?? 0;
        var faltaMinutos = p.FaltaMinutos ?? 0;
        var cobertura = p.Cobertura ?? 0;
        var valores = CalculadoraMedicao.Calcular(
            new EntradaCalculo(s.DiasNoMes, e, f, s.DiasFaturados, faltaDias, faltaHoras, faltaMinutos, cobertura,
                s.VtGo ?? 0, s.VaDia ?? 0, s.VaDias ?? 0),
            parametros.DivisorHoraDia,
            parametros.Percentuais);
        return s with
        {
            FaltaDias = faltaDias, FaltaHoras = faltaHoras, FaltaMinutos = faltaMinutos, CoberturaDias = cobertura, Valores = valores,
        };
    }

    private static List<DiferencaColuna> Diferencas(
        IEnumerable<Coluna> colunas, IReadOnlyList<(LinhaMedicaoGerada Sistema, LinhaPlanilhaLida Sollo)> pares) =>
        colunas.Select(c =>
        {
            var diferentes = 0;
            decimal soma = 0, maior = 0, totalSistema = 0, totalSollo = 0;
            foreach (var (s, p) in pares)
            {
                var valorSistema = c.Sistema(s) ?? 0;
                var valorSollo = c.Sollo(p) ?? 0;
                totalSistema += valorSistema;
                totalSollo += valorSollo;
                var diferenca = valorSistema - valorSollo;
                if (Math.Abs(diferenca) > (c.Moeda ? ToleranciaMoeda : 0))
                {
                    diferentes++;
                    soma += diferenca;
                    maior = Math.Max(maior, Math.Abs(diferenca));
                }
            }

            return new DiferencaColuna(c.Letra, c.Titulo, pares.Count, diferentes, soma, maior, totalSistema, totalSollo);
        }).ToList();

    /// <summary>Diferença em E das linhas pareadas, por cargo do sistema (ordem: nome do cargo sem acento).</summary>
    private static List<DiferencaEPorCargo> EPorCargo(IReadOnlyList<(LinhaMedicaoGerada Sistema, LinhaPlanilhaLida Sollo)> pares) =>
        pares.GroupBy(x => x.Sistema.Colaborador.Cargo ?? SemCargoRotulo)
            .OrderBy(g => TextoNormalizado.Normalizar(g.Key), StringComparer.Ordinal)
            .Select(g =>
            {
                var diferentes = 0;
                decimal soma = 0;
                foreach (var (s, p) in g)
                {
                    var diferenca = (s.Colaborador.ValorPosto ?? 0) - (p.Calculados.ValorPosto ?? 0);
                    if (Math.Abs(diferenca) > ToleranciaMoeda)
                    {
                        diferentes++;
                        soma += diferenca;
                    }
                }

                var eSollo = g.Select(x => x.Sollo.Calculados.ValorPosto).OfType<decimal>().ToList();
                var cargoDiferente = g.Count(x => x.Sistema.Colaborador.Cargo is not null
                                                  && TextoNormalizado.Normalizar(x.Sistema.Colaborador.Cargo)
                                                  != TextoNormalizado.Normalizar(x.Sollo.Cargo));
                return new DiferencaEPorCargo(
                    g.Key, g.Count(), diferentes, soma, g.Select(x => x.Sistema.Colaborador.ValorPosto).FirstOrDefault(v => v is not null),
                    eSollo.Count == 0 ? null : eSollo.Min(), eSollo.Count == 0 ? null : eSollo.Max(), cargoDiferente);
            })
            .ToList();

    private static List<ContagemMotivo> MotivosSoNoSistema(
        MedicaoMes medicao, IReadOnlyList<LinhaMedicaoGerada> soNoSistema, IReadOnlyList<LinhaPlanilhaLida> soNaSollo,
        IReadOnlyList<LinhaPlanilhaLida> todasSollo, IReadOnlyList<CadastroComparacao>? cadastro)
    {
        var mes = medicao.Mes;
        var semPonto = medicao.Avisos.Where(a => a.Codigo == CalculoMedicaoMes.AvisoSemPonto && a.ColaboradorId is not null)
            .Select(a => a.ColaboradorId!.Value)
            .ToHashSet();
        var chavesSollo = ChavesValidas(todasSollo.Select(s => s.Matricula));
        var chavesSoNaSollo = ChavesValidas(soNaSollo.Select(s => s.Matricula));
        var matriculasCadastro = (cadastro ?? []).ToDictionary(c => c.Id, c => c.Matriculas);

        var motivos = new List<string>();
        foreach (var linha in soNoSistema)
        {
            var c = linha.Colaborador;
            var achados = new List<string>();
            if (semPonto.Contains(c.Id))
            {
                achados.Add(MotivoSemPonto);
            }

            if (NoMes(c.Demissao, mes))
            {
                achados.Add(MotivoDesligadoNoMes);
            }

            if (NoMes(c.Admissao, mes))
            {
                achados.Add(MotivoAdmitidoNoMes);
            }

            var chave = ImportacaoPontoExcel.ChaveMatricula(c.Matricula);
            if (c.Matricula is null || !ImportacaoPontoExcel.VinculaPelaMatricula(chave))
            {
                achados.Add(MotivoSemMatricula);
            }
            else if (!chavesSollo.Contains(chave))
            {
                achados.Add(MotivoMatriculaNaoEstaNaSollo);
            }
            else
            {
                achados.Add(MotivoMatriculaEmLinhaDeFora);
            }

            if (matriculasCadastro.TryGetValue(c.Id, out var todas)
                && todas.Skip(1).Select(m => ImportacaoPontoExcel.ChaveMatricula(m)).Any(chavesSoNaSollo.Contains))
            {
                achados.Add(MotivoMatriculaAntigaNaSollo);
            }

            if (soNaSollo.Any(s => SemelhancaNome.Calcular(s.Nome, c.Nome) >= SemelhancaNome.Minima))
            {
                achados.Add(MotivoNomeParecidoSoNaSollo);
            }

            if (c.Cargo is null)
            {
                achados.Add(MotivoSemCargo);
            }

            if (achados.Count == 0)
            {
                achados.Add(MotivoNenhum);
            }

            motivos.AddRange(achados);
        }

        return Contar(motivos,
        [
            MotivoSemPonto, MotivoDesligadoNoMes, MotivoAdmitidoNoMes, MotivoSemMatricula, MotivoMatriculaNaoEstaNaSollo,
            MotivoMatriculaEmLinhaDeFora, MotivoMatriculaAntigaNaSollo, MotivoNomeParecidoSoNaSollo, MotivoSemCargo, MotivoNenhum,
        ]);
    }

    private static List<ContagemMotivo> MotivosSoNaSollo(
        MesCompetencia mes, IReadOnlyList<LinhaPlanilhaLida> soNaSollo, IReadOnlyList<LinhaMedicaoGerada> soNoSistema,
        IReadOnlyList<CadastroComparacao>? cadastro)
    {
        // Todas as matrículas do cadastro (atual = posição 0) e os nomes normalizados.
        var porChave = new Dictionary<string, List<(CadastroComparacao Colaborador, bool Atual)>>();
        foreach (var c in cadastro ?? [])
        {
            for (var i = 0; i < c.Matriculas.Count; i++)
            {
                var chave = ImportacaoPontoExcel.ChaveMatricula(c.Matriculas[i]);
                if (ImportacaoPontoExcel.VinculaPelaMatricula(chave))
                {
                    if (!porChave.TryGetValue(chave, out var lista))
                    {
                        porChave[chave] = lista = [];
                    }

                    lista.Add((c, i == 0));
                }
            }
        }

        var porNome = (cadastro ?? []).GroupBy(c => TextoNormalizado.NormalizarNome(c.Nome)).ToDictionary(g => g.Key, g => g.ToList());

        var motivos = new List<string>();
        foreach (var linha in soNaSollo)
        {
            var achados = new List<string>();
            var chave = ImportacaoPontoExcel.ChaveMatricula(linha.Matricula);
            var temMatricula = linha.Matricula is not null && ImportacaoPontoExcel.VinculaPelaMatricula(chave);
            if (!temMatricula)
            {
                achados.Add(MotivoSemMatricula);
            }

            if (cadastro is not null)
            {
                CadastroComparacao? achado = null;
                var pelaAntiga = false;
                var outraMatricula = false;
                if (temMatricula && porChave.TryGetValue(chave, out var pelaChave) && pelaChave.Count == 1)
                {
                    achado = pelaChave[0].Colaborador;
                    pelaAntiga = !pelaChave[0].Atual;
                }
                else if (porNome.TryGetValue(TextoNormalizado.NormalizarNome(linha.Nome), out var mesmoNome) && mesmoNome.Count == 1)
                {
                    achado = mesmoNome[0];
                    outraMatricula = temMatricula;
                }

                if (achado is null)
                {
                    achados.Add(MotivoForaDoCadastro);
                }
                else if (!CruzaOMes(achado, mes))
                {
                    achados.Add(MotivoForaDoVinculo);
                }
                else if (pelaAntiga)
                {
                    achados.Add(MotivoMatriculaAntigaNoCadastro);
                }
                else if (outraMatricula)
                {
                    achados.Add(MotivoMatriculaDiferente);
                }
            }

            if (soNoSistema.Any(s => SemelhancaNome.Calcular(s.Colaborador.Nome, linha.Nome) >= SemelhancaNome.Minima))
            {
                achados.Add(MotivoNomeParecidoSoNoSistema);
            }

            if (linha.Demissao is { } demissao && demissao < mes.PrimeiroDia)
            {
                achados.Add(MotivoDemissaoAntesDoMes);
            }

            if (NoMes(linha.Demissao, mes))
            {
                achados.Add(MotivoDemissaoNoMes);
            }

            if (NoMes(linha.Admissao, mes))
            {
                achados.Add(MotivoAdmissaoNoMes);
            }

            if (achados.Count == 0)
            {
                achados.Add(MotivoNenhum);
            }

            motivos.AddRange(achados);
        }

        return Contar(motivos,
        [
            MotivoSemMatricula, MotivoForaDoCadastro, MotivoForaDoVinculo, MotivoMatriculaAntigaNoCadastro, MotivoMatriculaDiferente,
            MotivoNomeParecidoSoNoSistema, MotivoDemissaoAntesDoMes, MotivoDemissaoNoMes, MotivoAdmissaoNoMes, MotivoNenhum,
        ]);
    }

    private static HashSet<string> ChavesValidas(IEnumerable<string?> matriculas) =>
        matriculas.Select(m => ImportacaoPontoExcel.ChaveMatricula(m))
            .Where(ImportacaoPontoExcel.VinculaPelaMatricula)
            .ToHashSet(StringComparer.Ordinal);

    private static bool NoMes(DateOnly? data, MesCompetencia mes) =>
        data is { } d && d >= mes.PrimeiroDia && d <= mes.UltimoDia;

    private static bool CruzaOMes(CadastroComparacao c, MesCompetencia mes) =>
        (c.Admissao is null || c.Admissao <= mes.UltimoDia) && (c.Demissao is null || c.Demissao >= mes.PrimeiroDia);

    /// <summary>Contagem na ordem dada, só dos motivos que apareceram.</summary>
    private static List<ContagemMotivo> Contar(IEnumerable<string> motivos, IReadOnlyList<string> ordem)
    {
        var contagem = motivos.GroupBy(m => m).ToDictionary(g => g.Key, g => g.Count());
        return ordem.Where(contagem.ContainsKey).Select(m => new ContagemMotivo(m, contagem[m])).ToList();
    }

    /// <summary>A saída do comando: estrutura do cabeçalho, contagens e diferenças por coluna. Nunca nome ou matrícula.</summary>
    public static IEnumerable<string> Linhas(MesCompetencia mes, RelatorioComparacaoMedicao r)
    {
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        string Dinheiro(decimal? valor) => valor is { } v ? v.ToString("N2", pt) : "vazio";

        yield return $"Comparação da medição de {mes} (sistema × planilha da Sollo; só leitura)";
        yield return "Cabeçalho da planilha da Sollo (para conferir o layout gerado):";
        foreach (var (coluna, titulo) in r.CabecalhoSollo)
        {
            yield return $"  {Letra(coluna)}: {titulo}";
        }

        yield return $"Linhas: Sollo {r.LinhasSollo}, sistema {r.LinhasSistema}";
        yield return $"Pareadas: {r.PareadasPorMatricula + r.PareadasPorNome} (matrícula {r.PareadasPorMatricula}, nome {r.PareadasPorNome}); "
                     + $"só na Sollo {r.SoNaSollo}; só no sistema {r.SoNoSistema}; ambíguas {r.Ambiguas}";
        foreach (var linha in TabelaColunas(r.Colunas, pt))
        {
            yield return linha;
        }

        yield return "Diferença em E por cargo do sistema (linhas pareadas) | linhas | diferentes | soma (sistema − Sollo) | E sistema | E Sollo (mín–máx) | cargo com outro texto na Sollo";
        foreach (var c in r.EPorCargo)
        {
            yield return $"  {c.Cargo}: {c.Linhas} | {c.Diferentes} | {Dinheiro(c.SomaDiferencas)} | {Dinheiro(c.ESistema)} | "
                         + $"{Dinheiro(c.ESolloMinimo)}–{Dinheiro(c.ESolloMaximo)} | {c.CargoDiferenteNaSollo}";
        }

        yield return $"Só no sistema ({r.SoNoSistema}), por motivo (uma linha pode ter mais de um):";
        foreach (var m in r.MotivosSoNoSistema)
        {
            yield return $"  {m.Motivo}: {m.Quantidade}";
        }

        yield return $"Só na Sollo ({r.SoNaSollo}), por motivo (uma linha pode ter mais de um):";
        foreach (var m in r.MotivosSoNaSollo)
        {
            yield return $"  {m.Motivo}: {m.Quantidade}";
        }

        yield return "Avisos do sistema por código (linhas com o aviso):";
        foreach (var a in r.AvisosSistema)
        {
            yield return $"  {a.Motivo}: {a.Quantidade}";
        }

        if (r.ColunasFaltasDaSollo is { } faltas)
        {
            yield return "--faltas-da-sollo: nossa fórmula com L, M, N e O da Sollo (E, F, K, V e VA do sistema), "
                         + $"{r.SemValorFaltasDaSollo} par(es) fora por cargo sem valor no sistema";
            foreach (var linha in TabelaColunas(faltas, pt))
            {
                yield return linha;
            }
        }
    }

    private static IEnumerable<string> TabelaColunas(IReadOnlyList<DiferencaColuna> colunas, CultureInfo pt)
    {
        yield return "Coluna | comparadas | diferentes | soma (sistema − Sollo) | maior diferença | total sistema | total Sollo";
        foreach (var c in colunas)
        {
            yield return $"  {c.Letra} {c.Titulo}: {c.Comparadas} | {c.Diferentes} | {c.SomaDiferencas.ToString("N2", pt)} | "
                         + $"{c.MaiorDiferenca.ToString("N2", pt)} | {c.TotalSistema.ToString("N2", pt)} | {c.TotalSollo.ToString("N2", pt)}";
        }
    }

    /// <summary>1 → A, 27 → AA.</summary>
    public static string Letra(int coluna)
    {
        var letra = string.Empty;
        while (coluna > 0)
        {
            var resto = (coluna - 1) % 26;
            letra = (char)('A' + resto) + letra;
            coluna = (coluna - 1) / 26;
        }

        return letra;
    }
}
