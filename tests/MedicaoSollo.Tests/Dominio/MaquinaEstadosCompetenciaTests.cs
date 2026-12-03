using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Enums;
using A = MedicaoSollo.Domain.Competencias.AcaoCompetencia;
using P = MedicaoSollo.Domain.Enums.Perfil;
using S = MedicaoSollo.Domain.Enums.StatusCompetencia;

namespace MedicaoSollo.Tests.Dominio;

public sealed class MaquinaEstadosCompetenciaTests
{
    /// <summary>
    /// Especificação escrita à mão a partir do docs/02 (seções 3.4 e 6), de propósito
    /// independente da tabela interna da máquina. Se as duas divergirem, os testes falham.
    /// <c>SolloSoComParametro</c>: a Sollo está na lista, mas só vale com <c>solloOperaEnvio = true</c>
    /// (v0.7, revisão de 03/12: "operar o envio").
    /// </summary>
    private static readonly (S Origem, A Acao, S Destino, P[] Perfis, bool SolloSoComParametro)[] Especificacao =
    {
        (S.Rascunho, A.Processar, S.Rascunho, new[] { P.Sollo, P.Operador, P.Fiscal, P.Gestor }, true),
        (S.EmSaneamento, A.Processar, S.EmSaneamento, new[] { P.Sollo, P.Operador, P.Fiscal, P.Gestor }, true),
        (S.Respondida, A.Processar, S.Respondida, new[] { P.Sollo, P.Operador, P.Fiscal, P.Gestor }, true),
        (S.Rascunho, A.Enviar, S.Enviada, new[] { P.Sollo, P.Operador, P.Fiscal, P.Gestor }, true),
        (S.Enviada, A.IniciarConferencia, S.EmConferencia, new[] { P.Operador, P.Fiscal, P.Gestor }, false),
        (S.EmConferencia, A.EnviarSaneamento, S.EmSaneamento, new[] { P.Operador, P.Fiscal, P.Gestor }, false),
        (S.EmSaneamento, A.Responder, S.Respondida, new[] { P.Sollo }, false),
        (S.Respondida, A.ReabrirSaneamento, S.EmSaneamento, new[] { P.Operador, P.Fiscal, P.Gestor }, false),
        (S.EmConferencia, A.Fechar, S.Fechada, new[] { P.Gestor }, false),
        (S.Respondida, A.Fechar, S.Fechada, new[] { P.Gestor }, false),
        (S.Fechada, A.AutorizarNf, S.NfAutorizada, new[] { P.Gestor }, false),
        (S.NfAutorizada, A.RegistrarNotaFiscal, S.NfRecebida, new[] { P.Sollo }, false),
        (S.NfRecebida, A.EncaminharSei, S.EncaminhadaSei, new[] { P.Operador, P.Fiscal, P.Gestor }, false),
    };

    private static readonly bool[] ValoresDoParametro = [false, true];

    private static bool Especificada(S status, P perfil, A acao, bool solloOperaEnvio) =>
        Especificacao.Any(e => e.Origem == status && e.Acao == acao && e.Perfis.Contains(perfil)
            && (perfil != P.Sollo || !e.SolloSoComParametro || solloOperaEnvio));

    public static TheoryData<S, P, A, bool, S> TransicoesValidas()
    {
        var dados = new TheoryData<S, P, A, bool, S>();
        foreach (var parametro in ValoresDoParametro)
        {
            foreach (var e in Especificacao)
            {
                foreach (var perfil in e.Perfis.Where(p => Especificada(e.Origem, p, e.Acao, parametro)))
                {
                    dados.Add(e.Origem, perfil, e.Acao, parametro, e.Destino);
                }
            }
        }

        return dados;
    }

    public static TheoryData<S, P, A, bool> TransicoesInvalidas()
    {
        var dados = new TheoryData<S, P, A, bool>();
        foreach (var parametro in ValoresDoParametro)
        {
            foreach (var status in Enum.GetValues<S>())
            {
                foreach (var perfil in Enum.GetValues<P>())
                {
                    foreach (var acao in Enum.GetValues<A>())
                    {
                        if (!Especificada(status, perfil, acao, parametro))
                        {
                            dados.Add(status, perfil, acao, parametro);
                        }
                    }
                }
            }
        }

        return dados;
    }

