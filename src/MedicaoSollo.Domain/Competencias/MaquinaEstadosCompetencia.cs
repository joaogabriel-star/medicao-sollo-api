using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using A = MedicaoSollo.Domain.Competencias.AcaoCompetencia;
using P = MedicaoSollo.Domain.Enums.Perfil;
using S = MedicaoSollo.Domain.Enums.StatusCompetencia;

namespace MedicaoSollo.Domain.Competencias;

/// <summary>
/// Máquina de estados da competência (docs/01 seção 4; docs/02 seções 3.4 e 6).
/// Lógica pura: depende do status, do perfil e do parâmetro <c>solloOperaEnvio</c> do contrato
/// (as regras marcadas com <c>Envio</c> seguem <see cref="OperacaoEnvio.Permitida"/>).
/// <para>
/// As pré-condições que dependem de dados (ex.: "enviar exige planilha e ponto processados",
/// "fechar bloqueia com pendência aberta") ficam para a etapa 4, como guardas adicionais.
/// </para>
/// </summary>
public static class MaquinaEstadosCompetencia
{
    /// <param name="Envio">
    /// Ação de "operar o envio" (v0.7, revisão de 03/12): além de estar em <paramref name="Perfis"/>,
    /// a Sollo precisa de <c>solloOperaEnvio = true</c> no contrato.
    /// </param>
    private sealed record Regra(A Acao, S Origem, S? Destino, P[] Perfis, bool Envio = false);

    private static readonly P[] Sollo = [P.Sollo];
    private static readonly P[] Coseg = [P.Operador, P.Fiscal, P.Gestor];
    private static readonly P[] SolloECoseg = [P.Sollo, P.Operador, P.Fiscal, P.Gestor];
    private static readonly P[] Gestor = [P.Gestor];

    // A ordem desta tabela define a ordem de "acoesPermitidas".
    // Destino nulo = a ação não muda o status (caso de "processar").
    private static readonly Regra[] Regras =
    [
        // Processar (em qualquer status) e enviar são "operar o envio" (docs/02 v0.7, revisão de 03/12, seção 6):
        // O F G sempre; S só com solloOperaEnvio (Fase 3 em diante).
        new(A.Processar, S.Rascunho, null, SolloECoseg, Envio: true),
        new(A.Processar, S.EmSaneamento, null, SolloECoseg, Envio: true),
        new(A.Processar, S.Respondida, null, SolloECoseg, Envio: true),

        new(A.Enviar, S.Rascunho, S.Enviada, SolloECoseg, Envio: true),
        new(A.IniciarConferencia, S.Enviada, S.EmConferencia, Coseg),
        new(A.EnviarSaneamento, S.EmConferencia, S.EmSaneamento, Coseg),
        new(A.Responder, S.EmSaneamento, S.Respondida, Sollo),
        new(A.ReabrirSaneamento, S.Respondida, S.EmSaneamento, Coseg),
        new(A.Fechar, S.EmConferencia, S.Fechada, Gestor),
        new(A.Fechar, S.Respondida, S.Fechada, Gestor),
        new(A.AutorizarNf, S.Fechada, S.NfAutorizada, Gestor),
        new(A.RegistrarNotaFiscal, S.NfAutorizada, S.NfRecebida, Sollo),
        new(A.EncaminharSei, S.NfRecebida, S.EncaminhadaSei, Coseg),
    ];

    /// <summary>Ações que o perfil pode executar com a competência neste status.</summary>
    /// <param name="solloOperaEnvio">Parâmetro do contrato (padrão <c>false</c>, Fase 1).</param>
    public static IReadOnlyList<AcaoCompetencia> AcoesPermitidas(StatusCompetencia status, Perfil perfil, bool solloOperaEnvio) =>
        Regras
            .Where(r => r.Origem == status && Permite(r, perfil, solloOperaEnvio))
            .Select(r => r.Acao)
            .Distinct()
            .ToList();

    /// <summary>Mesmo que <see cref="AcoesPermitidas"/>, já nos códigos do contrato (ex.: "iniciar-conferencia").</summary>
    public static IReadOnlyList<string> CodigosAcoesPermitidas(StatusCompetencia status, Perfil perfil, bool solloOperaEnvio) =>
        AcoesPermitidas(status, perfil, solloOperaEnvio).Select(a => a.ParaCodigo()).ToList();

    public static bool PodeExecutar(StatusCompetencia status, Perfil perfil, AcaoCompetencia acao, bool solloOperaEnvio) =>
        EncontrarRegra(status, perfil, acao, solloOperaEnvio) is not null;

    /// <summary>
    /// Verdadeiro se a ação existe a partir deste status para ALGUM perfil.
    /// Serve para a API distinguir 403 (perfil errado) de 409 (status errado).
    /// </summary>
    public static bool ExisteTransicao(StatusCompetencia status, AcaoCompetencia acao) =>
        Regras.Any(r => r.Origem == status && r.Acao == acao);

    /// <summary>Status resultante da ação. Lança <see cref="TransicaoInvalidaException"/> se não for permitida.</summary>
    public static StatusCompetencia ProximoStatus(StatusCompetencia status, Perfil perfil, AcaoCompetencia acao, bool solloOperaEnvio)
    {
        var regra = EncontrarRegra(status, perfil, acao, solloOperaEnvio)
            ?? throw new TransicaoInvalidaException(status, perfil, acao);
        return regra.Destino ?? status;
    }

    private static Regra? EncontrarRegra(StatusCompetencia status, Perfil perfil, AcaoCompetencia acao, bool solloOperaEnvio) =>
        Regras.FirstOrDefault(r => r.Origem == status && r.Acao == acao && Permite(r, perfil, solloOperaEnvio));

    private static bool Permite(Regra regra, Perfil perfil, bool solloOperaEnvio) =>
        regra.Perfis.Contains(perfil) && (!regra.Envio || OperacaoEnvio.Permitida(perfil, solloOperaEnvio));
}
