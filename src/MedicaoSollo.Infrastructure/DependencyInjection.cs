using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MedicaoSollo.Infrastructure;

public static class DependencyInjection
{
    public const string NomeConnectionString = "Default";

    public static IServiceCollection AddInfraestrutura(this IServiceCollection services)
    {
        // A connection string é lida só quando o DbContext é criado (não na inicialização),
        // para que testes e ferramentas possam sobrescrevê-la.
        services.AddDbContext<MedicaoSolloDbContext>((sp, options) =>
        {
            var connectionString = sp.GetRequiredService<IConfiguration>().GetConnectionString(NomeConnectionString);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "Connection string 'Default' não configurada. Use 'dotnet user-secrets set \"ConnectionStrings:Default\" \"...\"' " +
                    "ou a variável de ambiente ConnectionStrings__Default.");
            }

            options.UseNpgsql(connectionString);
        });

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
        services.AddScoped<SeedInicial>();
        return services;
    }
}
