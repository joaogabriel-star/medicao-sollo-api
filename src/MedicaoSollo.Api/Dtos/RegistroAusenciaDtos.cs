using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Domain.Ausencias;

namespace MedicaoSollo.Api.Dtos;

// D35 (docs/04 seção 4, M1): registro de ausência.

/// <param name="Fracao">1 ou 0.5.</param>
/// <param name="Arquivos">Os documentos (sem o e-mail de dispensa, que vem em <c>cobertura.dispensa</c>).</param>
/// <param name="RegistradoPor">Nome de quem registrou (como o <c>enviadoPor</c> do ArquivoDto).</param>
public sealed record RegistroAusenciaDto(
    Guid Id,
    ColaboradorRegistroDto Colaborador,
    DateOnly DataInicio,
    DateOnly DataFim,
    decimal Fracao,
    TipoDocumentoAusencia TipoDocumento,
    IReadOnlyList<ArquivoRegistroDto> Arquivos,
    CoberturaRegistroDto Cobertura,
    string? Observacao,
    StatusRegistroAusencia Status,
    IReadOnlyList<AcaoRegistroAusencia> AcoesPermitidas,
    string RegistradoPor,
    DateTimeOffset RegistradoEm);

/// <param name="Matricula">A atual; null se não houver.</param>
/// <param name="Cargo">O cargo atual do cadastro; null se não houver.</param>
/// <param name="Cargo">Só o nome do cargo atual (docs/04 seção 4: <c>string | null</c>).</param>
public sealed record ColaboradorRegistroDto(Guid Id, string Nome, string? Matricula, string? Cargo);

public sealed record ArquivoRegistroDto(Guid Id, string Nome, long Tamanho);

public sealed record PessoaRefDto(Guid Id, string Nome);

public sealed record DispensaRegistroDto(Guid ArquivoId);

/// <summary>
/// docs/04: <c>{ houve: true, substituto: { id, nome } }</c> ou <c>{ houve: false, dispensa: { arquivoId } | null }</c>.
/// O conversor escreve só o campo do caso (o outro não aparece no JSON).
/// </summary>
[JsonConverter(typeof(ConversorCoberturaRegistro))]
public sealed record CoberturaRegistroDto(bool Houve, PessoaRefDto? Substituto, DispensaRegistroDto? Dispensa)
{
    public static CoberturaRegistroDto Com(PessoaRefDto substituto) => new(true, substituto, null);

    public static CoberturaRegistroDto Sem(DispensaRegistroDto? dispensa) => new(false, null, dispensa);
}

public sealed class ConversorCoberturaRegistro : JsonConverter<CoberturaRegistroDto>
{
    public override CoberturaRegistroDto Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var documento = JsonDocument.ParseValue(ref reader);
        var raiz = documento.RootElement;
        var houve = Propriedade(raiz, "houve") is { ValueKind: JsonValueKind.True };
        if (houve)
        {
            var substituto = Propriedade(raiz, "substituto")?.Deserialize<PessoaRefDto>(options);
            return new CoberturaRegistroDto(true, substituto, null);
        }

        var dispensa = Propriedade(raiz, "dispensa") is { ValueKind: JsonValueKind.Object } d ? d.Deserialize<DispensaRegistroDto>(options) : null;
        return CoberturaRegistroDto.Sem(dispensa);
    }

    public override void Write(Utf8JsonWriter writer, CoberturaRegistroDto value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteBoolean(Nome("houve", options), value.Houve);
        if (value.Houve)
        {
            writer.WritePropertyName(Nome("substituto", options));
            JsonSerializer.Serialize(writer, value.Substituto, options);
        }
        else
        {
            writer.WritePropertyName(Nome("dispensa", options));
            JsonSerializer.Serialize(writer, value.Dispensa, options);
        }

        writer.WriteEndObject();
    }

    private static string Nome(string nome, JsonSerializerOptions options) => options.PropertyNamingPolicy?.ConvertName(nome) ?? nome;

    private static JsonElement? Propriedade(JsonElement raiz, string nome)
    {
        foreach (var p in raiz.EnumerateObject())
        {
            if (string.Equals(p.Name, nome, StringComparison.OrdinalIgnoreCase))
            {
                return p.Value;
            }
        }

        return null;
    }
}
