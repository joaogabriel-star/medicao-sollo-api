using System.Reflection;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore.Migrations;

namespace MedicaoSollo.Tests.Ambientes;

/// <summary>
/// Incidente de 15/12 (M4): a migration <c>20261215161612_AdicionaMedicaoGerada</c>, já aplicada em produção, foi
/// removida e gerada de novo como <c>20261215164953</c>, que recriaria as mesmas tabelas. O <c>migrations remove</c> só
/// confere o banco de DEV, então nada barrou. Esta lista só cresce: uma migration aplicada em produção entra aqui no mesmo
/// commit do seed de produção e nunca mais sai, nem muda de nome.
/// </summary>
public sealed class MigrationsPublicadasTests
{
    /// <summary>As migrations do <c>__EFMigrationsHistory</c> de produção, em ordem. Só acrescente no fim.</summary>
    public static readonly IReadOnlyList<string> Publicadas =
    [
        "20261016185318_Inicial",
        "20261202113113_AdicionaRestringirValoresSollo",
        "20261203153731_AdicionaSolloOperaEnvio",
        "20261204120205_AdicionaVinculosPlanilhaEPaginasAnexas",
        "20261204134822_AdicionaProcessamento",
        "20261204140324_AdmissaoOpcional",
        "20261207164250_AdicionaConferenciaEtapa3a",
        "20261208104032_AdicionaOcorrenciasPossiveisImr",
        "20261208133845_AdicionaMarcadorAmbiente",
        "20261208170000_AdicionaNaturezaEvidenciasPendencia",
        "20261209120000_AdicionaDatasPaginaAnexa",
        "20261209150000_AdicionaAusenciaDia",
        "20261209180000_AdicionaDatasLidasPaginaAnexa",
        "20261210212514_AdicionaDeveTrocarSenhaUsuario",
        "20261211121008_AdicionaRegistroAusencia",
        "20261214121813_AdicionaValoresContratoCargo",
        "20261214145314_AdicionaSubstitutoExternoRegistroAusencia",
        "20261214155853_AdicionaPontoCoberturaArquivo",
        "20261214181233_AdicionaPontoExcel",
        "20261214183810_AdicionaSituacaoETraducoesPonto",
        "20261214195803_AdicionaTerceiroParEBatidaEditada",
        "20261215124221_AdicionaConferenciaPonto",
        "20261215161612_AdicionaMedicaoGerada",
        "20261216130648_AdicionaBlocoFinal",
        "20261216192315_AdicionaAjustesV2",
    ];

    private static List<string> NoCodigo() =>
        typeof(MedicaoSolloDbContext).Assembly.GetTypes()
            .Select(t => t.GetCustomAttribute<MigrationAttribute>()?.Id)
            .OfType<string>()
            .Order(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public void Toda_migration_publicada_continua_no_codigo_com_o_mesmo_nome()
    {
        var faltando = Publicadas.Except(NoCodigo()).ToList();

        faltando.ShouldBeEmpty(
            "Migration já aplicada em produção sumiu ou mudou de nome. Restaure os arquivos dela (git restore --source) "
            + "e crie uma migration NOVA para a mudança.");
    }

    [Fact]
    public void Migration_nova_vem_depois_da_ultima_publicada()
    {
        var ultima = Publicadas[^1];
        var antigasNaoPublicadas = NoCodigo().Except(Publicadas).Where(id => string.CompareOrdinal(id, ultima) <= 0).ToList();

        antigasNaoPublicadas.ShouldBeEmpty("Migration fora da lista de publicadas com data anterior à última publicada.");
    }

    [Fact]
    public void A_lista_esta_em_ordem_e_sem_repeticao()
    {
        Publicadas.ShouldBe(Publicadas.Distinct().Order(StringComparer.Ordinal).ToList());
    }
}