    [Theory]
    [MemberData(nameof(TransicoesValidas))]
    public void Transicao_valida_leva_ao_status_esperado(S origem, P perfil, A acao, bool solloOperaEnvio, S destino)
    {
        MaquinaEstadosCompetencia.PodeExecutar(origem, perfil, acao, solloOperaEnvio).ShouldBeTrue();
        MaquinaEstadosCompetencia.ProximoStatus(origem, perfil, acao, solloOperaEnvio).ShouldBe(destino);
    }

    [Theory]
    [MemberData(nameof(TransicoesInvalidas))]
    public void Transicao_invalida_e_recusada(S origem, P perfil, A acao, bool solloOperaEnvio)
    {
        MaquinaEstadosCompetencia.PodeExecutar(origem, perfil, acao, solloOperaEnvio).ShouldBeFalse();

        var erro = Should.Throw<TransicaoInvalidaException>(() => MaquinaEstadosCompetencia.ProximoStatus(origem, perfil, acao, solloOperaEnvio));
        erro.Status.ShouldBe(origem);
        erro.Perfil.ShouldBe(perfil);
        erro.Acao.ShouldBe(acao);
    }

    [Fact]
    public void Especificacao_cobre_todas_as_combinacoes()
    {
        var total = Enum.GetValues<S>().Length * Enum.GetValues<P>().Length * Enum.GetValues<A>().Length * ValoresDoParametro.Length;
        (TransicoesValidas().Count() + TransicoesInvalidas().Count()).ShouldBe(total);
    }

    [Fact]
    public void O_parametro_so_muda_processar_e_enviar_da_sollo()
    {
        foreach (var status in Enum.GetValues<S>())
        {
            foreach (var perfil in Enum.GetValues<P>())
            {
                var desligado = MaquinaEstadosCompetencia.AcoesPermitidas(status, perfil, solloOperaEnvio: false);
                var ligado = MaquinaEstadosCompetencia.AcoesPermitidas(status, perfil, solloOperaEnvio: true);
                var diferenca = ligado.Except(desligado).ToArray();

                var esperada = (perfil, status) switch
                {
                    (P.Sollo, S.Rascunho) => new[] { A.Processar, A.Enviar },
                    (P.Sollo, S.EmSaneamento or S.Respondida) => new[] { A.Processar },
                    _ => Array.Empty<A>(),
                };
                diferenca.ShouldBe(esperada, $"{status}, {perfil}");
                desligado.Except(ligado).ShouldBeEmpty($"{status}, {perfil}");
            }
        }
    }

    [Theory]
    [InlineData(S.Rascunho, false, new string[0])]
    [InlineData(S.Rascunho, true, new[] { "processar", "enviar" })]
    [InlineData(S.EmSaneamento, false, new[] { "responder" })]
    [InlineData(S.EmSaneamento, true, new[] { "processar", "responder" })]
    [InlineData(S.Respondida, false, new string[0])]
    [InlineData(S.Respondida, true, new[] { "processar" })]
    public void Sollo_depende_do_parametro_para_processar_e_enviar(S status, bool solloOperaEnvio, string[] esperadas)
    {
        MaquinaEstadosCompetencia.CodigosAcoesPermitidas(status, P.Sollo, solloOperaEnvio).ToArray().ShouldBe(esperadas);
    }

