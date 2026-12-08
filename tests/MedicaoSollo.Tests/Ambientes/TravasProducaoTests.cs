using MedicaoSollo.Infrastructure.Ambientes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Memory;

namespace MedicaoSollo.Tests.Ambientes;

/// <summary>D31: CORS, chaves próprias, caminhos fora do Git e do OneDrive e a ordem do cofre do seed. Sem banco.</summary>
public sealed class TravasProducaoTests : IDisposable
{
    /// <summary>Pasta temporária desta classe, apagada no fim. Os "repositórios" e "OneDrive" são simulados dentro dela.</summary>
    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "medicao-sollo-travas", Guid.NewGuid().ToString("N"));

    public TravasProducaoTests() => Directory.CreateDirectory(_raiz);

    public void Dispose()
    {
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    private static IConfiguration Config(params (string Chave, string Valor)[] valores) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Chave, v.Valor)))
            .Build();

    // ---- CORS ----

    [Fact]
    public void Cors_fora_de_producao_usa_o_Vite_local_por_padrao()
    {
        TravasProducao.OrigensCors(Config(), producao: false).ShouldBe(new[] { "http://localhost:5173" });
        TravasProducao.OrigensCors(Config(("Cors:Origins", "http://localhost:3000")), producao: false).ShouldBe(new[] { "http://localhost:3000" });
    }

    [Fact]
    public void Cors_em_producao_e_obrigatorio()
    {
        Should.Throw<TravaAmbienteException>(() => TravasProducao.OrigensCors(Config(), producao: true))
            .Message.ShouldContain("Cors__Origins");
    }

    [Fact]
    public void Cors_em_producao_aceita_origens_https_da_variavel()
    {
        TravasProducao.OrigensCors(Config(("Cors:Origins", "https://medicao.vercel.app, https://outra.exemplo.gov.br:8443")), producao: true)
            .ShouldBe(new[] { "https://medicao.vercel.app", "https://outra.exemplo.gov.br:8443" });
    }

    [Theory]
    [InlineData("*")]
    [InlineData("http://medicao.vercel.app")]
    [InlineData("https://medicao.vercel.app/")]
    [InlineData("https://medicao.vercel.app/login")]
    [InlineData("https://*.vercel.app")]
    [InlineData("medicao.vercel.app")]
    [InlineData("https://medicao.vercel.app,*")]
    public void Cors_em_producao_recusa_curinga_http_e_caminho(string origens)
    {
        Should.Throw<TravaAmbienteException>(() => TravasProducao.OrigensCors(Config(("Cors:Origins", origens)), producao: true))
            .Message.ShouldContain("só origens https");
    }

    // ---- Chaves próprias ----

    [Fact]
    public void Chaves_de_producao_sao_obrigatorias_e_diferentes()
    {
        Should.NotThrow(() => TravasProducao.ExigirChavesProprias("chave-jwt-ficticia", "chave-url-ficticia"));
        Should.Throw<TravaAmbienteException>(() => TravasProducao.ExigirChavesProprias(null, "chave-url-ficticia"));
        Should.Throw<TravaAmbienteException>(() => TravasProducao.ExigirChavesProprias("chave-jwt-ficticia", " "));
        Should.Throw<TravaAmbienteException>(() => TravasProducao.ExigirChavesProprias("mesma-chave", "mesma-chave"))
            .Message.ShouldContain("diferentes");
    }

    // ---- Caminhos (pasta dos arquivos e arquivo de usuários) ----

    [Fact]
    public void Caminho_fora_de_repositorio_e_de_OneDrive_passa()
    {
        Should.NotThrow(() => TravasProducao.ExigirCaminhoSeguro(Path.Combine(_raiz, "arquivos"), [], "Armazenamento__Pasta"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Caminho_vazio_e_recusado(string? caminho)
    {
        Should.Throw<TravaAmbienteException>(() => TravasProducao.ExigirCaminhoSeguro(caminho, [], "Armazenamento__Pasta"))
            .Message.ShouldContain("obrigatório");
    }

    [Fact]
    public void Caminho_relativo_e_recusado()
    {
        Should.Throw<TravaAmbienteException>(() => TravasProducao.ExigirCaminhoSeguro(Path.Combine("dados", "arquivos"), [], "Armazenamento__Pasta"))
            .Message.ShouldContain("caminho completo");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Caminho_dentro_de_repositorio_git_e_recusado_mesmo_antes_de_existir(bool gitComoArquivo)
    {
        var repositorio = Path.Combine(_raiz, "repo");
        Directory.CreateDirectory(repositorio);
        if (gitComoArquivo)
        {
            File.WriteAllText(Path.Combine(repositorio, ".git"), "gitdir: ../outro"); // worktree: .git é arquivo
        }
        else
        {
            Directory.CreateDirectory(Path.Combine(repositorio, ".git"));
        }

        Should.Throw<TravaAmbienteException>(
                () => TravasProducao.ExigirCaminhoSeguro(Path.Combine(repositorio, "dados-locais", "usuarios-producao.json"), [], "Producao:ArquivoUsuarios"))
            .Message.ShouldContain("repositório git");
    }

    [Fact]
    public void Caminho_dentro_do_OneDrive_da_maquina_e_recusado()
    {
        var oneDrive = Path.Combine(_raiz, "Nuvem");

        Should.Throw<TravaAmbienteException>(() => TravasProducao.ExigirCaminhoSeguro(Path.Combine(oneDrive, "usuarios.json"), [oneDrive], "x"))
            .Message.ShouldContain("OneDrive");
        Should.Throw<TravaAmbienteException>(() => TravasProducao.ExigirCaminhoSeguro(oneDrive + Path.DirectorySeparatorChar, [oneDrive], "x"));
        Should.NotThrow(() => TravasProducao.ExigirCaminhoSeguro(Path.Combine(_raiz, "NuvemLocal", "usuarios.json"), [oneDrive], "x"));
    }

    [Fact]
    public void Caminho_com_OneDrive_no_nome_da_pasta_e_recusado_mesmo_sem_a_variavel()
    {
        Should.Throw<TravaAmbienteException>(
            () => TravasProducao.ExigirCaminhoSeguro(Path.Combine(_raiz, "OneDrive - Orgao", "usuarios.json"), [], "x"));
    }

    // ---- Cofre do seed de produção ----

    [Fact]
    public void Cofre_do_seed_entra_antes_das_variaveis_de_ambiente_e_da_linha_de_comando()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Chave"] = "appsettings" })
            .AddEnvironmentVariables("ASPNETCORE_")
            .AddEnvironmentVariables()
            .AddCommandLine(["--Chave=linha"]);
        var segredos = new MemoryConfigurationSource
        {
            InitialData = new Dictionary<string, string?> { ["Chave"] = "segredo", ["SoNoSegredo"] = "segredo" },
        };

        AmbienteProducao.InserirAntesDasVariaveisDeAmbiente(config, segredos);

        config.Sources.IndexOf(segredos).ShouldBe(2); // depois do prefixado ASPNETCORE_, antes do sem prefixo
        var raiz = config.Build();
        raiz["Chave"].ShouldBe("linha");
        raiz["SoNoSegredo"].ShouldBe("segredo");
    }

    [Fact]
    public void Sem_variaveis_de_ambiente_o_cofre_vai_para_o_fim()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Chave"] = "appsettings" });
        var segredos = new MemoryConfigurationSource { InitialData = new Dictionary<string, string?> { ["Chave"] = "segredo" } };

        AmbienteProducao.InserirAntesDasVariaveisDeAmbiente(config, segredos);

        config.Build()["Chave"].ShouldBe("segredo");
    }
}
