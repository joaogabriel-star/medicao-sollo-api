using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Domain.Ausencias;

namespace MedicaoSollo.Api.Dtos;

// D35 (docs/04 seção 4, M1): registro de ausência.

/// <param name="Fracao">1 ou 0.5.</param>
/// <param name="Arquivos">Os documentos (sem o e-mail de dispensa, que vem em <c>cobertura.dispensa</c>).</param>
/// <param name="RegistradoPor">Nome de quem registrou (como o <c>enviadoPor</c> do ArquivoDto).</param>
/// <param name="MotivoDevolucao">
/// 4-E, decisão (f) de 15/12: o motivo da fiscalização enquanto o registro está <c>Devolvido</c>; null nos outros status.
/// </param>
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
    DateTimeOffset RegistradoEm,
    string? MotivoDevolucao);

/// <param name="Matricula">A atual; null se não houver.</param>
/// <param name="Cargo">O cargo atual do cadastro; null se não houver.</param>
/// <param name="Cargo">Só o nome do cargo atual (docs/04 seção 4: <c>string | null</c>).</param>
public sealed record ColaboradorRegistroDto(Guid Id, string Nome, string? Matricula, string? Cargo);

public sealed record ArquivoRegistroDto(Guid Id, string Nome, long Tamanho);

public sealed record PessoaRefDto(Guid Id, string Nome);

public sealed record DispensaRegistroDto(Guid ArquivoId);

/// <summary>docs/04 4-C: quem cobriu sem estar na lista de colaboradores.</summary>
public sealed record SubstitutoExternoDto(string Nome, string? Funcao);

/// <summary>
/// docs/04: <c>{ houve: true, substituto: { id, nome } | null, substitutoExterno: { nome, funcao } | null }</c> ou
/// <c>{ houve: false, dispensa: { arquivoId } | null }</c>. O conversor escreve só os campos do caso. 4-C (14/12):
/// <c>substitutoExterno</c> e <c>arquivoPonto</c> (ponto de quem cobriu) só entram no caso <c>houve: true</c>, para o
/// JSON do <c>houve: false</c> ficar igual ao de antes.
/// </summary>
[JsonConverter(typeof(ConversorCoberturaRegistro))]
public sealed record CoberturaRegistroDto(
    bool Houve,
    PessoaRefDto? Substituto,
    DispensaRegistroDto? Dispensa,
    SubstitutoExternoDto? SubstitutoExterno = null,
    ArquivoRegistroDto? ArquivoPonto = null)
{
    public static CoberturaRegistroDto Com(PessoaRefDto substituto) => new(true, substituto, null);

    public static CoberturaRegistroDto Externo(SubstitutoExternoDto externo) => new(true, null, null, externo);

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
            var substituto = Propriedade(raiz, "substituto") is { ValueKind: JsonValueKind.Object } s ? s.Deserialize<PessoaRefDto>(options) : null;
            var externo = Propriedade(raiz, "substitutoExterno") is { ValueKind: JsonValueKind.Object } e
                ? e.Deserialize<SubstitutoExternoDto>(options)
                : null;
            var ponto = Propriedade(raiz, "arquivoPonto") is { ValueKind: JsonValueKind.Object } p
                ? p.Deserialize<ArquivoRegistroDto>(options)
                : null;
            return new CoberturaRegistroDto(true, substituto, null, externo, ponto);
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
            writer.WritePropertyName(Nome("substitutoExterno", options));
            JsonSerializer.Serialize(writer, value.SubstitutoExterno, options);
            writer.WritePropertyName(Nome("arquivoPonto", options));
            JsonSerializer.Serialize(writer, value.ArquivoPonto, options);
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
