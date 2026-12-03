using System.Text.Json;
using System.Text.Json.Serialization;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Domain.Contratos;

/// <summary>
/// Ações sobre o contrato (docs/02 v0.7, revisão de 03/12: <c>ContratoDto.acoesPermitidas</c>).
/// No JSON são códigos em kebab-case ("criar-competencia"); veja <see cref="AcaoContratoJsonConverter"/>,
/// que a API registra ANTES do JsonStringEnumConverter global.
/// </summary>
public enum AcaoContrato
{
    CriarCompetencia,
}

public static class AcaoContratoExtensions
{
    public static string ParaCodigo(this AcaoContrato acao) => acao switch
    {
        AcaoContrato.CriarCompetencia => "criar-competencia",
        _ => throw new ArgumentOutOfRangeException(nameof(acao), acao, null),
    };

    /// <summary>Ações que o perfil pode executar no contrato. O front mostra "Nova competência" só com "criar-competencia".</summary>
    public static IReadOnlyList<AcaoContrato> AcoesPermitidas(Perfil perfil, bool solloOperaEnvio) =>
        OperacaoEnvio.Permitida(perfil, solloOperaEnvio) ? [AcaoContrato.CriarCompetencia] : [];
}

/// <summary>Lê e grava <see cref="AcaoContrato"/> como o código do contrato.</summary>
public sealed class AcaoContratoJsonConverter : JsonConverter<AcaoContrato>
{
    public override AcaoContrato Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var codigo = reader.GetString();
        foreach (var acao in Enum.GetValues<AcaoContrato>())
        {
            if (acao.ParaCodigo() == codigo)
            {
                return acao;
            }
        }

        throw new JsonException($"Ação '{codigo}' desconhecida.");
    }

    public override void Write(Utf8JsonWriter writer, AcaoContrato value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ParaCodigo());
}
