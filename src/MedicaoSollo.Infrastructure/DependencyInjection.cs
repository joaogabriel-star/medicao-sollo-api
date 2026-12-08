using System.Text;
using MedicaoSollo.Domain.Usuarios;
using MedicaoSollo.Infrastructure.Ambientes;
using MedicaoSollo.Infrastructure.Armazenamento;
using MedicaoSollo.Infrastructure.Importacao.Processador;
using MedicaoSollo.Infrastructure.Persistencia;
using MedicaoSollo.Infrastructure.Seed;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace MedicaoSollo.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfraestrutura(this IServiceCollection services)
    {
        // A connection string é lida só quando o DbContext é criado (não na inicialização),
        // para que testes e ferramentas possam sobrescrevê-la. TravasBanco escolhe a do ambiente
        // (Producao → só ConnectionStrings:Producao; demais → Default) e recusa o banco do outro ambiente (D31).
        services.AddDbContext<MedicaoSolloDbContext>((sp, options) =>
        {
            var producao = AmbienteProducao.EhProducao(sp.GetRequiredService<IHostEnvironment>().EnvironmentName);
            options.UseNpgsql(TravasBanco.ConnectionString(sp.GetRequiredService<IConfiguration>(), producao));
        });

        // Armazenamento de arquivos (D23). Validado na subida da API (não no modo "seed").
        services.AddOptions<OpcoesArmazenamento>()
            .BindConfiguration(OpcoesArmazenamento.Secao)
            .Validate(
                o => !string.IsNullOrWhiteSpace(o.Pasta),
                "Armazenamento:Pasta não configurada. Use 'dotnet user-secrets set \"Armazenamento:Pasta\" \"C:\\...\"' " +
                "(uma pasta fora do repositório) ou a variável Armazenamento__Pasta.")
            .Validate(
                o => Encoding.UTF8.GetByteCount(o.ChaveUrl ?? string.Empty) >= OpcoesArmazenamento.TamanhoMinimoChaveBytes,
                $"Armazenamento:ChaveUrl precisa ter ao menos {OpcoesArmazenamento.TamanhoMinimoChaveBytes} bytes. " +
                "Configure com 'dotnet user-secrets set \"Armazenamento:ChaveUrl\" \"...\"' ou a variável Armazenamento__ChaveUrl.")
            .Validate(o => o.ValidadeUrlMinutos is > 0 and <= 60, "Armazenamento:ValidadeUrlMinutos deve estar entre 1 e 60.")
            .ValidateOnStart();
        services.AddSingleton<IArmazenamentoArquivos, PastaLocalArmazenamento>();

        // Processamento da competência (docs/02 seção 3.6, passos 1 a 3 na etapa 2).
        services.AddScoped<ILeitorArquivosProcessamento, LeitorArquivosArmazenados>();
        services.AddScoped<ProcessadorCompetencia>();

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPasswordHasher<Usuario>, PasswordHasher<Usuario>>();
        services.AddScoped<SeedInicial>();
        services.AddScoped<CadastroUsuarioProducao>();
        services.AddScoped<RedefinicaoSenha>();
        return services;
    }
}
