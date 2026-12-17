using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.Medicao;

/// <summary>VT GO mensal de um colaborador optante (docs/04 4-F). Valor do mês, somado uma vez no total do posto (V).</summary>
public sealed class VtColaboradorMes
{
    public Guid ColaboradorId { get; set; }
    public decimal VtGo { get; set; }
}

/// <summary>Lista gravada em jsonb (precisa de construtor sem parâmetros).</summary>
public sealed class VtsColaboradoresMes : List<VtColaboradorMes>
{
    public VtsColaboradoresMes()
    {
    }

    public VtsColaboradoresMes(IEnumerable<VtColaboradorMes> itens)
        : base(itens)
    {
    }
}

/// <summary>
/// docs/04 4-F (M4): parâmetros do mês da medição gerada, um por contrato e mês. <see cref="Va"/> = valor do VA por dia
/// (R), null = sem VA no mês (decisão de 15/12: <c>va: null</c>); <see cref="VtPorColaborador"/> = VT GO (V) dos
/// optantes. Sem linha gravada, vale o padrão: VA null e nenhum VT ("vazios por padrão"). Dinheiro sempre decimal.
/// </summary>
public sealed class ParametrosMedicaoMes : EntidadeBase
{
    private ParametrosMedicaoMes()
    {
        // Usado pelo EF Core.
    }

    public ParametrosMedicaoMes(Guid contratoId, MesCompetencia mes)
    {
        ContratoId = contratoId;
        Mes = mes.PrimeiroDia;
    }

    public Guid ContratoId { get; private set; }

    /// <summary>Dia 1 do mês.</summary>
    public DateOnly Mes { get; private set; }

    public decimal? Va { get; private set; }
    public VtsColaboradoresMes VtPorColaborador { get; private set; } = new();
    public Guid AtualizadoPorId { get; private set; }
    public DateTimeOffset AtualizadoEm { get; private set; }

    /// <summary>Substitui tudo. A validação (valores e colaboradores) é feita antes, na rota.</summary>
    public void Definir(decimal? va, IEnumerable<VtColaboradorMes> vts, Guid usuarioId, DateTimeOffset em)
    {
        if (va < 0)
        {
            throw new ExcecaoDominio("O VA não pode ser negativo.");
        }

        var lista = vts.ToList();
        if (lista.Any(v => v.VtGo < 0))
        {
            throw new ExcecaoDominio("O VT não pode ser negativo.");
        }

        Va = va;
        VtPorColaborador = new VtsColaboradoresMes(lista.OrderBy(v => v.ColaboradorId));
        AtualizadoPorId = usuarioId;
        AtualizadoEm = em;
    }
}

/// <summary>
/// docs/04 4-H (16/12): o VA e o VT que a geração usou para um colaborador (o VA vem do cargo e o VT do cadastro, que
/// mudam com o tempo). <see cref="VaDia"/> null = cargo sem VA; <see cref="VtGo"/> null = não optante.
/// </summary>
public sealed class ValorUsadoMedicao
{
    public Guid ColaboradorId { get; set; }
    public decimal? VaDia { get; set; }
    public decimal? DiasVa { get; set; }
    public decimal? VtGo { get; set; }
}

/// <summary>Lista gravada em jsonb (precisa de construtor sem parâmetros). Vazia nas gerações anteriores a 16/12.</summary>
public sealed class ValoresUsadosMedicao : List<ValorUsadoMedicao>
{
    public ValoresUsadosMedicao()
    {
    }

    public ValoresUsadosMedicao(IEnumerable<ValorUsadoMedicao> itens)
        : base(itens)
    {
    }
}

/// <summary>
/// docs/04 4-F: cada planilha de medição gerada fica registrada (quem, quando, hash do arquivo entregue). <see cref="Forcada"/>
/// = gerada pelo Admin com dias pendentes na conferência (<see cref="Pendentes"/> = quantos) ou sem ponto, com o
/// <see cref="Motivo"/> que ele escreveu (<c>?forcar=true&amp;motivo=</c>).
/// </summary>
public sealed class GeracaoMedicao : EntidadeBase
{
    /// <summary>Tamanho mínimo e máximo do motivo de uma geração forçada (depois do trim).</summary>
    public const int MotivoMinimo = 10;
    public const int MotivoMaximo = 1000;

    private GeracaoMedicao()
    {
        // Usado pelo EF Core.
    }

    public GeracaoMedicao(
        Guid contratoId, MesCompetencia mes, string sha256, int linhas, decimal totalPostos, int pendentes, bool forcada,
        Guid geradoPorId, DateTimeOffset geradoEm, string? motivo = null, decimal? glosaTotal = null,
        IEnumerable<ValorUsadoMedicao>? valoresUsados = null)
    {
        Motivo = forcada ? motivo : null;
        GlosaTotal = glosaTotal;
        ValoresUsados = new ValoresUsadosMedicao((valoresUsados ?? []).OrderBy(v => v.ColaboradorId));
        ContratoId = contratoId;
        Mes = mes.PrimeiroDia;
        Sha256 = sha256;
        Linhas = linhas;
        TotalPostos = totalPostos;
        Pendentes = pendentes;
        Forcada = forcada;
        GeradoPorId = geradoPorId;
        GeradoEm = geradoEm;
    }

    public Guid ContratoId { get; private set; }
    public DateOnly Mes { get; private set; }
    public string Sha256 { get; private set; } = string.Empty;
    public int Linhas { get; private set; }

    /// <summary>Soma do total do posto (P) das linhas.</summary>
    public decimal TotalPostos { get; private set; }

    /// <summary>
    /// docs/04 4-G (painel): Σ (L − O) × E / D das linhas com valor, na hora da geração. Null nas gerações anteriores ao
    /// bloco final e quando nenhuma linha tem valor.
    /// </summary>
    public decimal? GlosaTotal { get; private set; }

    /// <summary>docs/04 4-H: o VA (do cargo) e o VT (do cadastro) de cada linha, na hora da geração. Nunca vai para o log.</summary>
    public ValoresUsadosMedicao ValoresUsados { get; private set; } = new();

    public int Pendentes { get; private set; }
    public bool Forcada { get; private set; }

    /// <summary>Só na geração forçada. Texto livre do Admin: nunca vai para o log (o log leva só o tamanho).</summary>
    public string? Motivo { get; private set; }

    public Guid GeradoPorId { get; private set; }
    public DateTimeOffset GeradoEm { get; private set; }
}
