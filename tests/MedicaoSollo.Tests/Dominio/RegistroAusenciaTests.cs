using MedicaoSollo.Domain.Ausencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>D35 (docs/04 seção 4, M1): regras puras do registro de ausência.</summary>
public class RegistroAusenciaTests
{
    private static readonly Guid Titular = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2075, 1, 10);

    private static DadosRegistroAusencia Dados(
        DateOnly? inicio = null, DateOnly? fim = null, decimal fracao = 1m, bool houve = false, Guid? substituto = null, string? observacao = null) =>
        new(inicio ?? Dia, fim ?? inicio ?? Dia, fracao, TipoDocumentoAusencia.AtestadoMedico, houve, substituto, observacao);

    private static List<string> Campos(DadosRegistroAusencia dados) =>
        RegrasRegistroAusencia.Validar(dados, Titular).Select(e => e.Campo).ToList();

    [Fact]
    public void Dados_validos_nao_tem_erro()
    {
        Campos(Dados(fim: Dia.AddDays(2))).ShouldBeEmpty();
        Campos(Dados(fracao: 0.5m)).ShouldBeEmpty();
        Campos(Dados(houve: true, substituto: Guid.NewGuid())).ShouldBeEmpty();
    }

    [Fact]
    public void Datas_invertidas()
    {
        Campos(Dados(inicio: Dia, fim: Dia.AddDays(-1))).ShouldBe(["dataFim"]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.25)]
    [InlineData(2)]
    public void Fracao_so_1_ou_meio(double fracao)
    {
        Campos(Dados(fracao: (decimal)fracao)).ShouldBe(["fracao"]);
    }

    [Fact]
    public void Meio_periodo_com_mais_de_um_dia()
    {
        Campos(Dados(fim: Dia.AddDays(1), fracao: 0.5m)).ShouldBe(["fracao"]);
    }

    [Fact]
    public void Cobertura_sem_substituto_ou_com_o_proprio_titular()
    {
        Campos(Dados(houve: true)).ShouldBe(["substitutoId"]);
        Campos(Dados(houve: true, substituto: Titular)).ShouldBe(["substitutoId"]);
    }

    private static DadosRegistroAusencia Externo(string? nome, string? funcao = null, Guid? substituto = null, bool houve = true) =>
        Dados(houve: houve, substituto: substituto) with { SubstitutoNome = nome, SubstitutoFuncao = funcao };

    [Fact]
    public void Cobertura_por_quem_nao_esta_na_lista()
    {
        // docs/04 4-C: substitutoNome no lugar do substitutoId, com função opcional.
        Campos(Externo("Pessoa Externa Ficticia")).ShouldBeEmpty();
        Campos(Externo("Pessoa Externa Ficticia", "Recepcionista")).ShouldBeEmpty();

        // Nenhum dos dois, ou só espaços, com cobertura: 400.
        Campos(Externo(null)).ShouldBe(["substitutoId"]);
        Campos(Externo("   ")).ShouldBe(["substitutoId"]);

        // Os dois juntos: 400 (com ou sem cobertura).
        Campos(Externo("Pessoa Externa Ficticia", substituto: Guid.NewGuid())).ShouldBe(["substitutoNome"]);
        Campos(Externo("Pessoa Externa Ficticia", substituto: Guid.NewGuid(), houve: false)).ShouldBe(["substitutoNome"]);
    }

    [Fact]
    public void Nome_e_funcao_do_substituto_externo_tem_limite()
    {
        RegrasRegistroAusencia.TamanhoSubstitutoNome.ShouldBe(120);
        RegrasRegistroAusencia.TamanhoSubstitutoFuncao.ShouldBe(80);
        RegrasRegistroAusencia.TamanhoColunaSubstitutoNome.ShouldBeGreaterThanOrEqualTo(RegrasRegistroAusencia.TamanhoSubstitutoNome);
        RegrasRegistroAusencia.TamanhoColunaSubstitutoFuncao.ShouldBeGreaterThanOrEqualTo(RegrasRegistroAusencia.TamanhoSubstitutoFuncao);

        Campos(Externo(new string('n', 120), new string('f', 80))).ShouldBeEmpty();
        Campos(Externo(new string('n', 121))).ShouldBe(["substitutoNome"]);
        Campos(Externo("Pessoa Externa Ficticia", new string('f', 81))).ShouldBe(["substitutoFuncao"]);
    }

    [Fact]
    public void Funcao_so_vale_com_o_nome()
    {
        Campos(Externo(null, "Recepcionista", substituto: Guid.NewGuid())).ShouldBe(["substitutoFuncao"]);
        Campos(Externo(null, "Recepcionista", houve: false)).ShouldBe(["substitutoFuncao"]);
    }

    [Fact]
    public void Registro_guarda_o_externo_limpo_e_o_tira_quando_nao_vale_mais()
    {
        var registro = new RegistroAusencia(Guid.NewGuid(), Titular, Externo("  Pessoa Externa Ficticia ", " Recepcionista "),
            Guid.NewGuid(), DateTimeOffset.UtcNow);
        registro.SubstitutoId.ShouldBeNull();
        registro.SubstitutoNome.ShouldBe("Pessoa Externa Ficticia");
        registro.SubstitutoFuncao.ShouldBe("Recepcionista");

        // Troca para um colaborador da lista: o externo sai.
        var colega = Guid.NewGuid();
        registro.Atualizar(Dados(houve: true, substituto: colega), Guid.NewGuid(), DateTimeOffset.UtcNow);
        registro.SubstitutoId.ShouldBe(colega);
        registro.SubstitutoNome.ShouldBeNull();
        registro.SubstitutoFuncao.ShouldBeNull();

        // Sem cobertura, o nome digitado é ignorado (como o substitutoId).
        registro.Atualizar(Externo("Pessoa Externa Ficticia", houve: false), Guid.NewGuid(), DateTimeOffset.UtcNow);
        registro.HouveCobertura.ShouldBeFalse();
        registro.SubstitutoId.ShouldBeNull();
        registro.SubstitutoNome.ShouldBeNull();

        // Função vazia vira null.
        registro.Atualizar(Externo("Pessoa Externa Ficticia", "  "), Guid.NewGuid(), DateTimeOffset.UtcNow);
        registro.SubstitutoFuncao.ShouldBeNull();
    }

    [Fact]
    public void Observacao_tem_limite()
    {
        RegrasRegistroAusencia.TamanhoObservacao.ShouldBe(1000); // docs/04 seção 4
        RegrasRegistroAusencia.TamanhoColunaObservacao.ShouldBeGreaterThanOrEqualTo(RegrasRegistroAusencia.TamanhoObservacao);
        Campos(Dados(observacao: new string('x', RegrasRegistroAusencia.TamanhoObservacao))).ShouldBeEmpty();
        Campos(Dados(observacao: new string('x', RegrasRegistroAusencia.TamanhoObservacao + 1))).ShouldBe(["observacao"]);
    }

    [Theory]
    [InlineData(10, 12, 12, 13, true)]   // encosta no último dia
    [InlineData(10, 12, 8, 10, true)]    // encosta no primeiro dia
    [InlineData(10, 12, 11, 11, true)]   // dentro
    [InlineData(10, 12, 13, 15, false)]  // logo depois
    [InlineData(10, 12, 5, 9, false)]    // logo antes
    public void Sobreposicao_conta_os_extremos(int ia, int fa, int ib, int fb, bool sobrepoe)
    {
        DateOnly D(int dia) => new(2075, 1, dia);
        RegrasRegistroAusencia.Sobrepoe(D(ia), D(fa), D(ib), D(fb)).ShouldBe(sobrepoe);
    }

    private static RegrasRegistroAusencia.PeriodoRegistrado Periodo(int inicio, int fim, decimal fracao) =>
        new(Guid.NewGuid(), new DateOnly(2075, 1, inicio), new DateOnly(2075, 1, fim), fracao);

    [Fact]
    public void Dois_meios_periodos_no_mesmo_dia_somam_um_e_passam()
    {
        RegrasRegistroAusencia.Excede(new(2075, 1, 10), new(2075, 1, 10), 0.5m, [Periodo(10, 10, 0.5m)]).ShouldBeNull();
    }

    [Fact]
    public void Terceiro_meio_periodo_ou_dia_inteiro_passa_de_um()
    {
        var primeiro = Periodo(10, 10, 0.5m);
        var segundo = Periodo(10, 10, 0.5m);
        RegrasRegistroAusencia.Excede(new(2075, 1, 10), new(2075, 1, 10), 0.5m, [segundo, primeiro]).ShouldNotBeNull();
        RegrasRegistroAusencia.Excede(new(2075, 1, 10), new(2075, 1, 10), 1m, [primeiro])!.Id.ShouldBe(primeiro.Id);
        RegrasRegistroAusencia.Excede(new(2075, 1, 10), new(2075, 1, 10), 0.5m, [Periodo(8, 12, 1m)]).ShouldNotBeNull();
    }

    [Fact]
    public void Dias_inteiros_que_se_encostam_conflitam_e_os_separados_nao()
    {
        var existente = Periodo(10, 12, 1m);
        RegrasRegistroAusencia.Excede(new(2075, 1, 12), new(2075, 1, 14), 1m, [existente])!.Id.ShouldBe(existente.Id);
        RegrasRegistroAusencia.Excede(new(2075, 1, 13), new(2075, 1, 14), 1m, [existente]).ShouldBeNull();
        RegrasRegistroAusencia.Excede(new(2075, 1, 13), new(2075, 1, 14), 1m, []).ShouldBeNull();
    }

    [Theory]
    // Preposta: registra, não confere.
    [InlineData(StatusRegistroAusencia.Registrado, true, false, new[] { AcaoRegistroAusencia.Editar, AcaoRegistroAusencia.Excluir })]
    [InlineData(StatusRegistroAusencia.Devolvido, true, false, new[] { AcaoRegistroAusencia.Editar })]
    [InlineData(StatusRegistroAusencia.Confirmado, true, false, new AcaoRegistroAusencia[0])]
    // Fiscalização (4-E, decisão (g)): confere, não registra.
    [InlineData(StatusRegistroAusencia.Registrado, false, true, new[] { AcaoRegistroAusencia.Confirmar, AcaoRegistroAusencia.Devolver })]
    [InlineData(StatusRegistroAusencia.Devolvido, false, true, new[] { AcaoRegistroAusencia.Confirmar })]
    [InlineData(StatusRegistroAusencia.Confirmado, false, true, new AcaoRegistroAusencia[0])]
    // Admin: as duas coisas.
    [InlineData(StatusRegistroAusencia.Registrado, true, true, new[]
    {
        AcaoRegistroAusencia.Editar, AcaoRegistroAusencia.Excluir, AcaoRegistroAusencia.Confirmar, AcaoRegistroAusencia.Devolver,
    })]
    [InlineData(StatusRegistroAusencia.Devolvido, true, true, new[] { AcaoRegistroAusencia.Editar, AcaoRegistroAusencia.Confirmar })]
    [InlineData(StatusRegistroAusencia.Confirmado, true, true, new AcaoRegistroAusencia[0])]
    // Leitura e Sollo (fora das rotas, mas a regra não dá nada).
    [InlineData(StatusRegistroAusencia.Registrado, false, false, new AcaoRegistroAusencia[0])]
    public void Acoes_permitidas(StatusRegistroAusencia status, bool podeRegistrar, bool podeConferir, AcaoRegistroAusencia[] esperadas)
    {
        RegrasRegistroAusencia.AcoesPermitidas(status, podeRegistrar, podeConferir).ShouldBe(esperadas);
    }

    [Fact]
    public void Nenhum_tipo_de_documento_vira_email_de_dispensa()
    {
        Enum.GetValues<TipoDocumentoAusencia>()
            .Select(RegrasRegistroAusencia.TipoAnexoDoDocumento)
            .ShouldNotContain(TipoAnexo.EmailDispensa);
    }

    [Fact]
    public void Registro_nasce_registrado_e_sem_substituto_quando_nao_houve_cobertura()
    {
        var registro = new RegistroAusencia(Guid.NewGuid(), Titular,
            Dados(houve: false, substituto: Guid.NewGuid(), observacao: "  texto ficticio  "), Guid.NewGuid(), DateTimeOffset.UtcNow);

        registro.Status.ShouldBe(StatusRegistroAusencia.Registrado);
        registro.SubstitutoId.ShouldBeNull();
        registro.Observacao.ShouldBe("texto ficticio");
    }

    [Fact]
    public void Entidade_recusa_dados_invalidos_e_exclusao_marca_quem_e_quando()
    {
        Should.Throw<ExcecaoDominio>(() =>
            new RegistroAusencia(Guid.NewGuid(), Titular, Dados(fim: Dia.AddDays(-1)), Guid.NewGuid(), DateTimeOffset.UtcNow));

        var registro = new RegistroAusencia(Guid.NewGuid(), Titular, Dados(), Guid.NewGuid(), DateTimeOffset.UtcNow);
        var quem = Guid.NewGuid();
        registro.Excluir(quem, DateTimeOffset.UnixEpoch);

        registro.Excluido.ShouldBeTrue();
        registro.ExcluidoPorId.ShouldBe(quem);
    }
}
