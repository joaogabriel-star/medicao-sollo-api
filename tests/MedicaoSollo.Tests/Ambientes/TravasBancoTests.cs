using MedicaoSollo.Infrastructure.Ambientes;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace MedicaoSollo.Tests.Ambientes;

/// <summary>D31, trava de banco: qual connection string cada perfil lê e a recusa do projeto errado. Tudo fictício, sem banco.</summary>
public sealed class TravasBancoTests
{
    private const string RefProducao = "producaoaaaaaaaaaaaa";
    private const string RefDev = "devbbbbbbbbbbbbbbbbb";

    private const string Neon =
        "Host=ep-exemplo-123.sa-east-1.aws.neon.tech;Port=5432;Database=medicao;Username=neondb_owner;Password=[SENHA];SSL Mode=Require";

    private static string Pooler(string refProjeto) =>
        $"Host=aws-0-sa-east-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.{refProjeto};Password=[SENHA];SSL Mode=Require";

    private static string Direta(string refProjeto) =>
        $"Host=db.{refProjeto}.supabase.co;Port=5432;Database=postgres;Username=postgres;Password=[SENHA];SSL Mode=Require";

    private static IConfiguration Config(
        string? padrao = null, string? producao = null, string? refDev = RefDev, string? refProducao = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = padrao,
            ["ConnectionStrings:Producao"] = producao,
            [AmbienteProducao.ChaveRefDev] = refDev,
            [AmbienteProducao.ChaveRefProducao] = refProducao,
        }).Build();

    // ---- Producao lê só ConnectionStrings:Producao ----

    [Fact]
    public void Producao_le_a_connection_string_Producao_e_nao_a_Default()
    {
        TravasBanco.ConnectionString(Config(padrao: Pooler(RefDev), producao: Pooler(RefProducao)), producao: true)
            .ShouldBe(Pooler(RefProducao));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Producao_sem_a_connection_string_Producao_recusa_mesmo_com_a_Default_configurada(string? semProducao)
    {
        Should.Throw<TravaAmbienteException>(
                () => TravasBanco.ConnectionString(Config(padrao: Pooler(RefDev), producao: semProducao), producao: true))
            .Message.ShouldContain("nunca a Default");
    }

    [Fact]
    public void Fora_de_producao_le_a_Default()
    {
        TravasBanco.ConnectionString(Config(padrao: Pooler(RefDev), producao: Pooler(RefProducao)), producao: false)
            .ShouldBe(Pooler(RefDev));
    }

    [Fact]
    public void Fora_de_producao_sem_Default_continua_com_a_mensagem_de_sempre()
    {
        Should.Throw<InvalidOperationException>(() => TravasBanco.ConnectionString(Config(), producao: false))
            .Message.ShouldContain("Connection string 'Default' não configurada");
    }

    // ---- Producao recusa o ref de dev e o Neon ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Producao_aceita_outro_projeto_Supabase_no_pooler_e_na_conexao_direta(bool pooler)
    {
        Should.NotThrow(() => TravasBanco.ExigirBancoDeProducao(pooler ? Pooler(RefProducao) : Direta(RefProducao), RefDev, null));
    }

    [Fact]
    public void Producao_exige_o_ref_de_dev_configurado()
    {
        Should.Throw<TravaAmbienteException>(() => TravasBanco.ExigirBancoDeProducao(Pooler(RefProducao), null, null))
            .Message.ShouldContain("Supabase__RefDev");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Producao_recusa_o_projeto_de_dev(bool pooler)
    {
        Should.Throw<TravaAmbienteException>(
                () => TravasBanco.ExigirBancoDeProducao(pooler ? Pooler(RefDev) : Direta(RefDev.ToUpperInvariant()), RefDev, null))
            .Message.ShouldContain("DESENVOLVIMENTO");
    }

    [Fact]
    public void Producao_recusa_o_Neon()
    {
        Should.Throw<TravaAmbienteException>(() => TravasBanco.ExigirBancoDeProducao(Neon, RefDev, null))
            .Message.ShouldContain("Neon");
    }

    [Fact]
    public void Producao_com_ref_de_producao_informado_recusa_outro_projeto()
    {
        Should.NotThrow(() => TravasBanco.ExigirBancoDeProducao(Pooler(RefProducao), RefDev, RefProducao));
        Should.Throw<TravaAmbienteException>(() => TravasBanco.ExigirBancoDeProducao(Pooler("outrocccccccccccccc"), RefDev, RefProducao))
            .Message.ShouldContain("não é do projeto informado");
    }

    [Fact]
    public void Producao_recusa_URL_postgresql_sem_mostrar_a_senha()
    {
        var erro = Should.Throw<TravaAmbienteException>(() => TravasBanco.ExigirBancoDeProducao(
            $"postgresql://postgres.{RefProducao}:SenhaQueNaoPodeAparecer@aws-0-sa-east-1.pooler.supabase.com:5432/postgres", RefDev, null));

        erro.Message.ShouldContain("não é uma connection string válida");
        erro.Message.ShouldNotContain("SenhaQueNaoPodeAparecer");
    }

    // ---- Fora de Producao, o projeto de produção é recusado quando o ref é conhecido ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fora_de_producao_recusa_a_Default_no_projeto_de_producao(bool pooler)
    {
        var conexao = pooler ? Pooler(RefProducao) : Direta(RefProducao);

        Should.Throw<TravaAmbienteException>(
                () => TravasBanco.ConnectionString(Config(padrao: conexao, refProducao: RefProducao), producao: false))
            .Message.ShouldContain("projeto de PRODUÇÃO");
    }

    [Fact]
    public void Testes_recusam_TESTS_DB_no_projeto_de_producao()
    {
        Should.Throw<TravaAmbienteException>(() => TravasBanco.RecusarBancoDeProducao(Direta(RefProducao), RefProducao, "TESTS_DB"))
            .Message.ShouldStartWith("TESTS_DB aponta para o projeto de PRODUÇÃO");
        Should.NotThrow(() => TravasBanco.RecusarBancoDeProducao(Neon, RefProducao, "TESTS_DB"));
        Should.NotThrow(() => TravasBanco.RecusarBancoDeProducao(Direta(RefProducao), null, "TESTS_DB"));
    }

    // ---- Leitura do ref ----

    [Theory]
    [InlineData("aws-0-sa-east-1.pooler.supabase.com", "postgres.AbcDef", "abcdef")]
    [InlineData("db.abcdef.supabase.co", "postgres", "abcdef")]
    [InlineData("aws-0-sa-east-1.pooler.supabase.com", "postgres", null)]
    [InlineData("ep-exemplo.neon.tech", "postgres.abcdef", null)]
    [InlineData("localhost", "postgres", null)]
    public void RefSupabase_le_o_usuario_do_pooler_ou_o_servidor_da_conexao_direta(string host, string usuario, string? esperado)
    {
        TravasBanco.RefSupabase(new NpgsqlConnectionStringBuilder { Host = host, Username = usuario }).ShouldBe(esperado);
    }
}
