using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.Contratos;

/// <summary>Contrato de terceirização (docs/01 seção 10). O MVP tem um só, mas o modelo suporta vários.</summary>
public sealed class Contrato : EntidadeBase
{
    private Contrato()
    {
        // Usado pelo EF Core.
    }

    public Contrato(
        string numero,
        string contratante,
        string contratada,
        string cnpjContratada,
        string objeto,
        DateOnly vigenciaInicio,
        DateOnly? vigenciaFim)
    {
        Numero = TextoNormalizado.LimparEspacos(numero);
        Contratante = TextoNormalizado.LimparEspacos(contratante);
        Contratada = TextoNormalizado.LimparEspacos(contratada);
        CnpjContratada = TextoNormalizado.LimparEspacos(cnpjContratada);
        Objeto = TextoNormalizado.LimparEspacos(objeto);
        DefinirVigencia(vigenciaInicio, vigenciaFim);
    }

    /// <summary>Ex.: "22/2025" (o contrato é o CA nº 22/2025).</summary>
    public string Numero { get; private set; } = string.Empty;

    public string Contratante { get; private set; } = string.Empty;
    public string Contratada { get; private set; } = string.Empty;

    /// <summary>CNPJ da contratada, com máscara. Dado público de pessoa jurídica.</summary>
    public string CnpjContratada { get; private set; } = string.Empty;

    public string Objeto { get; private set; } = string.Empty;

    public DateOnly VigenciaInicio { get; private set; }
    public DateOnly? VigenciaFim { get; private set; }

    public ParametrosContrato Parametros { get; private set; } = new();

    public void DefinirVigencia(DateOnly inicio, DateOnly? fim)
    {
        if (fim is not null && fim < inicio)
        {
            throw new ExcecaoDominio("O fim da vigência não pode ser anterior ao início.");
        }

        VigenciaInicio = inicio;
        VigenciaFim = fim;
    }

    /// <summary>Substitui os parâmetros inteiros, depois de validar.</summary>
    public void AtualizarParametros(ParametrosContrato parametros)
    {
        ArgumentNullException.ThrowIfNull(parametros);

        var erros = parametros.Validar();
        if (erros.Count > 0)
        {
            throw new ExcecaoDominio("Parâmetros inválidos: " + string.Join("; ", erros.Select(e => $"{e.Campo}: {e.Mensagem}")));
        }

        Parametros = parametros;
    }
}
