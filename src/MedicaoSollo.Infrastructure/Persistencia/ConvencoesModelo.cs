using System.Text;
using MedicaoSollo.Domain.Comum;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace MedicaoSollo.Infrastructure.Persistencia;

internal static class ConvencoesModelo
{
    public const int PrecisaoPadrao = 18;
    public const int EscalaDinheiro = 2;
    public const int TamanhoEnum = 40;

    /// <summary>
    /// 1. Ids gerados no código (UUID v7): o EF não deve tratá-los como gerados pelo banco.
    ///    Sem isso, uma entidade nova adicionada a uma coleção de uma entidade já rastreada
    ///    seria tratada como existente (UPDATE em vez de INSERT).
    /// 2. decimal(18,2) para todo decimal sem precisão explícita (dinheiro). Os intermediários
    ///    declaram HasPrecision(18, 6) na configuração e não são tocados aqui.
    /// 3. Enums gravados como texto ("EmSaneamento", não 3), inclusive os anuláveis.
    /// 4. snake_case em tabelas, colunas, chaves, FKs e índices.
    /// </summary>
    public static void AplicarConvencoesDoProjeto(this ModelBuilder modelBuilder)
    {
        foreach (var entidade in modelBuilder.Model.GetEntityTypes())
        {
            var id = entidade.FindProperty(nameof(EntidadeBase.Id));
            if (id is not null && id.ClrType == typeof(Guid))
            {
                id.ValueGenerated = ValueGenerated.Never;
            }

            entidade.SetTableName(ParaSnakeCase(entidade.ClrType.Name));

            foreach (var propriedade in entidade.GetProperties())
            {
                var tipo = Nullable.GetUnderlyingType(propriedade.ClrType) ?? propriedade.ClrType;

                if (tipo == typeof(decimal) && propriedade.GetPrecision() is null)
                {
                    propriedade.SetPrecision(PrecisaoPadrao);
                    propriedade.SetScale(EscalaDinheiro);
                }

                if (tipo.IsEnum)
                {
                    propriedade.SetProviderClrType(typeof(string));
                    propriedade.SetMaxLength(TamanhoEnum);
                }

                propriedade.SetColumnName(ParaSnakeCase(propriedade.Name));
            }
        }

        // Nomes de chaves, FKs e índices dependem dos nomes de tabela e coluna, por isso numa segunda passada.
        foreach (var entidade in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var chave in entidade.GetKeys())
            {
                var nome = chave.GetName();
                if (nome is not null)
                {
                    chave.SetName(ParaSnakeCase(nome));
                }
            }

            foreach (var fk in entidade.GetForeignKeys())
            {
                var nome = fk.GetConstraintName();
                if (nome is not null)
                {
                    fk.SetConstraintName(ParaSnakeCase(nome));
                }
            }

            foreach (var indice in entidade.GetIndexes())
            {
                var nome = indice.GetDatabaseName();
                if (nome is not null)
                {
                    indice.SetDatabaseName(ParaSnakeCase(nome));
                }
            }
        }
    }

    /// <summary>"ValorCargo" → "valor_cargo"; "PK_ValorCargo" → "pk_valor_cargo"; "Sha256" → "sha256".</summary>
    internal static string ParaSnakeCase(string nome)
    {
        if (string.IsNullOrEmpty(nome))
        {
            return nome;
        }

        var sb = new StringBuilder(nome.Length + 8);
        for (var i = 0; i < nome.Length; i++)
        {
            var c = nome[i];
            if (char.IsUpper(c))
            {
                var anterior = i > 0 ? nome[i - 1] : '\0';
                var proximo = i + 1 < nome.Length ? nome[i + 1] : '\0';
                var inicioDePalavra = i > 0 && anterior != '_' &&
                    (char.IsLower(anterior) || char.IsDigit(anterior) || (char.IsUpper(anterior) && char.IsLower(proximo)));

                if (inicioDePalavra)
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
