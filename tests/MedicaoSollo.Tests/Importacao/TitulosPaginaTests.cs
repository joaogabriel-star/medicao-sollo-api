using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Ponto;

namespace MedicaoSollo.Tests.Importacao;

/// <summary>3c-C, B3: título (sempre do catálogo) e tipo das páginas anexas. Textos fictícios.</summary>
public class TitulosPaginaTests
{
    [Theory]
    [InlineData("DECLARAÇÃO DE COMPARECIMENTO", "Declaração de comparecimento", TipoAnexo.DeclaracaoComparecimento)]
    [InlineData("Atestado de Comparecimento", "Atestado de comparecimento", TipoAnexo.AtestadoComparecimento)]
    [InlineData("ATESTADO MÉDICO", "Atestado médico", TipoAnexo.AtestadoMedico)]
    [InlineData("Declaração de acompanhamento", "Declaração de acompanhamento", TipoAnexo.AtestadoAcompanhamento)]
    [InlineData("CERTIDÃO DE ÓBITO", "Certidão de óbito", TipoAnexo.AtestadoObito)]
    [InlineData("TERMO DE RESCISÃO DO CONTRATO DE TRABALHO", "Termo de rescisão", TipoAnexo.Trct)]
    public void Titulo_do_topo_vem_do_catalogo_com_o_tipo(string linha, string titulo, TipoAnexo tipo)
    {
        var d = TitulosPagina.Detectar(["CLÍNICA FICTÍCIA EXEMPLO", linha, "Paciente: Fulano Ficticio de Teste"]);

        d.Titulo.ShouldBe(titulo);
        d.Tipo.ShouldBe(tipo);
    }

    [Fact]
    public void O_titulo_gravado_nunca_e_o_texto_da_pagina()
    {
        // O topo diz mais do que o título (nome, CID): grava-se só o texto do catálogo.
        var d = TitulosPagina.Detectar(["ATESTADO MÉDICO DE FULANO FICTICIO CID Z00"]);

        d.Titulo.ShouldBe("Atestado médico");
        d.Titulo!.ShouldNotContain("FULANO", Case.Insensitive);
    }

    [Fact]
    public void Titulo_generico_tira_o_tipo_das_palavras_da_pagina()
    {
        TitulosPagina.Detectar(["ATESTADO", "Atesto para os devidos fins que o paciente compareceu..."])
            .ShouldBe(new DeteccaoPagina("Atestado", TipoAnexo.AtestadoComparecimento));
        TitulosPagina.Detectar(["ATESTADO", "Atesto para os devidos fins."])
            .ShouldBe(new DeteccaoPagina("Atestado", null)); // sem palavra-chave: tipo nulo

        TitulosPagina.Detectar(["DECLARAÇÃO", "Declaro que esteve neste serviço para comparecimento em consulta."])
            .ShouldBe(new DeteccaoPagina("Declaração", TipoAnexo.DeclaracaoComparecimento));
        TitulosPagina.Detectar(["ATESTADO", "Necessita de 2 dias de repouso.", "CID J00", "CRM 00000"])
            .ShouldBe(new DeteccaoPagina("Atestado", TipoAnexo.AtestadoMedico));
        TitulosPagina.Detectar(["ATESTADO", "Esteve como acompanhante do filho menor."])
            .ShouldBe(new DeteccaoPagina("Atestado", TipoAnexo.AtestadoAcompanhamento));
    }

    [Fact]
    public void Titulo_fora_do_topo_nao_conta_mas_as_palavras_dao_o_tipo()
    {
        var linhas = new List<string> { "CLÍNICA FICTÍCIA", "Rua Exemplo, 0", "Bairro", "Cidade", "Telefone", "Site", "ATESTADO MÉDICO", "CID Z00" };

        TitulosPagina.Detectar(linhas).ShouldBe(new DeteccaoPagina(null, TipoAnexo.AtestadoMedico));
    }

    [Fact]
    public void Email_de_dispensa_e_de_compensacao()
    {
        TitulosPagina.Detectar(["De: chefia.ficticia@exemplo.invalid", "Para: rh@exemplo.invalid", "Assunto: dispensa do dia 05/11"])
            .ShouldBe(new DeteccaoPagina("E-mail", TipoAnexo.EmailDispensa));
        TitulosPagina.Detectar(["De: chefia.ficticia@exemplo.invalid", "Para: rh@exemplo.invalid", "Acordo de compensação de horas"])
            .ShouldBe(new DeteccaoPagina("E-mail", TipoAnexo.AcordoCompensacao));
        TitulosPagina.Detectar(["De: chefia.ficticia@exemplo.invalid", "Para: rh@exemplo.invalid", "Reunião amanhã"])
            .ShouldBe(new DeteccaoPagina("E-mail", null));
        // Uma linha que só começa com "De" não faz da declaração um e-mail.
        TitulosPagina.Detectar(["DECLARAÇÃO DE COMPARECIMENTO", "De acordo com o registro, compareceu."])
            .ShouldBe(new DeteccaoPagina("Declaração de comparecimento", TipoAnexo.DeclaracaoComparecimento));
    }

    [Fact]
    public void Pagina_imagem_ou_sem_nada_conhecido_fica_nula()
    {
        TitulosPagina.Detectar([]).ShouldBe(DeteccaoPagina.Nenhuma);
        TitulosPagina.Detectar(["Relatório de atividades", "Texto qualquer"]).ShouldBe(DeteccaoPagina.Nenhuma);
    }

    [Fact]
    public void Item_de_varias_paginas_usa_o_primeiro_titulo_e_o_primeiro_tipo()
    {
        var item = new PaginaAnexa(Guid.NewGuid(), Guid.NewGuid(), 300, 302);
        var lidas = new Dictionary<int, PaginaNaoCartao>
        {
            [300] = new(300, false, [], " "), // imagem
            [301] = new(301, true, [], " ", Deteccao: new DeteccaoPagina(null, TipoAnexo.AtestadoMedico)),
            [302] = new(302, true, [], " ", Deteccao: new DeteccaoPagina("Atestado", null)),
        };

        TitulosPagina.Preencher([item], lidas);

        item.TituloDetectado.ShouldBe("Atestado");
        item.TipoDetectado.ShouldBe(TipoAnexo.AtestadoMedico);
    }
}
