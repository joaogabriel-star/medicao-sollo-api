using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MedicaoSollo.Infrastructure.Ambientes;

/// <summary>
/// Confere o marcador "ambiente" do banco (D31). É a trava definitiva: mesmo com a connection string errada, um banco de
/// produção nunca é aberto fora do perfil Producao, e Producao nunca abre um banco de dev.
/// </summary>
public static class TravasMarcador
{
    /// <summary>Ao subir a API. <paramref name="marcador"/> null = banco sem marcador.</summary>
    public static void Verificar(bool producao, string? marcador)
    {
        if (producao)
        {
            if (marcador is null)
            {
                throw new TravaAmbienteException(
                    "Este banco não tem o marcador de ambiente. Rode antes o seed de produção " +
                    "(dotnet run --project src/MedicaoSollo.Api --launch-profile Producao -- seed).");
            }

            if (marcador != AmbienteProducao.MarcadorProducao)
            {
                throw new TravaAmbienteException(
                    $"Este banco está marcado como '{marcador}', não '{AmbienteProducao.MarcadorProducao}'. O perfil Producao só abre o banco de produção.");
            }

            return;
        }

        if (marcador == AmbienteProducao.MarcadorProducao)
        {
            throw new TravaAmbienteException(
                "Este banco está marcado como 'producao' (dados reais). Fora do perfil Producao a API não o abre.");
        }

        if (marcador is not null && marcador != AmbienteProducao.MarcadorDev)
        {
            throw new TravaAmbienteException($"Marcador de ambiente desconhecido: '{marcador}'.");
        }

        // Sem marcador fora de produção: banco de dev ainda não semeado nesta versão, ou banco de testes recém-criado.
    }

    /// <summary>Antes do seed: banco sem marcador é banco novo (o seed grava o do ambiente); com marcador, vale a regra de subir.</summary>
    public static void VerificarAntesDoSeed(bool producao, string? marcador)
    {
        if (marcador is not null)
        {
            Verificar(producao, marcador);
        }
    }

    /// <summary>
    /// Lê o marcador. Banco sem a tabela (novo, ou antes da migration que a cria) conta como "sem marcador".
    /// Pergunta antes se a tabela existe, para um banco novo não gerar erro assustador no log.
    /// </summary>
    public static async Task<string?> LerAsync(MedicaoSolloDbContext db, CancellationToken ct = default)
    {
        var existe = await db.Database.SqlQueryRaw<bool>(
                "SELECT EXISTS (SELECT 1 FROM information_schema.tables " +
                "WHERE table_schema = current_schema() AND table_name = 'marcador_ambiente') AS \"Value\"")
            .SingleAsync(ct);
        if (!existe)
        {
            return null;
        }

        try
        {
            return await db.MarcadoresAmbiente.AsNoTracking()
                .Where(m => m.Chave == MarcadorAmbiente.ChaveUnica)
                .Select(m => m.Ambiente)
                .SingleOrDefaultAsync(ct);
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UndefinedTable)
        {
            return null; // a tabela sumiu entre as duas consultas (schema recriado): sem marcador.
        }
    }

    /// <summary>Grava o marcador se ainda não existe. Nunca troca um existente.</summary>
    public static async Task GravarSeAusenteAsync(MedicaoSolloDbContext db, bool producao, TimeProvider tempo, CancellationToken ct = default)
    {
        if (await LerAsync(db, ct) is not null)
        {
            return;
        }

        db.MarcadoresAmbiente.Add(new MarcadorAmbiente(AmbienteProducao.Marcador(producao), tempo.GetUtcNow()));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ao subir: o marcador e, em Producao, nenhum usuário de teste (<see cref="TravasProducao.ExigirSemUsuariosDeTesteAsync"/>).</summary>
    public static async Task VerificarAoSubirAsync(IServiceProvider services, bool producao, CancellationToken ct = default)
    {
        await using var escopo = services.CreateAsyncScope();
        var db = escopo.ServiceProvider.GetRequiredService<MedicaoSolloDbContext>();
        Verificar(producao, await LerAsync(db, ct));

        if (producao)
        {
            await TravasProducao.ExigirSemUsuariosDeTesteAsync(db, ct);
        }
    }
}
