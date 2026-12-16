using System.Security.Cryptography;
using MedicaoSollo.Api.Auditoria;
using MedicaoSollo.Api.Autenticacao;
using MedicaoSollo.Api.Comum;
using MedicaoSollo.Api.Dtos;
using MedicaoSollo.Domain.Competencias;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Pendencias;
using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Saidas;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace MedicaoSollo.Api.Controllers;

/// <summary>
/// docs/04 4-G, Etapa 5 (T08), A F: a minuta do ofício e o relatório de pendências em .docx, e a prévia do ofício em JSON
/// (o front não monta texto de ofício). Antes de montar, as pendências do mês são atualizadas (competência aberta).
/// Cada saída vira um <see cref="ArquivoImportado"/> do tipo <c>SaidaGerada</c> na competência, baixado por
/// <c>/arquivos/{id}/download</c>. O log leva só contagens e o hash: nunca nome, matrícula ou texto.
/// </summary>
public sealed class SaidasController(
    MedicaoSolloDbContext db,
    IArmazenamentoArquivos armazenamento,
    TimeProvider tempo,
    IConfiguration configuracao,
    IWebHostEnvironment ambiente,
    ILogger<SaidasController> logger) : ApiControllerBase
{
    public const int PrazoPadraoDias = 5;
    public const int PrazoMaximoDias = 60;

    /// <summary>Caminho do modelo do ofício (absoluto, ou relativo à pasta da API). Sem a chave, procura em <see cref="ModeloPadrao"/>.</summary>
    public const string ChaveModelo = "Oficio:Modelo";

    public const string ModeloPadrao = "dados-locais/modelos/oficio-modelo.docx";

    /// <summary>O mesmo conteúdo da minuta, em JSON (só as seções com item; itens com nome e matrícula, como no documento).</summary>
    [HttpGet("api/v1/competencias/{id:guid}/oficio/previa")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("Colaborador", RegistrarLeitura = true, ParametroId = "id")]
    public async Task<ActionResult<OficioPreviaDto>> Previa(Guid id, CancellationToken ct)
    {
        var competencia = await CompetenciaAsync(id, ct);
        if (competencia is null)
        {
            return NaoEncontrado("Competência");
        }

        var (oficio, _) = await ConteudosAsync(competencia, ct);
        AuditarDetalhes(new { secoes = oficio.Secoes.Count, itens = oficio.TotalItens });
        return Ok(new OficioPreviaDto(
            competencia.Id,
            competencia.Mes,
            oficio.TotalItens,
            oficio.Secoes.Select(s => new SecaoOficioDto(
                s.Numero,
                s.Titulo,
                s.Itens.Select(i => new ItemOficioDto(
                    i.PendenciaIds,
                    i.Regra,
                    i.Colaborador is { } c ? new ColaboradorOficioDto(c.Id, c.Nome, c.Matricula) : null,
                    i.Datas,
                    i.Titulo,
                    i.Texto)).ToList())).ToList()));
    }

    /// <summary>
    /// A minuta (.docx): cabeçalho com os campos em branco, o prazo de resposta (<c>prazoRespostaDias</c>, padrão 5, de 1
    /// a 60) e as seções 1 a 4 com as pendências <c>Aberta</c>. Ordem: 404 → 400 (prazo). 201 com o ArquivoDto.
    /// </summary>
    [HttpPost("api/v1/competencias/{id:guid}/saidas/oficio")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("SaidaGerada", ParametroId = "id")]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ArquivoDto>> GerarOficio(
        Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] GerarOficioRequest? corpo, CancellationToken ct)
    {
        var competencia = await CompetenciaAsync(id, ct);
        if (competencia is null)
        {
            return NaoEncontrado("Competência");
        }

        var prazo = corpo?.PrazoRespostaDias ?? PrazoPadraoDias;
        if (prazo is < 1 or > PrazoMaximoDias)
        {
            return ErroDeValidacao([("prazoRespostaDias", $"Use um prazo de 1 a {PrazoMaximoDias} dias úteis.")]);
        }

        var (oficio, _) = await ConteudosAsync(competencia, ct);
        var modelo = await ModeloAsync(ct);
        byte[] conteudo;
        try
        {
            conteudo = DocxSaidas.Oficio(oficio, prazo, modelo);
        }
        catch (Exception erro) when (modelo is not null && erro is not OperationCanceledException)
        {
            // Modelo ilegível: a minuta sai na estrutura simples (o erro fica no log, sem conteúdo do arquivo).
            logger.LogWarning(erro, "Modelo do ofício ilegível; a minuta foi gerada sem o modelo");
            conteudo = DocxSaidas.Oficio(oficio, prazo);
        }

        var arquivo = await GravarAsync(competencia, NomesSaidas.Oficio(MesCompetencia.Parse(competencia.Mes)), NomesSaidas.PrefixoOficio, conteudo, ct);
        AuditarEntidadeCriada(arquivo.Id);
        AuditarDetalhes(new
        {
            competenciaId = competencia.Id, secoes = oficio.Secoes.Select(s => s.Numero).ToList(), itens = oficio.TotalItens,
            prazoRespostaDias = prazo, comModelo = modelo is not null, sha256 = arquivo.Sha256,
        });
        return Created($"/api/v1/arquivos/{arquivo.Id}/download", arquivo);
    }

    /// <summary>O relatório de pendências (.docx), por colaborador, com a situação de cada uma ("Relação SOLLO"). 201.</summary>
    [HttpPost("api/v1/competencias/{id:guid}/saidas/relatorio-pendencias")]
    [Authorize(Policy = Politicas.PapelAdminOuFiscalizacao)]
    [Auditar("SaidaGerada", ParametroId = "id")]
    [ProducesResponseType<ArquivoDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<ArquivoDto>> GerarRelatorio(Guid id, CancellationToken ct)
    {
        var competencia = await CompetenciaAsync(id, ct);
        if (competencia is null)
        {
            return NaoEncontrado("Competência");
        }

        var (_, relatorio) = await ConteudosAsync(competencia, ct);
        var conteudo = DocxSaidas.Relatorio(relatorio);
        var arquivo = await GravarAsync(
            competencia, NomesSaidas.Relatorio(MesCompetencia.Parse(competencia.Mes)), NomesSaidas.PrefixoRelatorio, conteudo, ct);
        AuditarEntidadeCriada(arquivo.Id);
        AuditarDetalhes(new
        {
            competenciaId = competencia.Id, colaboradores = relatorio.Grupos.Count, pendencias = relatorio.Grupos.Sum(g => g.Linhas.Count),
            sha256 = arquivo.Sha256,
        });
        return Created($"/api/v1/arquivos/{arquivo.Id}/download", arquivo);
    }

    private async Task<Competencia?> CompetenciaAsync(Guid id, CancellationToken ct)
    {
        var competencia = await db.Competencias.AsNoTracking().SingleOrDefaultAsync(c => c.Id == id, ct);
        return competencia is null || !PodeAcessarContrato(competencia.ContratoId) ? null : competencia;
    }

    /// <summary>Atualiza as pendências do mês (competência aberta) e monta o ofício e o relatório.</summary>
    private async Task<(ConteudoOficio Oficio, ConteudoRelatorio Relatorio)> ConteudosAsync(Competencia competencia, CancellationToken ct)
    {
        var mes = MesCompetencia.Parse(competencia.Mes);
        if (!Competencia.EstaFechadaOuAlem(competencia.Status))
        {
            await AtualizacaoPendenciasMes.SincronizarAsync(db, competencia.ContratoId, mes, null, UsuarioId, tempo.GetUtcNow(), ct);
        }

        var pendencias = await db.Pendencias.AsNoTracking()
            .Where(p => p.CompetenciaId == competencia.Id)
            .DoFluxoNovo()
            .Select(p => new PendenciaSaida(p.Id, p.Regra, p.Status, p.SecaoOficio, p.ColaboradorId, p.Datas, p.Titulo, p.Texto, p.LinhaPlanilha))
            .ToListAsync(ct);
        var colaboradorIds = pendencias.Where(p => p.ColaboradorId is not null).Select(p => p.ColaboradorId!.Value).Distinct().ToList();
        var colaboradores = await db.Colaboradores.AsNoTracking().Where(c => colaboradorIds.Contains(c.Id)).ToListAsync(ct);
        var cargoIds = colaboradores.Where(c => c.CargoAtualId is not null).Select(c => c.CargoAtualId!.Value).Distinct().ToList();
        var cargos = await db.Cargos.AsNoTracking().Where(c => cargoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);
        var porId = colaboradores.ToDictionary(
            c => c.Id,
            c => new ColaboradorSaida(c.Id, c.Nome, c.Matriculas.FirstOrDefault(), c.CargoAtualId is { } g ? cargos.GetValueOrDefault(g) : null));
        var numero = await db.Contratos.AsNoTracking().Where(c => c.Id == competencia.ContratoId).Select(c => c.Numero).SingleAsync(ct);

        return (MontagemOficio.Oficio(mes, numero, pendencias, porId), MontagemOficio.Relatorio(mes, numero, pendencias, porId));
    }

    /// <summary>Grava a saída (a anterior do mesmo tipo deixa de ser a vigente) e devolve o ArquivoDto.</summary>
    private async Task<ArquivoDto> GravarAsync(Competencia competencia, string nome, string prefixo, byte[] conteudo, CancellationToken ct)
    {
        var agora = tempo.GetUtcNow();
        var anteriores = await db.ArquivosImportados
            .Where(a => a.CompetenciaId == competencia.Id && a.Tipo == TipoArquivo.SaidaGerada && a.NomeOriginal.StartsWith(prefixo))
            .ToListAsync(ct);
        foreach (var anterior in anteriores)
        {
            anterior.Vigente = false;
        }

        var arquivo = new ArquivoImportado
        {
            CompetenciaId = competencia.Id,
            Tipo = TipoArquivo.SaidaGerada,
            NomeOriginal = nome,
            TamanhoBytes = conteudo.Length,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(conteudo)),
            Versao = anteriores.Count == 0 ? 1 : anteriores.Max(a => a.Versao) + 1,
            Vigente = true,
            EnviadoPorId = UsuarioId,
            EnviadoEm = agora,
        };
        arquivo.CaminhoStorage = $"{competencia.ContratoId}/{competencia.Id}/{arquivo.Id}.docx";
        await using (var fluxo = new MemoryStream(conteudo, writable: false))
        {
            await armazenamento.GravarAsync(arquivo.CaminhoStorage, fluxo, ct);
        }

        db.ArquivosImportados.Add(arquivo);
        await db.SaveChangesAsync(ct);
        var nomeUsuario = await db.Usuarios.AsNoTracking().Where(u => u.Id == UsuarioId).Select(u => u.Nome).SingleOrDefaultAsync(ct);
        return arquivo.ParaDto(nomeUsuario ?? "(usuário removido)", null);
    }

    /// <summary>O modelo do ofício, se existir (configurado, ou <see cref="ModeloPadrao"/> na pasta da API ou na raiz do repositório).</summary>
    private async Task<byte[]?> ModeloAsync(CancellationToken ct)
    {
        var configurado = configuracao[ChaveModelo];
        var raiz = ambiente.ContentRootPath;
        var candidatos = string.IsNullOrWhiteSpace(configurado)
            ? [Path.Combine(raiz, ModeloPadrao), Path.GetFullPath(Path.Combine(raiz, "..", "..", ModeloPadrao))]
            : new[] { Path.IsPathRooted(configurado) ? configurado : Path.Combine(raiz, configurado) };
        foreach (var caminho in candidatos)
        {
            if (System.IO.File.Exists(caminho))
            {
                return await System.IO.File.ReadAllBytesAsync(caminho, ct);
            }
        }

        return null;
    }
}
