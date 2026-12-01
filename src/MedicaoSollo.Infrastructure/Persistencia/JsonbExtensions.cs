using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MedicaoSollo.Infrastructure.Persistencia;

/// <summary>
/// Grava um value object (ex.: ParametrosContrato) numa coluna jsonb, serializado com System.Text.Json.
/// Escolhi isto em vez de "owned types" porque os objetos são lidos e gravados sempre inteiros,
/// têm listas e dicionários, e o formato fica igual ao do DTO.
/// </summary>
internal static class JsonbExtensions
{
    private static readonly JsonSerializerOptions Opcoes = CriarOpcoes();

    public static PropertyBuilder<T> ComoJsonb<T>(this PropertyBuilder<T> builder)
        where T : class, new()
    {
        var conversor = new ValueConverter<T, string>(
            v => Serializar(v),
            s => Desserializar<T>(s));

        // O comparador permite ao EF detectar mudanças dentro do objeto (ex.: um item novo numa lista).
        var comparador = new ValueComparer<T>(
            (a, b) => Serializar(a) == Serializar(b),
            v => Serializar(v).GetHashCode(),
            v => Desserializar<T>(Serializar(v)));

        builder.HasConversion(conversor, comparador).HasColumnType("jsonb");
        return builder;
    }

    internal static string Serializar<T>(T? valor) where T : class =>
        valor is null ? "null" : JsonSerializer.Serialize(valor, Opcoes);

    internal static T Desserializar<T>(string json) where T : class, new() =>
        JsonSerializer.Deserialize<T>(json, Opcoes) ?? new T();

    private static JsonSerializerOptions CriarOpcoes()
    {
        var opcoes = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        opcoes.Converters.Add(new JsonStringEnumConverter());
        return opcoes;
    }
}
