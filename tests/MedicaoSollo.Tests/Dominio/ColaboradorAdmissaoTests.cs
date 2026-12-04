using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>D2 (04/12): o colaborador pode existir sem admissão; a data nunca é inventada. Dados fictícios.</summary>
public sealed class ColaboradorAdmissaoTests
{
    [Fact]
    public void Colaborador_pode_ser_criado_sem_admissao()
    {
        var colaborador = new Colaborador(Guid.NewGuid(), "111.222.333-XX", "ALFA FICTICIA M.", admissao: null);

        colaborador.Admissao.ShouldBeNull();
        colaborador.AtivoEm(new DateOnly(2026, 8, 15)).ShouldBeTrue(); // sem admissão, só a demissão limita
    }

    [Fact]
    public void Admissao_pode_ser_preenchida_depois_e_continua_validando_a_demissao()
    {
        var colaborador = new Colaborador(Guid.NewGuid(), "111.222.333-XX", "ALFA FICTICIA M.", admissao: null);

        colaborador.DefinirAdmissaoEDemissao(null, new DateOnly(2026, 8, 20));
        colaborador.AtivoEm(new DateOnly(2026, 8, 21)).ShouldBeFalse();

        colaborador.DefinirAdmissaoEDemissao(new DateOnly(2026, 2, 1), null);
        colaborador.Admissao.ShouldBe(new DateOnly(2026, 2, 1));
        colaborador.AtivoEm(new DateOnly(2026, 1, 31)).ShouldBeFalse();

        Should.Throw<ExcecaoDominio>(() => colaborador.DefinirAdmissaoEDemissao(new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1)));
    }
}
