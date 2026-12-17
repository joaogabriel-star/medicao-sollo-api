using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.Cadastros;

/// <summary>Cargo do contrato, com nomes alternativos e histórico de valores (docs/01 seção 9).</summary>
public sealed class Cargo : EntidadeBase
{
    private readonly List<ValorCargo> _valores = new();

    private Cargo()
    {
        // Usado pelo EF Core.
    }

    public Cargo(Guid contratoId, string nome, IEnumerable<string>? aliases, RequisitosCargo? requisitos)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new ExcecaoDominio("O nome do cargo é obrigatório.");
        }

        ContratoId = contratoId;
        Nome = TextoNormalizado.LimparEspacos(nome);
        Aliases = (aliases ?? [])
            .Select(TextoNormalizado.LimparEspacos)
            .Where(a => a.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        Requisitos = requisitos ?? new RequisitosCargo();
    }

    public Guid ContratoId { get; private set; }

    /// <summary>Nome canônico. Ex.: "Técnico em Secretariado".</summary>
    public string Nome { get; private set; } = string.Empty;

    /// <summary>Nomes alternativos encontrados nas fontes. Ex.: "TEC SECRETARIADO".</summary>
    public List<string> Aliases { get; private set; } = new();

    public RequisitosCargo Requisitos { get; private set; } = new();

    public IReadOnlyCollection<ValorCargo> Valores => _valores;

    /// <summary>
    /// Valor do posto pela tabela do contrato (docs/04 seção 4-B, M2): sem vigência, digitado pelo Admin. Nulo até ser
    /// informado. Independe do histórico <see cref="Valores"/>, que é do fluxo antigo de conferência.
    /// </summary>
    public decimal? ValorPostoContrato { get; private set; }

    /// <summary>Remuneração pela tabela do contrato (docs/04 seção 4-B, M2). Valor do cargo, nunca de pessoa.</summary>
    public decimal? RemuneracaoContrato { get; private set; }

    /// <summary>
    /// VA por dia do cargo (docs/04 4-H, 16/12): fixo, editável pelo Admin, usado pela medição gerada (R). Nulo até ser
    /// informado (o seed preenche os 8 cargos do contrato: R$ 46,38 e R$ 47,00). Como o valor do posto, é do cargo e não
    /// tem vigência; independe do <see cref="ValorCargo.VaDia"/> do histórico do fluxo antigo.
    /// </summary>
    public decimal? VaDiaContrato { get; private set; }

    /// <summary>Substitui o VA por dia do cargo. Zero vale (cargo sem VA); negativo não.</summary>
    public void DefinirVaDiaContrato(decimal vaDia)
    {
        if (vaDia < 0m)
        {
            throw new ExcecaoDominio("O VA por dia não pode ser negativo.");
        }

        VaDiaContrato = vaDia;
    }

    /// <summary>Substitui os dois valores da tabela do contrato. Os dois são obrigatórios e maiores que zero.</summary>
    public void DefinirValoresContrato(decimal valorPosto, decimal remuneracao)
    {
        if (valorPosto <= 0m || remuneracao <= 0m)
        {
            throw new ExcecaoDominio("O valor do posto e a remuneração devem ser maiores que zero.");
        }

        ValorPostoContrato = valorPosto;
        RemuneracaoContrato = remuneracao;
    }

    /// <summary>Verdadeiro se o texto lido (planilha ou ponto) corresponde a este cargo.</summary>
    public bool Corresponde(string? nomeLido)
    {
        var alvo = TextoNormalizado.Normalizar(nomeLido);
        if (alvo.Length == 0)
        {
            return false;
        }

        return TextoNormalizado.Normalizar(Nome) == alvo
            || Aliases.Any(a => TextoNormalizado.Normalizar(a) == alvo);
    }

    public void AtualizarRequisitos(RequisitosCargo requisitos)
    {
        ArgumentNullException.ThrowIfNull(requisitos);
        if (requisitos.ExperienciaMesesMin < 0 || requisitos.ExperienciaAdmPublicaMesesMin < 0)
        {
            throw new ExcecaoDominio("A experiência mínima não pode ser negativa.");
        }

        requisitos.Cursos = (requisitos.Cursos ?? [])
            .Select(TextoNormalizado.LimparEspacos)
            .Where(c => c.Length > 0)
            .ToList();
        Requisitos = requisitos;
    }

    /// <summary>Valor vigente numa data. Nulo se não houver vigência que cubra a data.</summary>
    public ValorCargo? ValorVigenteEm(DateOnly data) =>
        _valores.Where(v => v.VigenteEm(data)).MaxBy(v => v.VigenciaInicio);

    /// <summary>
    /// Registra uma nova vigência de valores e encerra a anterior no dia anterior ao início da nova.
    /// </summary>
    public ValorCargo DefinirNovaVigencia(decimal valorPosto, decimal remuneracao, decimal vaDia, DateOnly inicio)
    {
        if (valorPosto <= 0m || remuneracao <= 0m)
        {
            throw new ExcecaoDominio("O valor do posto e a remuneração devem ser maiores que zero.");
        }

        if (vaDia < 0m)
        {
            throw new ExcecaoDominio("O VA por dia não pode ser negativo.");
        }

        if (_valores.Any(v => v.VigenciaInicio >= inicio))
        {
            throw new ExcecaoDominio("A nova vigência deve começar depois do início da última vigência registrada.");
        }

        foreach (var aberta in _valores.Where(v => v.VigenciaFim is null || v.VigenciaFim >= inicio))
        {
            aberta.Encerrar(inicio.AddDays(-1));
        }

        var novo = new ValorCargo(Id, valorPosto, remuneracao, vaDia, inicio);
        _valores.Add(novo);
        return novo;
    }
}