    /// <summary>Com o parâmetro desligado (padrão). Os casos da Sollo que dependem dele estão no teste acima.</summary>
    [Theory]
    [InlineData(S.Rascunho, P.Operador, new[] { "processar", "enviar" })]
    [InlineData(S.Rascunho, P.Fiscal, new[] { "processar", "enviar" })]
    [InlineData(S.Rascunho, P.Gestor, new[] { "processar", "enviar" })]
    [InlineData(S.Rascunho, P.Leitura, new string[0])]
    [InlineData(S.Enviada, P.Sollo, new string[0])]
    [InlineData(S.Enviada, P.Operador, new[] { "iniciar-conferencia" })]
    [InlineData(S.Enviada, P.Fiscal, new[] { "iniciar-conferencia" })]
    [InlineData(S.Enviada, P.Gestor, new[] { "iniciar-conferencia" })]
    [InlineData(S.EmConferencia, P.Operador, new[] { "enviar-saneamento" })]
    [InlineData(S.EmConferencia, P.Fiscal, new[] { "enviar-saneamento" })]
    [InlineData(S.EmConferencia, P.Gestor, new[] { "enviar-saneamento", "fechar" })]
    [InlineData(S.EmConferencia, P.Sollo, new string[0])]
    [InlineData(S.EmSaneamento, P.Operador, new[] { "processar" })]
    [InlineData(S.EmSaneamento, P.Gestor, new[] { "processar" })]
    [InlineData(S.Respondida, P.Fiscal, new[] { "processar", "reabrir-saneamento" })]
    [InlineData(S.Respondida, P.Gestor, new[] { "processar", "reabrir-saneamento", "fechar" })]
    [InlineData(S.Fechada, P.Gestor, new[] { "autorizar-nf" })]
    [InlineData(S.Fechada, P.Fiscal, new string[0])]
    [InlineData(S.NfAutorizada, P.Sollo, new[] { "nota-fiscal" })]
    [InlineData(S.NfAutorizada, P.Gestor, new string[0])]
    [InlineData(S.NfRecebida, P.Operador, new[] { "encaminhar-sei" })]
    [InlineData(S.NfRecebida, P.Sollo, new string[0])]
    [InlineData(S.EncaminhadaSei, P.Gestor, new string[0])]
    public void Acoes_permitidas_por_status_e_perfil(S status, P perfil, string[] esperadas)
    {
        MaquinaEstadosCompetencia.CodigosAcoesPermitidas(status, perfil, solloOperaEnvio: false).ToArray().ShouldBe(esperadas);
    }

    [Fact]
    public void Leitura_nao_tem_acao_em_nenhum_status()
    {
        foreach (var parametro in ValoresDoParametro)
        {
            foreach (var status in Enum.GetValues<S>())
            {
                MaquinaEstadosCompetencia.AcoesPermitidas(status, P.Leitura, parametro).ShouldBeEmpty($"status {status}");
            }
        }
    }

    [Fact]
    public void Acoes_permitidas_sao_exatamente_as_executaveis()
    {
        foreach (var parametro in ValoresDoParametro)
        {
            foreach (var status in Enum.GetValues<S>())
            {
                foreach (var perfil in Enum.GetValues<P>())
                {
                    var permitidas = MaquinaEstadosCompetencia.AcoesPermitidas(status, perfil, parametro).ToList();
                    var executaveis = Enum.GetValues<A>().Where(a => MaquinaEstadosCompetencia.PodeExecutar(status, perfil, a, parametro)).ToList();
                    permitidas.ShouldBe(executaveis, ignoreOrder: true);
                }
            }
        }
    }

    [Theory]
    [InlineData(A.Processar, "processar")]
    [InlineData(A.Enviar, "enviar")]
    [InlineData(A.IniciarConferencia, "iniciar-conferencia")]
    [InlineData(A.EnviarSaneamento, "enviar-saneamento")]
    [InlineData(A.Responder, "responder")]
    [InlineData(A.ReabrirSaneamento, "reabrir-saneamento")]
    [InlineData(A.Fechar, "fechar")]
    [InlineData(A.AutorizarNf, "autorizar-nf")]
    [InlineData(A.RegistrarNotaFiscal, "nota-fiscal")]
    [InlineData(A.EncaminharSei, "encaminhar-sei")]
    public void Codigo_da_acao_e_o_segmento_da_rota(A acao, string codigo)
    {
        acao.ParaCodigo().ShouldBe(codigo);
    }

    [Fact]
    public void Existe_transicao_ignora_o_perfil()
    {
        MaquinaEstadosCompetencia.ExisteTransicao(S.Rascunho, A.Enviar).ShouldBeTrue();
        MaquinaEstadosCompetencia.ExisteTransicao(S.Enviada, A.Enviar).ShouldBeFalse();
    }
}
