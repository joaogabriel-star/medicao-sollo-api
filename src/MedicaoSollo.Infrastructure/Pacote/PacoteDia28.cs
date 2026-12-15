using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Pacote;

/// <summary>Como a coluna <c>Dias</c> conta (docs/04 4-B, ajustes de 14/12: dias úteis).</summary>
public enum ContagemDiasPacote
{
    Corridos,

    /// <summary>Segunda a sexta. Feriados ainda não são descontados (pendência da M3, que traz o feriado do ponto).</summary>
    Uteis,
}

/// <summary>
/// Um documento do registro que vai para o PDF. No pacote do dia 28, o e-mail da chefia nunca entra. <see cref="Rotulo"/>:
/// só nos complementos do PDF final da medição (M4), o título da página que antecede o documento.
/// </summary>
public sealed record DocumentoPacote(Guid ArquivoId, string CaminhoStorage, string Extensao, long TamanhoBytes, string? Rotulo = null);

/// <summary>
/// Uma linha do pacote, com tudo o que a prévia, o Excel e o PDF precisam. Os nomes só vão para os arquivos do DP; a
/// prévia (JSON) e o log nunca os levam.
/// </summary>
public sealed record ItemPacote(
    Guid RegistroId,
    Guid ColaboradorId,
    string NomeColaborador,
    string? Matricula,
    string? Cargo,
    TipoDocumentoAusencia TipoDocumento,
    DateOnly DataInicio,
    DateOnly DataFim,
    decimal Fracao,
    decimal Dias,
    bool HouveCobertura,
    Guid? SubstitutoId,
    string? NomeSubstituto,
    string? MatriculaSubstituto,
    IReadOnlyList<DocumentoPacote> Documentos,
    bool PontoCoberturaPendente = false,
    IReadOnlyList<DocumentoPacote>? Complementos = null)
{
    public bool TemDocumento => Documentos.Count > 0;

    /// <summary>M4 (PDF final): e-mail de dispensa e ponto de quem cobriu, depois dos documentos. Vazio no dia 28.</summary>
    public IReadOnlyList<DocumentoPacote> ComplementosOuVazio => Complementos ?? [];
}

/// <summary>
/// docs/04 4-B: o pacote do dia 28. Puro: recebe os registros já carregados e monta os itens.
/// <list type="bullet">
/// <item>Entram os registros não excluídos que CRUZAM o mês (início ≤ último dia e fim ≥ dia 1), com status
/// <c>Registrado</c> ou <c>Confirmado</c>; <c>Devolvido</c> fica de fora.</item>
/// <item>Ordem: nome do colaborador (sem acento), depois a data de início.</item>
/// <item><c>Dias</c> = dias úteis (segunda a sexta) do período DENTRO do mês × fração (<see cref="Dias"/>, com
/// <see cref="Contagem"/>). Meio período num sábado ou domingo dá 0.</item>
/// <item>Matrícula e cargo: os atuais do cadastro.</item>
/// <item>Substituto (4-C): o colaborador da lista ou o <c>SubstitutoNome</c> digitado (sem id e sem matrícula).</item>
/// </list>
/// </summary>
public static class PacoteDia28
{
    /// <summary>Decidido em 14/12: dias úteis (segunda a sexta), sem descontar feriados por enquanto.</summary>
    public const ContagemDiasPacote Contagem = ContagemDiasPacote.Uteis;

    public static bool Entra(RegistroAusencia r, MesCompetencia mes) =>
        !r.Excluido
        && r.Status is StatusRegistroAusencia.Registrado or StatusRegistroAusencia.Confirmado
        && r.DataInicio <= mes.UltimoDia
        && r.DataFim >= mes.PrimeiroDia;

    /// <summary>Dias do período dentro do mês (corridos ou úteis), vezes a fração.</summary>
    public static decimal Dias(DateOnly inicio, DateOnly fim, decimal fracao, MesCompetencia mes, ContagemDiasPacote contagem = Contagem)
    {
        var de = inicio > mes.PrimeiroDia ? inicio : mes.PrimeiroDia;
        var ate = fim < mes.UltimoDia ? fim : mes.UltimoDia;
        var dias = 0;
        for (var dia = de; dia <= ate; dia = dia.AddDays(1))
        {
            if (contagem == ContagemDiasPacote.Corridos || dia.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                dias++;
            }
        }

        // decimal sem zeros à direita: 3 × 1,0 = "3", não "3.0".
        return (dias * fracao) / 1.0000000000000000000000000000m;
    }

    /// <summary>Nome legível do tipo, para a coluna <c>Motivo</c> e a página de rosto.</summary>
    public static string NomeTipo(TipoDocumentoAusencia tipo) => tipo switch
    {
        TipoDocumentoAusencia.AtestadoMedico => "Atestado médico",
        TipoDocumentoAusencia.Comparecimento => "Atestado de comparecimento",
        TipoDocumentoAusencia.Acompanhamento => "Atestado de acompanhamento",
        TipoDocumentoAusencia.Declaracao => "Declaração de comparecimento",
        _ => "Outro",
    };

    public static IReadOnlyList<ItemPacote> Montar(
        MesCompetencia mes,
        IEnumerable<RegistroAusencia> registros,
        IReadOnlyDictionary<Guid, Colaborador> colaboradores,
        IReadOnlyDictionary<Guid, Cargo> cargos,
        ILookup<Guid, DocumentoPacote> documentos,
        IReadOnlySet<Guid>? comPontoCobertura = null,
        ILookup<Guid, DocumentoPacote>? complementos = null)
    {
        string? Matricula(Colaborador? c) => c?.Matriculas.FirstOrDefault();

        return registros
            .Where(r => Entra(r, mes))
            .Select(r =>
            {
                var titular = colaboradores.GetValueOrDefault(r.ColaboradorId);
                var substituto = r.SubstitutoId is { } s ? colaboradores.GetValueOrDefault(s) : null;
                var cargo = titular?.CargoAtualId is { } cargoId ? cargos.GetValueOrDefault(cargoId)?.Nome : null;
                return new ItemPacote(
                    r.Id,
                    r.ColaboradorId,
                    titular?.Nome ?? string.Empty,
                    Matricula(titular),
                    cargo,
                    r.TipoDocumento,
                    r.DataInicio,
                    r.DataFim,
                    r.Fracao,
                    Dias(r.DataInicio, r.DataFim, r.Fracao, mes),
                    r.HouveCobertura,
                    r.HouveCobertura ? r.SubstitutoId : null,
                    // 4-C: quem cobriu sem estar na lista entra pelo nome digitado, sem id nem matrícula.
                    r.HouveCobertura ? substituto?.Nome ?? r.SubstitutoNome : null,
                    r.HouveCobertura ? Matricula(substituto) : null,
                    documentos[r.Id].OrderBy(d => d.ArquivoId).ToList(),
                    // 4-C: cobertura sem o ponto de quem cobriu.
                    r.HouveCobertura && comPontoCobertura?.Contains(r.Id) != true,
                    complementos?[r.Id].ToList());
            })
            .OrderBy(i => TextoNormalizado.Normalizar(i.NomeColaborador), StringComparer.Ordinal)
            .ThenBy(i => i.DataInicio)
            .ThenBy(i => i.RegistroId)
            .ToList();
    }
}
