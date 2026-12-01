using System.Text.Json;
using System.Text.Json.Serialization;

namespace MedicaoSollo.Domain.Competencias;

/// <summary>
/// Ações sobre a competência (docs/02 seções 2 e 3.4). No JSON são os códigos em kebab-case
/// ("iniciar-conferencia"); veja <see cref="AcaoCompetenciaJsonConverter"/>, que a API registra
/// ANTES do JsonStringEnumConverter global.
/// </summary>
public enum AcaoCompetencia
{
    Processar,
    Enviar,
    IniciarConferencia,
    EnviarSaneamento,
    Responder,
    ReabrirSaneamento,
    Fechar,
    AutorizarNf,
    RegistrarNotaFiscal,
    EncaminharSei,
}

/// <summary>Lê e grava <see cref="AcaoCompetencia"/> como o código do contrato.</summary>
public sealed class AcaoCompetenciaJsonConverter : JsonConverter<AcaoCompetencia>
{
    public override AcaoCompetencia Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var codigo = reader.GetString();
        foreach (var acao in Enum.GetValues<AcaoCompetencia>())
        {
            if (acao.ParaCodigo() == codigo)
            {
                return acao;
            }
        }

        throw new JsonException($"Ação '{codigo}' desconhecida.");
    }

    public override void Write(Utf8JsonWriter writer, AcaoCompetencia value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ParaCodigo());
}

public static class AcaoCompetenciaExtensions
{
    /// <summary>
    /// Código usado em <c>acoesPermitidas</c>. É o último segmento da rota
    /// <c>POST /competencias/{id}/{codigo}</c>, para o front montar a chamada direto.
    /// </summary>
    public static string ParaCodigo(this AcaoCompetencia acao) => acao switch
    {
        AcaoCompetencia.Processar => "processar",
        AcaoCompetencia.Enviar => "enviar",
        AcaoCompetencia.IniciarConferencia => "iniciar-conferencia",
        AcaoCompetencia.EnviarSaneamento => "enviar-saneamento",
        AcaoCompetencia.Responder => "responder",
        AcaoCompetencia.ReabrirSaneamento => "reabrir-saneamento",
        AcaoCompetencia.Fechar => "fechar",
        AcaoCompetencia.AutorizarNf => "autorizar-nf",
        AcaoCompetencia.RegistrarNotaFiscal => "nota-fiscal",
        AcaoCompetencia.EncaminharSei => "encaminhar-sei",
        _ => throw new ArgumentOutOfRangeException(nameof(acao), acao, null),
    };
}
