using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>docs/02 v0.7 (revisão de 03/12), seção 6: quem opera o envio e quem vê vínculos e páginas anexas.</summary>
public sealed class OperacaoEnvioTests
{
    [Theory]
    [InlineData(Perfil.Sollo, false, false)]
    [InlineData(Perfil.Sollo, true, true)]
    [InlineData(Perfil.Operador, false, true)]
    [InlineData(Perfil.Operador, true, true)]
    [InlineData(Perfil.Fiscal, false, true)]
    [InlineData(Perfil.Fiscal, true, true)]
    [InlineData(Perfil.Gestor, false, true)]
    [InlineData(Perfil.Gestor, true, true)]
    [InlineData(Perfil.Leitura, false, false)]
    [InlineData(Perfil.Leitura, true, false)]
    public void Operar_o_envio(Perfil perfil, bool solloOperaEnvio, bool esperado)
    {
        OperacaoEnvio.Permitida(perfil, solloOperaEnvio).ShouldBe(esperado);
    }

    [Theory]
    [InlineData(Perfil.Sollo, false, false)]
    [InlineData(Perfil.Sollo, true, true)]
    [InlineData(Perfil.Operador, false, true)]
    [InlineData(Perfil.Fiscal, false, true)]
    [InlineData(Perfil.Gestor, false, true)]
    [InlineData(Perfil.Leitura, false, true)]
    [InlineData(Perfil.Leitura, true, true)]
    public void Ver_vinculos_e_paginas_anexas(Perfil perfil, bool solloOperaEnvio, bool esperado)
    {
        OperacaoEnvio.PodeVerVinculosEPaginas(perfil, solloOperaEnvio).ShouldBe(esperado);
    }

    [Theory]
    [InlineData(Perfil.Sollo, false, new string[0])]
    [InlineData(Perfil.Sollo, true, new[] { "criar-competencia" })]
    [InlineData(Perfil.Operador, false, new[] { "criar-competencia" })]
    [InlineData(Perfil.Gestor, false, new[] { "criar-competencia" })]
    [InlineData(Perfil.Leitura, true, new string[0])]
    public void Acoes_do_contrato(Perfil perfil, bool solloOperaEnvio, string[] esperadas)
    {
        AcaoContratoExtensions.AcoesPermitidas(perfil, solloOperaEnvio).Select(a => a.ParaCodigo()).ToArray().ShouldBe(esperadas);
    }
}
