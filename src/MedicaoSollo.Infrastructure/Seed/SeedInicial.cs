using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.PontoExcel;
using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Importacao.PontoExcel;
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MedicaoSollo.Infrastructure.Seed;

/// <summary>
/// Seed dos cadastros. Idempotente: procura cada item pela chave natural
/// (número do contrato, nome do cargo, e-mail) e só cria o que falta.
/// Nunca sobrescreve o que já existe (parâmetros, valores e senhas editados ficam como estão).
/// </summary>
public sealed class SeedInicial(
    MedicaoSolloDbContext db,
    IPasswordHasher<Usuario> hasher,
    TimeProvider tempo,
    ILogger<SeedInicial> logger)
{
    public const int TamanhoMinimoSenha = 8;

    public async Task ExecutarAsync(string? senhaPadrao, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(senhaPadrao) || senhaPadrao.Length < TamanhoMinimoSenha)
        {
            throw new InvalidOperationException(
                $"Defina SEED_DEFAULT_PASSWORD (mínimo de {TamanhoMinimoSenha} caracteres) por variável de ambiente ou dotnet user-secrets.");
        }

        var contrato = await GarantirContratoAsync(ct);
        var cargos = await GarantirCargosAsync(contrato, ct);
        GarantirParametros(contrato, cargos);
        await GarantirTraducoesPontoAsync(contrato, ct);
        await GarantirUsuariosAsync(contrato, senhaPadrao, ct);

        var alteracoes = await db.SaveChangesAsync(ct);
        logger.LogInformation("Seed concluído: {Alteracoes} registro(s) gravado(s).", alteracoes);
    }

    /// <summary>
    /// Seed de produção (D31): só contrato, cargos e parâmetros. Nenhum usuário de teste (@teste.local) e nenhuma senha
    /// padrão: os usuários nomeados vêm do arquivo local, por <see cref="CadastroUsuarioProducao"/>, com a senha digitada na hora.
    /// </summary>
    public async Task ExecutarProducaoAsync(CancellationToken ct = default)
    {
        var contrato = await GarantirContratoAsync(ct);
        var cargos = await GarantirCargosAsync(contrato, ct);
        GarantirParametros(contrato, cargos);
        await GarantirTraducoesPontoAsync(contrato, ct);

        var alteracoes = await db.SaveChangesAsync(ct);
        logger.LogInformation("Seed de produção concluído: {Alteracoes} registro(s) gravado(s).", alteracoes);
    }

    private async Task<Contrato> GarantirContratoAsync(CancellationToken ct)
    {
        var contrato = await db.Contratos.SingleOrDefaultAsync(c => c.Numero == DadosSeed.NumeroContrato, ct);
        if (contrato is not null)
        {
            return contrato;
        }

        contrato = new Contrato(
            DadosSeed.NumeroContrato,
            DadosSeed.Contratante,
            DadosSeed.Contratada,
            DadosSeed.CnpjContratada,
            DadosSeed.Objeto,
            DadosSeed.VigenciaContratoInicio,
            DadosSeed.VigenciaContratoFim);
        db.Contratos.Add(contrato);
        logger.LogInformation("Seed: contrato {Numero} criado.", contrato.Numero);
        return contrato;
    }

    private async Task<List<Cargo>> GarantirCargosAsync(Contrato contrato, CancellationToken ct)
    {
        var existentes = await db.Cargos
            .Include(c => c.Valores)
            .Where(c => c.ContratoId == contrato.Id)
            .ToListAsync(ct);

        var resultado = new List<Cargo>();
        foreach (var dados in DadosSeed.Cargos)
        {
            var cargo = existentes.SingleOrDefault(c => c.Nome == dados.Nome);
            if (cargo is null)
            {
                cargo = new Cargo(contrato.Id, dados.Nome, dados.Aliases, dados.Requisitos);
                db.Cargos.Add(cargo);
                logger.LogInformation("Seed: cargo {Cargo} criado.", cargo.Nome);
            }

            if (cargo.Valores.Count == 0)
            {
                cargo.DefinirNovaVigencia(dados.ValorPosto, dados.Remuneracao, dados.VaDia, DadosSeed.InicioVigenciaValores);
            }

            // docs/04 4-H (16/12): o VA por dia do cargo, só se ainda não foi informado (o Admin edita depois).
            if (cargo.VaDiaContrato is null)
            {
                cargo.DefinirVaDiaContrato(dados.VaDia);
                logger.LogInformation("Seed: VA por dia do cargo {Cargo} preenchido.", cargo.Nome);
            }

            resultado.Add(cargo);
        }

        return resultado;
    }

    private void GarantirParametros(Contrato contrato, List<Cargo> cargos)
    {
        // Só preenche se o contrato ainda não tem parâmetros (contrato novo).
        if (contrato.Parametros.ImrFaixas.Count > 0)
        {
            AtualizarImrAntigo(contrato);
            return;
        }

        var semCoberturaFerias = DadosSeed.Cargos
            .Where(d => d.SemCoberturaNasFerias)
            .Select(d => cargos.Single(c => c.Nome == d.Nome).Id);

        contrato.AtualizarParametros(DadosSeed.ParametrosPadrao(semCoberturaFerias));
    }

    /// <summary>
    /// Exceção única à regra "nunca sobrescreve" (etapa 3a, 07/12): parâmetros gravados com o IMR antigo
    /// (menos de 12 indicadores, antes da D29) recebem os pontos e as faixas do modelo oficial. O resto fica como está.
    /// Parâmetros já no modelo novo (inclusive editados pelo gestor) não são tocados.
    /// </summary>
    private void AtualizarImrAntigo(Contrato contrato)
    {
        if (DadosSeed.ComImrDoModeloOficial(contrato.Parametros) is not { } atualizados)
        {
            return;
        }

        contrato.AtualizarParametros(atualizados);
        logger.LogInformation("Seed: IMR do contrato {Numero} atualizado para o modelo oficial (D29).", contrato.Numero);
    }

    /// <summary>
    /// docs/04 4-D bis, regra 5 (completar aprovado em 15/12): seed da tabela de traduções do ponto
    /// (<see cref="TraducaoOcorrenciaPonto.FaltandoNoSeed"/>). Contrato sem nenhuma tradução recebe o seed inteiro; com a
    /// lista exatamente igual à do seed antigo (só "Folga Escala" → Folga, como a produção ficou na M3-a), recebe os
    /// textos que faltam. Qualquer outra lista é do Admin (PUT substitui tudo) e o seed não a toca. Quando grava algo,
    /// recalcula a situação dos dias já importados (o SaveChanges do seed grava tudo junto). O log leva só contagens.
    /// </summary>
    private async Task GarantirTraducoesPontoAsync(Contrato contrato, CancellationToken ct)
    {
        var existentes = await db.TraducoesOcorrenciaPonto.Where(t => t.ContratoId == contrato.Id).ToListAsync(ct);
        var faltando = TraducaoOcorrenciaPonto.FaltandoNoSeed(existentes);
        if (faltando.Count == 0)
        {
            return;
        }

        var novas = faltando.Select(s => new TraducaoOcorrenciaPonto(contrato.Id, s.Texto, s.Tipo)).ToList();
        db.TraducoesOcorrenciaPonto.AddRange(novas);
        var reclassificados = await ReclassificacaoPonto.ReclassificarAsync(
            db, contrato.Id, ClassificacaoDiaPonto.Indice(existentes.Concat(novas)), ct);
        logger.LogInformation(
            "Seed: {Quantidade} traduções do ponto do contrato {Numero} criadas ({Existentes} já existiam); {Dias} dias reclassificados.",
            novas.Count, contrato.Numero, existentes.Count, reclassificados);
    }

    private async Task GarantirUsuariosAsync(Contrato contrato, string senhaPadrao, CancellationToken ct)
    {
        var emails = DadosSeed.Usuarios.Select(u => u.Email).ToList();
        var existentes = await db.Usuarios
            .Include(u => u.Contratos)
            .Where(u => emails.Contains(u.Email))
            .ToListAsync(ct);

        foreach (var dados in DadosSeed.Usuarios)
        {
            var usuario = existentes.SingleOrDefault(u => u.Email == dados.Email);
            if (usuario is null)
            {
                usuario = new Usuario(dados.Nome, dados.Email, dados.Perfil, tempo.GetUtcNow());
                usuario.DefinirSenhaHash(hasher.HashPassword(usuario, senhaPadrao));
                db.Usuarios.Add(usuario);
                logger.LogInformation("Seed: usuário {Email} criado.", usuario.Email);
            }

            usuario.ConcederAcesso(contrato.Id);
        }
    }
}
