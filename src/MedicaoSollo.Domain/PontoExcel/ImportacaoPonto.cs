using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.PontoExcel;

/// <summary>
/// docs/04 4-D (M3-a): uma importação do Excel do ponto de um mês. O arquivo NÃO é guardado (só o SHA-256 e as
/// contagens); o histórico (<c>GET /ponto/importacoes</c>) sai daqui.
/// </summary>
public sealed class ImportacaoPonto : EntidadeBase
{
    private ImportacaoPonto()
    {
        // Usado pelo EF Core.
    }

    public ImportacaoPonto(
        Guid contratoId,
        MesCompetencia mes,
        DateOnly? dataCorte,
        string sha256,
        ContagensImportacaoPonto contagens,
        Guid importadoPorId,
        DateTimeOffset importadoEm)
    {
        ContratoId = contratoId;
        Mes = mes.PrimeiroDia;
        DataCorte = dataCorte;
        Sha256 = sha256;
        Colaboradores = contagens.Colaboradores;
        Dias = contagens.Dias;
        NaoVinculados = contagens.NaoVinculados;
        Rejeitadas = contagens.Rejeitadas;
        NaoReconhecidas = contagens.NaoReconhecidas;
        ImportadoPorId = importadoPorId;
        ImportadoEm = importadoEm;
    }

    public Guid ContratoId { get; private set; }

    /// <summary>O primeiro dia do mês importado.</summary>
    public DateOnly Mes { get; private set; }

    /// <summary>
    /// A maior data do arquivo (dentro do mês) com alguma batida; null se o arquivo não tem batida nenhuma. Os dias
    /// gravados por esta importação são classificados com ela (seção 4-D, <c>situacao</c>).
    /// </summary>
    public DateOnly? DataCorte { get; private set; }

    public string Sha256 { get; private set; } = string.Empty;

    /// <summary>Colaboradores vinculados com pelo menos um dia gravado.</summary>
    public int Colaboradores { get; private set; }

    public int Dias { get; private set; }
    public int NaoVinculados { get; private set; }
    public int Rejeitadas { get; private set; }

    /// <summary>
    /// Dias com <c>Carga</c> em texto sem tradução NA HORA da importação (retrato: o PUT das traduções recalcula os
    /// dias, não este número).
    /// </summary>
    public int NaoReconhecidas { get; private set; }

    public Guid ImportadoPorId { get; private set; }
    public DateTimeOffset ImportadoEm { get; private set; }

    /// <summary>
    /// docs/04 4-H (16/12): quem estava no arquivo e não foi vinculado (matrícula e nome como vieram), para a
    /// atualização de colaboradores (<c>GET /ponto/atualizacao-colaboradores</c>). Vazia nas importações anteriores a
    /// 16/12. Nome e matrícula só voltam na resposta da API, nunca no log.
    /// </summary>
    public PessoasNaoVinculadasPonto PessoasNaoVinculadas { get; private set; } = new();

    public void RegistrarNaoVinculados(IEnumerable<PessoaNaoVinculadaPonto> pessoas) =>
        PessoasNaoVinculadas = new PessoasNaoVinculadasPonto(pessoas);
}

public sealed record ContagensImportacaoPonto(int Colaboradores, int Dias, int NaoVinculados, int Rejeitadas, int NaoReconhecidas);

/// <summary>Uma pessoa do Excel do ponto sem vínculo no cadastro (gravada em jsonb).</summary>
public sealed class PessoaNaoVinculadaPonto
{
    public string? Matricula { get; set; }
    public string? Nome { get; set; }
}

/// <summary>Lista gravada em jsonb (precisa de construtor sem parâmetros).</summary>
public sealed class PessoasNaoVinculadasPonto : List<PessoaNaoVinculadaPonto>
{
    public PessoasNaoVinculadasPonto()
    {
    }

    public PessoasNaoVinculadasPonto(IEnumerable<PessoaNaoVinculadaPonto> itens)
        : base(itens)
    {
    }
}
