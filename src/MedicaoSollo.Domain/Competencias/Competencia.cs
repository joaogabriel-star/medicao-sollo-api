using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Competencias;

/// <summary>
/// Competência mensal de um contrato. O status só muda por <see cref="Executar"/>,
/// que consulta a <see cref="MaquinaEstadosCompetencia"/>.
/// </summary>
public sealed class Competencia : EntidadeBase
{
    private readonly List<HistoricoStatusCompetencia> _historico = new();

    private Competencia()
    {
        // Usado pelo EF Core.
    }

    public static Competencia Criar(Guid contratoId, MesCompetencia mes, Guid criadaPor, DateTimeOffset agora)
    {
        var competencia = new Competencia
        {
            ContratoId = contratoId,
            Mes = mes.ToString(),
            DiasNoMes = mes.DiasNoMes,
            Status = StatusCompetencia.Rascunho,
            CriadaEm = agora,
            AtualizadaEm = agora,
        };
        competencia._historico.Add(
            new HistoricoStatusCompetencia(competencia.Id, null, StatusCompetencia.Rascunho, criadaPor, agora));
        return competencia;
    }

    public Guid ContratoId { get; private set; }

    /// <summary>"AAAA-MM". Único por contrato.</summary>
    public string Mes { get; private set; } = string.Empty;

    /// <summary>d na fórmula C01.</summary>
    public int DiasNoMes { get; private set; }

    public StatusCompetencia Status { get; private set; }
    public string? NumeroOficio { get; private set; }
    public string? NumeroNf { get; private set; }
    public string? NumeroProcessoSei { get; private set; }
    public DateTimeOffset CriadaEm { get; private set; }
    public DateTimeOffset AtualizadaEm { get; private set; }

    public IReadOnlyCollection<HistoricoStatusCompetencia> Historico => _historico;

    /// <param name="solloOperaEnvio">Parâmetro do contrato (docs/02 v0.7, revisão de 03/12).</param>
    public IReadOnlyList<AcaoCompetencia> AcoesPermitidas(Perfil perfil, bool solloOperaEnvio) =>
        MaquinaEstadosCompetencia.AcoesPermitidas(Status, perfil, solloOperaEnvio);

    /// <summary>
    /// Visibilidade de valores (docs/02 seção 3.7, v0.6). Só a Sollo pode ser restringida, e apenas quando o contrato
    /// tem <c>restringirValoresSollo = true</c> (padrão <c>false</c>, D24): nesse caso, antes de <c>Fechada</c> ela não vê
    /// glosa, pontos de IMR nem glosa sugerida. Os demais perfis sempre veem.
    /// <c>valoresRestritos</c> nos DTOs é o inverso deste método.
    /// </summary>
    public bool ValoresVisiveisPara(Perfil perfil, bool restringirValoresSollo) =>
        perfil != Perfil.Sollo || !restringirValoresSollo || EstaFechadaOuAlem(Status);

    public static bool EstaFechadaOuAlem(StatusCompetencia status) => status is
        StatusCompetencia.Fechada or StatusCompetencia.NfAutorizada or
        StatusCompetencia.NfRecebida or StatusCompetencia.EncaminhadaSei;

    /// <summary>Executa uma ação. Lança <see cref="TransicaoInvalidaException"/> se não for permitida.</summary>
    /// <param name="solloOperaEnvio">Parâmetro do contrato (docs/02 v0.7, revisão de 03/12).</param>
    public void Executar(AcaoCompetencia acao, Perfil perfil, bool solloOperaEnvio, Guid usuarioId, DateTimeOffset agora)
    {
        var destino = MaquinaEstadosCompetencia.ProximoStatus(Status, perfil, acao, solloOperaEnvio);
        AtualizadaEm = agora;

        if (destino == Status)
        {
            return; // "processar" não muda o status nem gera histórico.
        }

        _historico.Add(new HistoricoStatusCompetencia(Id, Status, destino, usuarioId, agora));
        Status = destino;
    }

    /// <summary>
    /// docs/04 4-G: fecha o mês no fluxo novo (<see cref="FechamentoMes"/>). Lança <see cref="TransicaoInvalidaException"/>
    /// se o status ou o perfil não permitem. As condições de dados (bloqueios) são conferidas pela API antes.
    /// </summary>
    public void FecharMes(Perfil perfil, Guid usuarioId, DateTimeOffset agora, bool forcado, string? motivo)
    {
        if (!FechamentoMes.StatusPermite(Status) || !FechamentoMes.PapelPermite(perfil))
        {
            throw new TransicaoInvalidaException(Status, perfil, AcaoCompetencia.Fechar);
        }

        _historico.Add(new HistoricoStatusCompetencia(Id, Status, StatusCompetencia.Fechada, usuarioId, agora, forcado, motivo));
        Status = StatusCompetencia.Fechada;
        AtualizadaEm = agora;
    }

    public void DefinirNumeroOficio(string? numero) => NumeroOficio = Limpar(numero);
    public void DefinirNumeroNf(string? numero) => NumeroNf = Limpar(numero);
    public void DefinirNumeroProcessoSei(string? numero) => NumeroProcessoSei = Limpar(numero);

    private static string? Limpar(string? texto)
    {
        var limpo = TextoNormalizado.LimparEspacos(texto);
        return limpo.Length == 0 ? null : limpo;
    }
}
