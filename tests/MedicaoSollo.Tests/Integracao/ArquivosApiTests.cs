using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using MedicaoSollo.Api.Arquivos;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MedicaoSollo.Tests.Integracao;

/// <summary>
/// docs/02 seção 3.5: upload, versões, lista, download por URL temporária e exclusão lógica.
/// Os arquivos são minúsculos e gerados na hora (só a assinatura do tipo + bytes aleatórios), sem nenhum dado real.
/// Cada teste usa um mês próprio (2050-xx) para não colidir com os demais.
/// </summary>
[Collection(ColecaoApi.Nome)]
public sealed class ArquivosApiTests(ApiFixture fixture)
{
    [FactSkipSemBanco]
    public async Task Fiscal_envia_planilha_ponto_e_anexo_e_lista()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-01");
        var planilha = Xlsx();
        var ponto = Pdf();

        var (statusPlanilha, dtoPlanilha) = await EnviarAsync(fiscal, competenciaId, "planilha", Form(planilha, "planilha-agosto.xlsx"));
        statusPlanilha.ShouldBe(HttpStatusCode.Created);
        dtoPlanilha!.Tipo.ShouldBe(TipoArquivo.PlanilhaMedicao);
        dtoPlanilha.Versao.ShouldBe(1);
        dtoPlanilha.Vigente.ShouldBeTrue();
        dtoPlanilha.Sha256.ShouldBe(Convert.ToHexStringLower(SHA256.HashData(planilha)));
        dtoPlanilha.TamanhoBytes.ShouldBe(planilha.Length);
        dtoPlanilha.NomeOriginal.ShouldBe("planilha-agosto.xlsx");
        dtoPlanilha.EnviadoPor.ShouldNotBeNullOrWhiteSpace();

        var (statusPonto, dtoPonto) = await EnviarAsync(fiscal, competenciaId, "ponto", Form(ponto, "ponto-agosto.pdf"));
        statusPonto.ShouldBe(HttpStatusCode.Created);
        dtoPonto!.Tipo.ShouldBe(TipoArquivo.PontoPdf);

        // Guardado sem alteração, com o id no nome: o nome original não entra no caminho.
        var gravado = Directory.GetFiles(fixture.PastaArmazenamento, $"{dtoPonto.Id}.pdf", SearchOption.AllDirectories).ShouldHaveSingleItem();
        (await File.ReadAllBytesAsync(gravado)).ShouldBe(ponto);
        gravado.ShouldNotContain("ponto-agosto");

        var (statusAnexo, dtoAnexo) = await EnviarAsync(fiscal, competenciaId, "anexos",
            Form(Png(), "email.png", ("tipoAnexo", "EmailDispensa"), ("data", "2050-01-15")));
        statusAnexo.ShouldBe(HttpStatusCode.Created);
        dtoAnexo!.Tipo.ShouldBe(TipoArquivo.Anexo);
        dtoAnexo.TipoAnexo.ShouldBe(TipoAnexo.EmailDispensa);
        dtoAnexo.Data.ShouldBe(new DateOnly(2050, 1, 15));
        dtoAnexo.ColaboradorId.ShouldBeNull();
        dtoAnexo.Colaborador.ShouldBeNull();

        (await ListarAsync(fiscal, competenciaId)).Count.ShouldBe(3);
        (await ListarAsync(fiscal, competenciaId, "?tipo=Anexo")).ShouldHaveSingleItem().Id.ShouldBe(dtoAnexo.Id);

