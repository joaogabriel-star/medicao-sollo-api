using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Pendencias;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>3c-B (docs/02 3.5-A, 09/12): a observação da linha da planilha que vai ao ofício.</summary>
public sealed class ObservacaoOficioTests
{
    [Fact]
    public void Nova_observacao_e_manual_esclarecimento_secao_2_presa_ao_numero_da_linha()
    {
        var agora = DateTimeOffset.UtcNow;
        var p = ObservacaoOficio.Nova(Guid.NewGuid(), 37, null, "Texto fictício.", agora);

        (p.Regra, p.Severidade, p.Status, p.Natureza, p.SecaoOficio)
            .ShouldBe((RegraId.Manual, Severidade.Pendencia, StatusPendencia.Aberta, NaturezaPendencia.Esclarecimento, 2));
        (p.Titulo, p.Texto, p.LinhaPlanilha).ShouldBe(("Linha 37 da planilha", "Texto fictício.", (int?)37));
        p.ChaveIdentidade.ShouldBeNull(); // manual: o reprocessamento nunca a toca
        p.Datas.ShouldBeEmpty();
        ObservacaoOficio.Eh(p).ShouldBeTrue();
    }

    [Fact]
    public void Pendencia_de_regra_ou_manual_sem_linha_nao_e_observacao()
    {
        ObservacaoOficio.Eh(new Pendencia { Regra = RegraId.R14, LinhaPlanilha = 3, ChaveIdentidade = "R14:sem-linha|x|" }).ShouldBeFalse();
        ObservacaoOficio.Eh(new Pendencia { Regra = RegraId.Manual }).ShouldBeFalse();
    }

    [Fact]
    public void Linha_anotada_sai_dos_nomes_pendentes()
    {
        var linhas = new[]
        {
            (StatusVinculo.Confirmado, 2), (StatusVinculo.Sugerido, 3), (StatusVinculo.SemSugestao, 4), (StatusVinculo.SemSugestao, 5),
        };

        ObservacaoOficio.NomesPendentes(linhas, new HashSet<int>()).ShouldBe(3);
        ObservacaoOficio.NomesPendentes(linhas, new HashSet<int> { 4, 2 }).ShouldBe(2); // a 2 já estava confirmada
    }
}
