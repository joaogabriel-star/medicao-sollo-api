using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Seed;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>Parâmetros da etapa 3a (docs/02 ParametrosDto, 07/12) e o IMR do modelo oficial (D29, C06).</summary>
public sealed class ParametrosContratoTests
{
    private static ParametrosContrato Padrao() => DadosSeed.ParametrosPadrao([Guid.NewGuid()]);

    [Fact]
    public void Padrao_do_seed_e_valido()
    {
        Padrao().Validar().ShouldBeEmpty();
    }

    [Fact]
    public void Json_antigo_sem_os_campos_novos_e_lido_com_os_padroes_das_decisoes_em_aberto()
    {
        // Mesmas opções da coluna jsonb (JsonbExtensions): Web + enums como texto.
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opcoes.Converters.Add(new JsonStringEnumConverter());

        var p = JsonSerializer.Deserialize<ParametrosContrato>("""{"divisorHoraDia":8.8,"vigenciaGlosaDispensa":"2026-09"}""", opcoes)!;

        p.DescontoVaFalta.ShouldBeTrue();                 // Q27.1
        p.MeioPeriodoSemBatidaEhAusencia.ShouldBeTrue();  // Q27.2
        p.DiasLicencaRegistro.ShouldBe(10);               // Q27.3
        p.ImrSobreFaturaPosGlosa.ShouldBeTrue();          // Q18-bis
        p.FeriasIsentasGeramGlosa.ShouldBeFalse();        // Q28
        p.FeriadosExtras.ShouldBeEmpty();
        p.ToleranciaValoresReais.ShouldBe(0.05m);
        p.LimiteJornadaContinuaMinutos.ShouldBe(360);     // v0.8, R12
        p.ToleranciaJornadaContinuaMinutos.ShouldBe(10);  // Q34: gravados sem o campo ficam com 10
    }

    [Theory]
    [InlineData(360, -1)]
    [InlineData(1440, 1)]
    [InlineData(1400, 41)]
    public void Tolerancia_de_jornada_negativa_ou_passando_de_1440_com_o_limite_e_recusada(int limite, int tolerancia)
    {
        var p = Padrao();
        p.LimiteJornadaContinuaMinutos = limite;
        p.ToleranciaJornadaContinuaMinutos = tolerancia;

        p.Validar().Select(e => e.Campo).ShouldContain("toleranciaJornadaContinuaMinutos");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(60)]
    public void Tolerancia_de_jornada_valida(int tolerancia)
    {
        var p = Padrao();
        p.ToleranciaJornadaContinuaMinutos = tolerancia;

        p.Validar().Select(e => e.Campo).ShouldNotContain("toleranciaJornadaContinuaMinutos");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-30)]
    [InlineData(1441)]
    public void Limite_de_jornada_continua_fora_de_1_a_1440_e_recusado(int minutos)
    {
        var p = Padrao();
        p.LimiteJornadaContinuaMinutos = minutos;

        p.Validar().Select(e => e.Campo).ShouldContain("limiteJornadaContinuaMinutos");
    }

    [Fact]
    public void Seed_traz_o_limite_de_6_horas()
    {
        Padrao().LimiteJornadaContinuaMinutos.ShouldBe(360);
        Padrao().ToleranciaJornadaContinuaMinutos.ShouldBe(10);
    }

    [Fact]
    public void Feriados_extras_sao_gravados_como_AAAA_MM_DD()
    {
        var p = Padrao();
        p.FeriadosExtras = [new DateOnly(2026, 11, 20)];

        JsonSerializer.Serialize(p, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            .ShouldContain("\"feriadosExtras\":[\"2026-11-20\"]");
    }

    [Theory]
    [InlineData(0, 0.05, "diasLicencaRegistro")]
    [InlineData(10, -0.01, "toleranciaValoresReais")]
    public void Valores_fora_do_limite_sao_recusados(int diasLicenca, double tolerancia, string campo)
    {
        var p = Padrao();
        p.DiasLicencaRegistro = diasLicenca;
        p.ToleranciaValoresReais = (decimal)tolerancia;

        p.Validar().Select(e => e.Campo).ShouldContain(campo);
    }

    [Fact]
    public void Feriados_extras_repetidos_ou_nulos_sao_recusados()
    {
        var p = Padrao();
        p.FeriadosExtras = [new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 20)];
        p.Validar().Select(e => e.Campo).ShouldContain("feriadosExtras");

        p.FeriadosExtras = null!;
        p.Validar().Select(e => e.Campo).ShouldContain("feriadosExtras");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(15, 0)]   // outubro/2026: 15 pontos, tolerância (D29)
    [InlineData(25, 0)]
    [InlineData(26, 1)]
    [InlineData(66, 8)]   // D11
    [InlineData(74, 8)]
    [InlineData(90, 10)]
    [InlineData(100, 12)]
    [InlineData(101, 15)]
    [InlineData(500, 15)]
    public void Desconto_do_imr_segue_as_faixas_do_c06(int pontos, int percentual)
    {
        Padrao().DescontoImrPercentual(pontos).ShouldBe(percentual);
    }

    [Fact]
    public void Pontos_do_imr_cobrem_os_12_indicadores_do_modelo_oficial()
    {
        var pontos = Padrao().ImrPontos;

        pontos.Keys.Order().ShouldBe(Enum.GetValues<IndicadorImr>());
        pontos.Values.ShouldAllBe(v => v == 2 || v == 5 || v == 12);
    }

    [Fact]
    public void Imr_antigo_e_trocado_pelo_modelo_oficial_e_o_resto_fica_como_estava()
    {
        var antigo = Padrao();
        antigo.ImrPontos = new() { [IndicadorImr.Cobertura] = 6, [IndicadorImr.Cracha] = 3 };
        antigo.ImrFaixas = antigo.ImrFaixas.Take(6).ToList();
        antigo.ImrFaixas.Add(new FaixaImr { De = 75, Ate = null, DescontoPercentual = 10m });
        antigo.RestringirValoresSollo = true;
        antigo.DivisorHoraDia = 9m;

        var novo = DadosSeed.ComImrDoModeloOficial(antigo).ShouldNotBeNull();

        novo.ImrPontos.Count.ShouldBe(12);
        novo.ImrPontos[IndicadorImr.Cobertura].ShouldBe(5);
        novo.ImrFaixas.Count.ShouldBe(9);
        novo.RestringirValoresSollo.ShouldBeTrue();
        novo.DivisorHoraDia.ShouldBe(9m);
        novo.Validar().ShouldBeEmpty();
        antigo.ImrPontos.Count.ShouldBe(2); // o original não é alterado
    }

    [Fact]
    public void Imr_ja_no_modelo_oficial_nao_e_tocado_mesmo_editado()
    {
        var editado = Padrao();
        editado.ImrPontos[IndicadorImr.Cracha] = 3;

        DadosSeed.ComImrDoModeloOficial(editado).ShouldBeNull();
    }
}
