using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Tests.Consultas;

/// <summary>Filtro e ordenação de GET /competencias/{id}/medicao (docs/02 seção 3.7), sem banco.</summary>
public sealed class ConsultasLinhasMedicaoTests
{
    private static readonly Guid CargoA = Guid.NewGuid();
    private static readonly Guid CargoB = Guid.NewGuid();

    private static LinhaComContexto NovaLinha(
        string nome, Semaforo semaforo, decimal? glosa, int pendencias = 0, Guid? cargo = null, int linha = 1,
        string matricula = "0000", params RegraId[] regras)
    {
        var dto = new LinhaMedicaoDto(
            Guid.NewGuid(), new ColaboradorRefDto(Guid.NewGuid(), nome, "000.000.000-XX", matricula),
            new CargoResumoDto(cargo ?? CargoA, cargo == CargoB ? "Cargo B" : "Cargo A"),
            6000m, 3000m, 30m, 0m, 0, 0, 0m, glosa is null ? null : 6000m - glosa, glosa,
            false, 0m, 40m, 22, 880m, 3000m, new ProvisoesDto(0m, 0m, 0m, 0m, 0m), pendencias, semaforo, false);
        return new LinhaComContexto(dto, nome, [matricula], regras.ToHashSet(), linha);
    }

    private static readonly LinhaComContexto Ana = NovaLinha("ANA FICTICIA", Semaforo.Verde, 0m, linha: 3, matricula: "1111");
    private static readonly LinhaComContexto Bia = NovaLinha("BIA EXEMPLAR", Semaforo.Vermelho, 200m, 2, CargoB, 1, "2222", RegraId.R01);
    private static readonly LinhaComContexto Caio = NovaLinha("CAIO INVENTADO", Semaforo.Amarelo, 0m, 1, linha: 2, matricula: "3333", regras: [RegraId.R16]);
    private static readonly LinhaComContexto Davi = NovaLinha("DAVI FICTICIO", Semaforo.Vermelho, 50m, 1, linha: 4, matricula: "4444", regras: [RegraId.R11]);

    private static readonly LinhaComContexto[] Todas = [Davi, Caio, Bia, Ana];

    private static string[] Nomes(IEnumerable<LinhaComContexto> linhas) => linhas.Select(l => l.NomeNormalizado).ToArray();

    [Fact]
    public void Sem_sort_vem_vermelho_amarelo_verde_e_depois_nome()
    {
        Nomes(ConsultasLinhasMedicao.Ordenar(Todas, null)!)
            .ShouldBe(new[] { "BIA EXEMPLAR", "DAVI FICTICIO", "CAIO INVENTADO", "ANA FICTICIA" });
    }

    [Theory]
    [InlineData("nome", new[] { "ANA FICTICIA", "BIA EXEMPLAR", "CAIO INVENTADO", "DAVI FICTICIO" })]
    [InlineData("-nome", new[] { "DAVI FICTICIO", "CAIO INVENTADO", "BIA EXEMPLAR", "ANA FICTICIA" })]
    [InlineData("-glosa", new[] { "BIA EXEMPLAR", "DAVI FICTICIO", "ANA FICTICIA", "CAIO INVENTADO" })]
    [InlineData("semaforo", new[] { "ANA FICTICIA", "CAIO INVENTADO", "BIA EXEMPLAR", "DAVI FICTICIO" })]
    [InlineData("linha", new[] { "BIA EXEMPLAR", "CAIO INVENTADO", "ANA FICTICIA", "DAVI FICTICIO" })]
    [InlineData("-pendenciasAbertas", new[] { "BIA EXEMPLAR", "CAIO INVENTADO", "DAVI FICTICIO", "ANA FICTICIA" })]
    public void Ordenacao_por_chave_com_empate_pelo_nome(string sort, string[] esperado)
    {
        Nomes(ConsultasLinhasMedicao.Ordenar(Todas, sort)!).ShouldBe(esperado);
    }

    [Theory]
    [InlineData("salario")]
    [InlineData("-")]
    public void Chave_desconhecida_devolve_null(string sort)
    {
        ConsultasLinhasMedicao.Ordenar(Todas, sort).ShouldBeNull();
    }

    [Fact]
    public void Filtros()
    {
        string[] Filtrar(FiltroMedicao f) => Nomes(ConsultasLinhasMedicao.Filtrar(Todas, f)).Order().ToArray();
        var vazio = new FiltroMedicao(null, null, false, false, null);

        Filtrar(vazio).Length.ShouldBe(4);
        Filtrar(vazio with { Q = "fictíci" }).ShouldBe(new[] { "ANA FICTICIA", "DAVI FICTICIO" }); // sem acento, maiúsculas
        Filtrar(vazio with { Q = "3333" }).ShouldBe(new[] { "CAIO INVENTADO" }); // matrícula exata
        Filtrar(vazio with { CargoId = CargoB }).ShouldBe(new[] { "BIA EXEMPLAR" });
        Filtrar(vazio with { ComPendencia = true }).ShouldBe(new[] { "BIA EXEMPLAR", "CAIO INVENTADO", "DAVI FICTICIO" });
        Filtrar(vazio with { ComGlosa = true }).ShouldBe(new[] { "BIA EXEMPLAR", "DAVI FICTICIO" });
        Filtrar(vazio with { Regra = RegraId.R11 }).ShouldBe(new[] { "DAVI FICTICIO" });
        Filtrar(vazio with { ComPendencia = true, CargoId = CargoA }).ShouldBe(new[] { "CAIO INVENTADO", "DAVI FICTICIO" });
    }
}
