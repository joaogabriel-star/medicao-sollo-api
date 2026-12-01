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
