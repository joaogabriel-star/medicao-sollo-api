using MedicaoSollo.Api.Producao;
using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Copia;
using Shouldly;

namespace MedicaoSollo.Tests.Copia;

/// <summary>Partes puras da cópia de dados sem pg_dump (10/12): ordem de carga, cabeçalho do CSV, resumo e travas do destino.</summary>
public class CopiaDadosTests
{
    [Fact]
    public void Ordem_poe_as_maes_antes_das_filhas_e_desempata_em_ordem_alfabetica()
    {
        var ordem = CopiaDados.OrdemPorChaves(
            ["pendencia", "competencia", "contrato", "colaborador", "pendencia_interacao"],
            [
                ("pendencia_interacao", "pendencia"),
                ("pendencia", "competencia"),
                ("pendencia", "colaborador"),
                ("competencia", "contrato"),
                ("colaborador", "contrato"),
            ]);

        ordem.ShouldBe(new[] { "contrato", "colaborador", "competencia", "pendencia", "pendencia_interacao" });
    }

    [Fact]
    public void Autorreferencia_e_chave_para_tabela_de_fora_nao_atrapalham()
    {
        var ordem = CopiaDados.OrdemPorChaves(
            ["ajuste_manual", "linha_medicao"],
            [("ajuste_manual", "ajuste_manual"), ("ajuste_manual", "linha_medicao"), ("linha_medicao", "tabela_de_outro_schema")]);

        ordem.ShouldBe(new[] { "linha_medicao", "ajuste_manual" });
    }

    [Fact]
    public void Ciclo_de_chaves_e_recusado()
    {
        var erro = Should.Throw<InvalidOperationException>(() =>
            CopiaDados.OrdemPorChaves(["a", "b", "c"], [("a", "b"), ("b", "a")]));

        erro.Message.ShouldContain("Ciclo");
        erro.Message.ShouldContain("a, b");
    }

    [Fact]
    public void Cabecalho_do_csv_desfaz_as_aspas()
    {
        var arquivo = Path.GetTempFileName();
        try
        {
            File.WriteAllText(arquivo, "id,\"MigrationId\",\"com,virgula\",\"com\"\"aspas\"\n1,a,b,c\n");

            CopiaDados.ColunasDoCabecalho(arquivo).ShouldBe(new[] { "id", "MigrationId", "com,virgula", "com\"aspas" });
        }
        finally
        {
            File.Delete(arquivo);
        }
    }

    [Fact]
    public void Pasta_sem_resumo_ou_com_resumo_de_outro_formato_e_recusada()
    {
        var pasta = Directory.CreateTempSubdirectory("copia-dados-").FullName;
        try
        {
            Should.Throw<InvalidOperationException>(() => CopiaDados.LerResumo(pasta)).Message.ShouldContain("não é uma cópia completa");

            File.WriteAllText(Path.Combine(pasta, CopiaDados.ArquivoResumo),
                """{ "versao": 99, "exportadoEm": "2026-12-10T12:00:00Z", "ambiente": "producao", "ultimaMigration": "x", "tabelas": [] }""");
            Should.Throw<InvalidOperationException>(() => CopiaDados.LerResumo(pasta)).Message.ShouldContain("formato 99");
        }
        finally
        {
            Directory.Delete(pasta, recursive: true);
        }
    }

    private static readonly string[] Conhecidas = ["20261016185318_Inicial", "20261208133845_AdicionaMarcadorAmbiente", "20261209180000_AdicionaDatasLidasPaginaAnexa"];

    [Fact]
    public void Destino_novo_sem_marcador_e_sem_migration_mais_nova_e_aceito()
    {
        Should.NotThrow(() => ComandoCopiaDados.ExigirDestinoNovo(null, Conhecidas, [], Conhecidas[1]));
        Should.NotThrow(() => ComandoCopiaDados.ExigirDestinoNovo(null, Conhecidas, [Conhecidas[0], Conhecidas[1]], Conhecidas[1]));
    }

    [Fact]
    public void Destino_com_marcador_e_recusado_seja_qual_for()
    {
        Should.Throw<TravaAmbienteException>(() =>
            ComandoCopiaDados.ExigirDestinoNovo(AmbienteProducao.MarcadorProducao, Conhecidas, [], Conhecidas[1])).Message.ShouldContain("NOVO");
        Should.Throw<TravaAmbienteException>(() =>
            ComandoCopiaDados.ExigirDestinoNovo(AmbienteProducao.MarcadorDev, Conhecidas, [], Conhecidas[1]));
    }

    [Fact]
    public void Destino_mais_novo_que_a_copia_ou_versao_desconhecida_e_recusado()
    {
        Should.Throw<TravaAmbienteException>(() =>
            ComandoCopiaDados.ExigirDestinoNovo(null, Conhecidas, Conhecidas, Conhecidas[1])).Message.ShouldContain("mais novas");
        Should.Throw<TravaAmbienteException>(() =>
            ComandoCopiaDados.ExigirDestinoNovo(null, Conhecidas, [], "20991231000000_DoFuturo")).Message.ShouldContain("não conhece");
    }

    [Fact]
    public void Argumento_depois_do_comando()
    {
        ComandoCopiaDados.ArgumentoDepois(["--launch-profile", "Producao", "exportar-dados", @"C:\Piloto\backup"], ComandoCopiaDados.NomeExportar)
            .ShouldBe(@"C:\Piloto\backup");
        ComandoCopiaDados.ArgumentoDepois(["importar-dados"], ComandoCopiaDados.NomeImportar).ShouldBeNull();
    }
}