        // Leitura vê a lista; o JSON tem o enum como string.
        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        var json = await leitura.GetStringAsync($"/api/v1/competencias/{competenciaId}/arquivos");
        json.ShouldContain("\"tipo\":\"PontoPdf\"");
        json.ShouldContain("\"tipoAnexo\":\"EmailDispensa\"");
    }

    [FactSkipSemBanco]
    public async Task Mesmo_hash_devolve_o_existente_com_200()
    {
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");
        var competenciaId = await CriarCompetenciaAsync(operador, "2050-02");
        var ponto = Pdf();

        var (primeiro, dto1) = await EnviarAsync(operador, competenciaId, "ponto", Form(ponto, "ponto.pdf"));
        var (segundo, dto2) = await EnviarAsync(operador, competenciaId, "ponto", Form(ponto, "outro-nome.pdf"));

        primeiro.ShouldBe(HttpStatusCode.Created);
        segundo.ShouldBe(HttpStatusCode.OK);
        dto2!.Id.ShouldBe(dto1!.Id);
        dto2.Versao.ShouldBe(1);
        (await ListarAsync(operador, competenciaId)).ShouldHaveSingleItem();
    }

    [FactSkipSemBanco]
    public async Task Nova_versao_desativa_a_anterior_e_reenviar_a_antiga_a_reativa()
    {
        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");
        var competenciaId = await CriarCompetenciaAsync(gestor, "2050-03");
        var v1 = Xlsx();
        var v2 = Xlsx();

        var (_, dto1) = await EnviarAsync(gestor, competenciaId, "planilha", Form(v1, "v1.xlsx"));
        var (status2, dto2) = await EnviarAsync(gestor, competenciaId, "planilha", Form(v2, "v2.xlsx"));

        status2.ShouldBe(HttpStatusCode.Created);
        dto2!.Versao.ShouldBe(2);
        var lista = await ListarAsync(gestor, competenciaId);
        lista.Single(a => a.Id == dto1!.Id).Vigente.ShouldBeFalse();
        lista.Single(a => a.Id == dto2.Id).Vigente.ShouldBeTrue();

        // Regra (b): o hash da versão 1 de novo não cria a versão 3; a 1 volta a ser a vigente.
        var (status3, dto3) = await EnviarAsync(gestor, competenciaId, "planilha", Form(v1, "v1.xlsx"));
        status3.ShouldBe(HttpStatusCode.OK);
        dto3!.Id.ShouldBe(dto1!.Id);
        dto3.Versao.ShouldBe(1);
        dto3.Vigente.ShouldBeTrue();

        lista = await ListarAsync(gestor, competenciaId);
        lista.Count.ShouldBe(2);
        lista.Single(a => a.Id == dto2.Id).Vigente.ShouldBeFalse();
    }

    [FactSkipSemBanco]
    public async Task Excluir_a_vigente_nao_reativa_a_anterior_e_o_reenvio_a_restaura()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-04");
        var v2 = Pdf();

        var (_, dto1) = await EnviarAsync(fiscal, competenciaId, "ponto", Form(Pdf(), "v1.pdf"));
        var (_, dto2) = await EnviarAsync(fiscal, competenciaId, "ponto", Form(v2, "v2.pdf"));

        (await fiscal.DeleteAsync($"/api/v1/arquivos/{dto2!.Id}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        // Regra (c): a competência fica sem ponto vigente; a versão 1 continua desativada.
        var lista = await ListarAsync(fiscal, competenciaId);
        lista.ShouldHaveSingleItem().Id.ShouldBe(dto1!.Id);
        lista[0].Vigente.ShouldBeFalse();
        (await fiscal.GetAsync($"/api/v1/arquivos/{dto2.Id}/download")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        // Reenviar o arquivo excluído o restaura (mesmo registro, mesma versão).
        var (status, restaurado) = await EnviarAsync(fiscal, competenciaId, "ponto", Form(v2, "v2.pdf"));
        status.ShouldBe(HttpStatusCode.OK);
        restaurado!.Id.ShouldBe(dto2.Id);
        restaurado.Versao.ShouldBe(2);
        restaurado.Vigente.ShouldBeTrue();
        (await ListarAsync(fiscal, competenciaId)).Count.ShouldBe(2);
    }

    [FactSkipSemBanco]
    public async Task Extensao_ou_conteudo_errados_dao_400()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-05");

        (await EnviarAsync(fiscal, competenciaId, "planilha", Form(Pdf(), "planilha.pdf"))).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await EnviarAsync(fiscal, competenciaId, "ponto", Form(Xlsx(), "ponto.pdf"))).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await EnviarAsync(fiscal, competenciaId, "anexos", Form(Pdf(), "virus.exe", ("tipoAnexo", "Outro")))).Status.ShouldBe(HttpStatusCode.BadRequest);
        (await EnviarAsync(fiscal, competenciaId, "ponto", Form([], "vazio.pdf"))).Status.ShouldBe(HttpStatusCode.BadRequest);

        var semArquivo = await fiscal.PostAsync($"/api/v1/competencias/{competenciaId}/arquivos/ponto", new MultipartFormDataContent { { new StringContent("x"), "outro" } });
        semArquivo.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await semArquivo.Content.ReadAsStringAsync()).ShouldContain("arquivo");

        (await ListarAsync(fiscal, competenciaId)).ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Anexo_acima_de_10_MB_da_413()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-06");
        var grande = new byte[RegrasUpload.LimiteAnexo + 1];
        byte[] cabecalhoPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        cabecalhoPng.CopyTo(grande, 0);

        var (status, _) = await EnviarAsync(fiscal, competenciaId, "anexos", Form(grande, "grande.png", ("tipoAnexo", "Outro")));

        status.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await ListarAsync(fiscal, competenciaId)).ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Ponto_de_150_MB_passa_do_antigo_limite_e_e_gravado_sem_alteracao()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2051-01");
        const long tamanho = 150 * RegrasUpload.Megabyte;
        string esperado;
        using (var conteudo = ConteudoFicticio.Pdf(tamanho))
        {
            esperado = ConteudoFicticio.Sha256(conteudo);
        }

        var (status, dto) = await EnviarAsync(fiscal, competenciaId, "ponto", FormGrande(ConteudoFicticio.Pdf(tamanho), "ponto-grande.pdf"));

        status.ShouldBe(HttpStatusCode.Created);
        dto!.TamanhoBytes.ShouldBe(tamanho);
        dto.Sha256.ShouldBe(esperado);
        var gravado = Directory.GetFiles(fixture.PastaArmazenamento, $"{dto.Id}.pdf", SearchOption.AllDirectories).ShouldHaveSingleItem();
        new FileInfo(gravado).Length.ShouldBe(tamanho);
        File.Delete(gravado); // não deixa 150 MB na pasta de testes
    }

    [FactSkipSemBanco]
    public async Task Ponto_acima_de_300_MB_da_413_e_nada_e_gravado()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2051-02");
        RegrasUpload.LimitePonto.ShouldBe(300 * RegrasUpload.Megabyte);

        var (status, _) = await EnviarAsync(
            fiscal, competenciaId, "ponto", FormGrande(ConteudoFicticio.Pdf(RegrasUpload.LimitePonto + 1), "ponto-enorme.pdf"));

        status.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        (await ListarAsync(fiscal, competenciaId)).ShouldBeEmpty();
    }

    [FactSkipSemBanco]
    public async Task Anexo_valida_tipo_data_e_colaborador()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-07");
        var contratoId = await fixture.ContratoSeedIdAsync();
        var url = $"/api/v1/competencias/{competenciaId}/arquivos/anexos";

        var semTipo = await fiscal.PostAsync(url, Form(Pdf(), "a.pdf"));
        semTipo.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await semTipo.Content.ReadAsStringAsync()).ShouldContain("tipoAnexo");

        var dataInvalida = await fiscal.PostAsync(url, Form(Pdf(), "a.pdf", ("tipoAnexo", "Trct"), ("data", "15/08/2050")));
        dataInvalida.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await dataInvalida.Content.ReadAsStringAsync()).ShouldContain("data");

        var colaboradorInexistente = await fiscal.PostAsync(url, Form(Pdf(), "a.pdf", ("tipoAnexo", "Trct"), ("colaboradorId", Guid.NewGuid().ToString())));
        colaboradorInexistente.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Colaborador fictício do contrato do seed.
        var colaboradorId = await fixture.NoBancoAsync(async db =>
        {
            var cpf = $"999.{Random.Shared.Next(100, 999)}.{Random.Shared.Next(100, 999)}-XX";
            var colaborador = new Colaborador(contratoId, cpf, "Pessoa Ficticia de Teste A.", new DateOnly(2020, 1, 1));
            db.Colaboradores.Add(colaborador);
            await db.SaveChangesAsync();
            return colaborador.Id;
        });

        var (status, dto) = await EnviarAsync(fiscal, competenciaId, "anexos",
            Form(Pdf(), "trct.pdf", ("tipoAnexo", "Trct"), ("colaboradorId", colaboradorId.ToString()), ("data", "2050-07-31")));
        status.ShouldBe(HttpStatusCode.Created);
        dto!.ColaboradorId.ShouldBe(colaboradorId);
        dto.TipoAnexo.ShouldBe(TipoAnexo.Trct);
        dto.Data.ShouldBe(new DateOnly(2050, 7, 31));

        // v0.7 (03/12): ArquivoDto.colaborador traz o nome e o CPF mascarado, na resposta, na lista e no detalhe.
        dto.Colaborador.ShouldNotBeNull();
        dto.Colaborador.Id.ShouldBe(colaboradorId);
        dto.Colaborador.Nome.ShouldBe("Pessoa Ficticia de Teste A.");
        dto.Colaborador.Matricula.ShouldBe(string.Empty); // sem matrícula registrada

        (await ListarAsync(fiscal, competenciaId)).Single(a => a.Id == dto.Id).Colaborador!.Id.ShouldBe(colaboradorId);

        var antes = DateTimeOffset.UtcNow.AddSeconds(-1);
        var detalhe = await fiscal.GetFromJsonAsync<CompetenciaDetalheDto>($"/api/v1/competencias/{competenciaId}", ApiFixture.Json);
        detalhe!.Arquivos.Single(a => a.Id == dto.Id).Colaborador!.Nome.ShouldBe("Pessoa Ficticia de Teste A.");

        // O detalhe passou a ter dado de colaborador: a leitura é auditada (cláusula 11.10).
        var auditado = await fixture.NoBancoAsync(db => db.LogsAcesso.AnyAsync(l =>
            l.Entidade == "Competencia" && l.EntidadeId == competenciaId.ToString() && l.Acao.StartsWith("GET") && l.Em >= antes));
        auditado.ShouldBeTrue();
    }

    [FactSkipSemBanco]
    public async Task Envio_e_exclusao_respeitam_o_status()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-08");
        var (_, emRascunho) = await EnviarAsync(fiscal, competenciaId, "ponto", Form(Pdf(), "ponto.pdf"));

        await DefinirStatusAsync(competenciaId, StatusCompetencia.Enviada);
        (await EnviarAsync(fiscal, competenciaId, "ponto", Form(Pdf(), "ponto.pdf"))).Status.ShouldBe(HttpStatusCode.Conflict);

        // Em saneamento a T03 volta a aceitar arquivos corrigidos, mas não exclusão.
        await DefinirStatusAsync(competenciaId, StatusCompetencia.EmSaneamento);
        (await EnviarAsync(fiscal, competenciaId, "ponto", Form(Pdf(), "corrigido.pdf"))).Status.ShouldBe(HttpStatusCode.Created);
        (await fiscal.DeleteAsync($"/api/v1/arquivos/{emRascunho!.Id}")).StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [FactSkipSemBanco]
    public async Task Leitura_nao_envia_nem_exclui()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-09");
        var (_, dto) = await EnviarAsync(fiscal, competenciaId, "ponto", Form(Pdf(), "ponto.pdf"));

        using var leitura = await fixture.CriarClienteAutenticadoAsync("leitura@teste.local");
        (await EnviarAsync(leitura, competenciaId, "ponto", Form(Pdf(), "ponto.pdf"))).Status.ShouldBe(HttpStatusCode.Forbidden);
        (await leitura.DeleteAsync($"/api/v1/arquivos/{dto!.Id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await leitura.GetAsync($"/api/v1/arquivos/{dto.Id}/download")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [FactSkipSemBanco]
    public async Task Download_entrega_o_conteudo_sem_authorization_e_registra_o_acesso()
    {
        using var operador = await fixture.CriarClienteAutenticadoAsync("operador@teste.local");
        var competenciaId = await CriarCompetenciaAsync(operador, "2050-10");
        var ponto = Pdf();
        var (_, dto) = await EnviarAsync(operador, competenciaId, "ponto", Form(ponto, "ponto.pdf"));

        var antes = DateTimeOffset.UtcNow;
        var link = await operador.GetFromJsonAsync<UrlDownloadDto>($"/api/v1/arquivos/{dto!.Id}/download", ApiFixture.Json);
        link!.Url.ShouldContain("/api/v1/arquivos/conteudo?t=");
        link.ExpiraEm.ShouldBeInRange(antes.AddMinutes(4), antes.AddMinutes(5).AddSeconds(5));

        using var anonimo = fixture.CriarCliente(); // sem Authorization, como um iframe do navegador
        var resposta = await anonimo.GetAsync(link.Url);

        resposta.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await resposta.Content.ReadAsByteArrayAsync()).ShouldBe(ponto);
        resposta.Content.Headers.ContentType?.MediaType.ShouldBe("application/pdf");
        resposta.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("inline");
        resposta.Headers.CacheControl?.NoStore.ShouldBe(true);
        resposta.Headers.GetValues("Referrer-Policy").ShouldHaveSingleItem().ShouldBe("no-referrer");
        resposta.Headers.GetValues("X-Content-Type-Options").ShouldHaveSingleItem().ShouldBe("nosniff");

        var registrado = await fixture.NoBancoAsync(db => db.LogsAcesso.AnyAsync(l =>
            l.EntidadeId == dto.Id.ToString() && l.Acao.Contains("download") && l.Finalidade == "Download"));
        registrado.ShouldBeTrue();
    }

    [FactSkipSemBanco]
    public async Task Link_adulterado_vencido_ou_de_arquivo_inexistente_da_404()
    {
        using var fiscal = await fixture.CriarClienteAutenticadoAsync("fiscal@teste.local");
        var competenciaId = await CriarCompetenciaAsync(fiscal, "2050-11");
        var (_, dto) = await EnviarAsync(fiscal, competenciaId, "ponto", Form(Pdf(), "ponto.pdf"));
        var link = await fiscal.GetFromJsonAsync<UrlDownloadDto>($"/api/v1/arquivos/{dto!.Id}/download", ApiFixture.Json);
        using var anonimo = fixture.CriarCliente();

        // Troca um caractere no meio da assinatura.
        var ponto = link!.Url.LastIndexOf('.');
        var trocado = link.Url[ponto + 5] == 'A' ? 'B' : 'A';
        var adulterado = $"{link.Url[..(ponto + 5)]}{trocado}{link.Url[(ponto + 6)..]}";
        (await anonimo.GetAsync(adulterado)).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var assinador = fixture.Fabrica.Services.GetRequiredService<AssinadorUrlDownload>();
        var vencido = assinador.Gerar(dto.Id, Guid.NewGuid(), DateTimeOffset.UtcNow.AddSeconds(-1));
        (await anonimo.GetAsync($"/api/v1/arquivos/conteudo?t={vencido}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        var deOutroArquivo = assinador.Gerar(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow.AddMinutes(5));
        (await anonimo.GetAsync($"/api/v1/arquivos/conteudo?t={deOutroArquivo}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await anonimo.GetAsync("/api/v1/arquivos/conteudo")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [FactSkipSemBanco]
    public async Task Arquivo_de_outro_contrato_da_404()
    {
        var (competenciaId, arquivoId) = await fixture.NoBancoAsync(async db =>
        {
            var usuarioId = await db.Usuarios.OrderBy(u => u.Email).Select(u => u.Id).FirstAsync();
            var outro = new Contrato($"TESTE {Guid.NewGuid():N}"[..30], "Outro órgão", "Outra empresa",
                "00.000.000/0001-00", "Objeto de teste", new DateOnly(2026, 1, 1), null);
            db.Contratos.Add(outro);

            var competencia = Competencia.Criar(outro.Id, MesCompetencia.Parse("2050-12"), usuarioId, DateTimeOffset.UtcNow);
            db.Competencias.Add(competencia);

            var arquivo = new ArquivoImportado
            {
                CompetenciaId = competencia.Id,
                Tipo = TipoArquivo.PontoPdf,
                NomeOriginal = "ponto.pdf",
                CaminhoStorage = $"{outro.Id}/{competencia.Id}/inexistente.pdf",
                Sha256 = new string('0', 64),
                TamanhoBytes = 1,
                EnviadoPorId = usuarioId,
                EnviadoEm = DateTimeOffset.UtcNow,
            };
            db.ArquivosImportados.Add(arquivo);
            await db.SaveChangesAsync();
            return (competencia.Id, arquivo.Id);
        });

        using var gestor = await fixture.CriarClienteAutenticadoAsync("gestor@teste.local");

        (await gestor.GetAsync($"/api/v1/competencias/{competenciaId}/arquivos")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await gestor.GetAsync($"/api/v1/arquivos/{arquivoId}/download")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await gestor.DeleteAsync($"/api/v1/arquivos/{arquivoId}")).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await EnviarAsync(gestor, competenciaId, "ponto", Form(Pdf(), "ponto.pdf"))).Status.ShouldBe(HttpStatusCode.NotFound);
    }

    // ---- Apoio ----

    private static byte[] Pdf() => Encoding.ASCII.GetBytes($"%PDF-1.4\n% arquivo de teste {Guid.NewGuid()}\n%%EOF\n");

    private static byte[] Xlsx() => [0x50, 0x4B, 0x03, 0x04, .. Guid.NewGuid().ToByteArray()];

    private static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Guid.NewGuid().ToByteArray()];

    private static MultipartFormDataContent Form(byte[] conteudo, string nomeArquivo, params (string Campo, string Valor)[] campos)
    {
        var form = new MultipartFormDataContent();
        var arquivo = new ByteArrayContent(conteudo);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(arquivo, "arquivo", nomeArquivo);
        foreach (var (campo, valor) in campos)
        {
            form.Add(new StringContent(valor), campo);
        }

        return form;
    }

    /// <summary>Arquivo grande gerado sob demanda (não ocupa memória no teste).</summary>
    private static MultipartFormDataContent FormGrande(Stream conteudo, string nomeArquivo)
    {
        var form = new MultipartFormDataContent();
        var arquivo = new StreamContent(conteudo, 1024 * 1024);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(arquivo, "arquivo", nomeArquivo);
        return form;
    }

    private async Task<Guid> CriarCompetenciaAsync(HttpClient cliente, string mes)
    {
        var contratoId = await fixture.ContratoSeedIdAsync();
        var resposta = await cliente.PostAsJsonAsync($"/api/v1/contratos/{contratoId}/competencias", new { mes });
        resposta.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await resposta.Content.ReadFromJsonAsync<CompetenciaDetalheDto>(ApiFixture.Json))!.Id;
    }

    private static async Task<(HttpStatusCode Status, ArquivoDto? Arquivo)> EnviarAsync(
        HttpClient cliente, Guid competenciaId, string rota, MultipartFormDataContent form)
    {
        using var resposta = await cliente.PostAsync($"/api/v1/competencias/{competenciaId}/arquivos/{rota}", form);
        var dto = resposta.IsSuccessStatusCode ? await resposta.Content.ReadFromJsonAsync<ArquivoDto>(ApiFixture.Json) : null;
        return (resposta.StatusCode, dto);
    }

    private static async Task<List<ArquivoDto>> ListarAsync(HttpClient cliente, Guid competenciaId, string filtro = "") =>
        (await cliente.GetFromJsonAsync<List<ArquivoDto>>($"/api/v1/competencias/{competenciaId}/arquivos{filtro}", ApiFixture.Json))!;

    private Task DefinirStatusAsync(Guid competenciaId, StatusCompetencia status) =>
        fixture.NoBancoAsync(db => db.Competencias
            .Where(c => c.Id == competenciaId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, status)));
}
