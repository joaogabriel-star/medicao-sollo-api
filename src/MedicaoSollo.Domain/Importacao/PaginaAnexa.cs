using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Importacao;

/// <summary>
/// Páginas do PDF único que não são cartão de ponto (atestados e outros documentos), docs/02 seção 3.5-A.
/// Um item agrupa só páginas consecutivas com o MESMO dono sugerido; sem sugestão, é uma página por item.
/// É recriada a cada processamento; a decisão da fiscalização sobrevive em <see cref="DecisaoPaginaAnexa"/>.
/// </summary>
public sealed class PaginaAnexa : EntidadeBase
{
    public Guid CompetenciaId { get; set; }

    /// <summary>O PDF único (ArquivoImportado do tipo ponto).</summary>
    public Guid ArquivoId { get; set; }

    public int PaginaInicial { get; private set; }
    public int PaginaFinal { get; private set; }

    public StatusVinculo Status { get; private set; } = StatusVinculo.SemSugestao;
    public Guid? ColaboradorSugeridoId { get; private set; }

    /// <summary>Null quando não há sugestão.</summary>
    public OrigemSugestao? OrigemSugestao { get; private set; }

    /// <summary>Depois de confirmado.</summary>
    public Guid? ColaboradorId { get; private set; }

    /// <summary>Informado na confirmação (atestado médico, de comparecimento...).</summary>
    public TipoAnexo? TipoAnexo { get; private set; }

    public Guid? DecididoPorId { get; private set; }
    public DateTimeOffset? DecididoEm { get; private set; }

    /// <summary>
    /// v0.8: dias que a fiscalização disse que a página comprova (quadradinhos da T03), em ordem. Vazio = o vínculo é
    /// automático, pelo tipo e pela proximidade (<c>VinculadorAnexos</c>). Só existe em página confirmada.
    /// </summary>
    public List<DateOnly> Datas { get; private set; } = new();

    /// <summary>
    /// 3c-B (09/12): datas dd/mm/aaaa do mês da competência escritas no texto das páginas do item, em ordem. Vazio se a
    /// página é imagem. Preenchidas no processamento; a ligação automática prefere esses dias aos da proximidade.
    /// </summary>
    public List<DateOnly> DatasLidas { get; private set; } = new();

    private PaginaAnexa()
    {
        // Usado pelo EF Core.
    }

    public PaginaAnexa(Guid competenciaId, Guid arquivoId, int paginaInicial, int paginaFinal)
    {
        if (paginaInicial < 1 || paginaFinal < paginaInicial)
        {
            throw new ExcecaoDominio("Intervalo de páginas inválido.");
        }

        CompetenciaId = competenciaId;
        ArquivoId = arquivoId;
        PaginaInicial = paginaInicial;
        PaginaFinal = paginaFinal;
    }

    public IEnumerable<int> Paginas => Enumerable.Range(PaginaInicial, PaginaFinal - PaginaInicial + 1);

    /// <summary>3c-B: grava as datas lidas no texto (já filtradas para o mês da competência).</summary>
    public void DefinirDatasLidas(IEnumerable<DateOnly> datas) => DatasLidas = datas.Distinct().Order().ToList();

    public void Sugerir(Guid colaboradorId, OrigemSugestao origem)
    {
        ColaboradorSugeridoId = colaboradorId;
        OrigemSugestao = origem;
        Status = StatusVinculo.Sugerido;
    }

    /// <summary>
    /// Confirma (ou troca) o colaborador. A sugestão continua guardada, para a tela mostrar de onde veio.
    /// <paramref name="datas"/> (v0.8): os dias que a página comprova; nulo ou vazio = vínculo automático.
    /// </summary>
    public void Confirmar(Guid colaboradorId, TipoAnexo? tipoAnexo, Guid usuarioId, DateTimeOffset em, IEnumerable<DateOnly>? datas = null)
    {
        ColaboradorId = colaboradorId;
        TipoAnexo = tipoAnexo;
        Status = StatusVinculo.Confirmado;
        DecididoPorId = usuarioId;
        DecididoEm = em;
        Datas = (datas ?? Enumerable.Empty<DateOnly>()).Distinct().Order().ToList();
    }

    /// <summary>A página não é documento de colaborador (capa, folha em branco).</summary>
    public void Descartar(Guid usuarioId, DateTimeOffset em)
    {
        ColaboradorId = null;
        TipoAnexo = null;
        Datas = new();
        Status = StatusVinculo.Descartado;
        DecididoPorId = usuarioId;
        DecididoEm = em;
    }

    /// <summary>Reaplica uma decisão já tomada para estas páginas num processamento anterior (mesmo PDF).</summary>
    public void Reaplicar(DecisaoPaginaAnexa decisao)
    {
        if (decisao.Descartada)
        {
            Descartar(decisao.DecididoPorId, decisao.DecididoEm);
        }
        else if (decisao.ColaboradorId is { } colaboradorId)
        {
            Confirmar(colaboradorId, decisao.TipoAnexo, decisao.DecididoPorId, decisao.DecididoEm, decisao.Datas);
        }
    }
}

/// <summary>
/// Decisão da fiscalização sobre UMA página do PDF único, guardada pela chave contrato + SHA-256 do PDF + página
/// (docs/02 seção 3.5-A; Q9). Reprocessar o mesmo PDF reaplica a decisão; um PDF novo (outro hash) começa do zero.
/// </summary>
public sealed class DecisaoPaginaAnexa : EntidadeBase
{
    private DecisaoPaginaAnexa()
    {
        // Usado pelo EF Core.
    }

    public DecisaoPaginaAnexa(Guid contratoId, string sha256Pdf, int pagina)
    {
        if (string.IsNullOrWhiteSpace(sha256Pdf) || pagina < 1)
        {
            throw new ExcecaoDominio("Decisão de página exige o hash do PDF e o número da página.");
        }

        ContratoId = contratoId;
        Sha256Pdf = sha256Pdf;
        Pagina = pagina;
    }

    public Guid ContratoId { get; private set; }
    public string Sha256Pdf { get; private set; } = string.Empty;
    public int Pagina { get; private set; }

    /// <summary>Null quando a página foi descartada.</summary>
    public Guid? ColaboradorId { get; private set; }
    public TipoAnexo? TipoAnexo { get; private set; }
    public bool Descartada { get; private set; }

    public Guid DecididoPorId { get; private set; }
    public DateTimeOffset DecididoEm { get; private set; }

    /// <summary>v0.8: os dias que o item comprova (o mesmo valor em cada página do item). Vazio = automático.</summary>
    public List<DateOnly> Datas { get; private set; } = new();

    /// <summary>Copia a decisão atual do item (confirmado ou descartado).</summary>
    public void Registrar(PaginaAnexa item)
    {
        if (item.Status is not (StatusVinculo.Confirmado or StatusVinculo.Descartado) || item.DecididoPorId is null || item.DecididoEm is null)
        {
            throw new ExcecaoDominio("Só se registra a decisão de uma página confirmada ou descartada.");
        }

        Descartada = item.Status == StatusVinculo.Descartado;
        ColaboradorId = item.ColaboradorId;
        TipoAnexo = item.TipoAnexo;
        Datas = item.Datas.ToList();
        DecididoPorId = item.DecididoPorId.Value;
        DecididoEm = item.DecididoEm.Value;
    }
}
