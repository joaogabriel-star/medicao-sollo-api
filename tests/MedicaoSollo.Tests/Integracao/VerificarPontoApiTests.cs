using System.Net;
using System.Net.Http.Json;
using MedicaoSollo.Api.ComandosLocais;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Tests.Importacao.PontoExcel;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// 4-D bis, passo 3: o comando local <c>verificar-ponto</c> contra o banco de testes. Só lê (nenhuma linha nova em
/// nenhuma tabela do ponto nem no log) e a saída só tem contagens. Mês 2078-02 (o comando não grava; o mês só nomeia);
/// CPF <c>CpfFicticio.Gerar("820060001")</c>.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class VerificarPontoApiTests(ApiFixture fixture) : IDisposable
{
    private const string Quirino = "Quirino Verificar Teste";
    private const string Matricula = "M3A-0601";
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), $"verificar-ponto-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_pasta))
        {
            Directory.Delete(_pasta, recursive: true);
        }
    }

    private async Task<(int Codigo, string Saida, string Erro)> RodarAsync(params string[] args)
    {
        using var saida = new StringWriter();
        using var erro = new StringWriter();
        var codigo = await ComandoVerificarPonto.ExecutarAsync(fixture.Fabrica.Services, ["verificar-ponto", .. args], saida, erro);
        return (codigo, saida.ToString(), erro.ToString());
    }

    private Task<(int, int, int)> ContagensAsync() => fixture.NoBancoAsync(async db => (
        await db.ImportacoesPonto.CountAsync(),
        await db.DiasPontoExcel.CountAsync(),
        await db.LogsAcesso.CountAsync()));

    [FactSkipSemBanco]
    public async Task Le_o_arquivo_e_o_banco_sem_gravar_nada_e_sem_dado_pessoal_na_saida()
    {
        using var preposta = await fixture.CriarClienteAutenticadoAsync("preposta@teste.local");
        var cargos = (await preposta.GetFromJsonAsync<List<CargoValoresDto>>("/api/v1/cargos", ApiFixture.Json))!;
        (await preposta.PostAsJsonAsync("/api/v1/colaboradores", new
        {
            nome = Quirino, cpf = CpfFicticio.Gerar("820060001"), matricula = Matricula, cargoId = cargos[0].Id, admissao = "2077-01-04",
        })).StatusCode.ShouldBe(HttpStatusCode.Created);

        Directory.CreateDirectory(_pasta);
        var arquivo = Path.Combine(_pasta, "ponto-ficticio.xlsx");
        await File.WriteAllBytesAsync(arquivo, PlanilhaPonto.Gerar(
        [
            PlanilhaPonto.Trabalhado(Quirino, Matricula, new DateOnly(2078, 2, 1)),
            PlanilhaPonto.Dia(Quirino, Matricula, "02/02/2078", obs: "Observacao Livre Verificar"),
            PlanilhaPonto.Dia("Ninguem Verificar Teste", "M3A-0699", "01/02/2078"),
        ]));
        var antes = await ContagensAsync();

        var (codigo, saida, erro) = await RodarAsync(arquivo, "2078-02");

        codigo.ShouldBe(0, erro);
        saida.ShouldContain("Mês considerado: 2078-02");
        saida.ShouldContain("Traduções usadas: ");
        saida.ShouldContain("(tabela do banco)");
        saida.ShouldContain("Linhas lidas: 3");
        saida.ShouldContain("Vinculados (com pelo menos um dia aceito): 1");
        saida.ShouldContain("Não vinculados: 1 (1 linhas)");
        saida.ShouldContain("  OcorrenciaNaoReconhecida: 1");
        saida.ShouldContain("Nada foi gravado.");
        foreach (var proibido in new[] { "Quirino", "Ninguem", Matricula, "M3A-0699", "Observacao Livre", _pasta, "ponto-ficticio" })
        {
            saida.ShouldNotContain(proibido);
        }

        // Sem o mês: o mais frequente do arquivo. Com o seed no lugar da tabela do banco.
        var (codigo2, saida2, _) = await RodarAsync(arquivo, "--traducoes-padrao");
        codigo2.ShouldBe(0);
        saida2.ShouldContain("Mês considerado: 2078-02");
        saida2.ShouldContain("Traduções usadas: 11 (seed da 4-D bis)");

        (await ContagensAsync()).ShouldBe(antes);
    }

    [FactSkipSemBanco]
    public async Task Erros_nao_leem_o_banco_e_nao_citam_o_arquivo()
    {
        Directory.CreateDirectory(_pasta);
        var inexistente = Path.Combine(_pasta, "nao-existe.xlsx");
        var naoXlsx = Path.Combine(_pasta, "nao-e-planilha.xlsx");
        await File.WriteAllTextAsync(naoXlsx, "conteudo ficticio que nao e xlsx");
        var semCarga = Path.Combine(_pasta, "sem-carga.xlsx");
        await File.WriteAllBytesAsync(semCarga, PlanilhaPonto.Gerar(PlanilhaPonto.Titulos.Where(t => t != "Carga").ToList(), [["x"]]));

        (await RodarAsync()).Codigo.ShouldBe(1);
        (await RodarAsync(inexistente)).Codigo.ShouldBe(1);
        (await RodarAsync(semCarga, "2078-2")).Codigo.ShouldBe(1);

        var (codigo, _, erro) = await RodarAsync(naoXlsx);
        codigo.ShouldBe(1);
        erro.ShouldNotContain("conteudo ficticio");
        erro.ShouldNotContain(_pasta);

        var (codigoLayout, _, erroLayout) = await RodarAsync(semCarga);
        codigoLayout.ShouldBe(1);
        erroLayout.ShouldContain("Carga");
    }
}
