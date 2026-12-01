namespace MedicaoSollo.Api.Comum;

public static class Datas
{
    /// <summary>Brasília não tem horário de verão desde 2019: UTC−3 fixo.</summary>
    public static readonly TimeSpan FusoBrasilia = TimeSpan.FromHours(-3);

    public static DateOnly HojeEmBrasilia(this TimeProvider tempo) =>
        DateOnly.FromDateTime(tempo.GetUtcNow().ToOffset(FusoBrasilia).DateTime);

    /// <summary>Início do dia em Brasília, convertido para UTC (o Npgsql só grava DateTimeOffset em UTC).</summary>
    public static DateTimeOffset InicioDoDiaUtc(DateOnly dia) =>
        new DateTimeOffset(dia.ToDateTime(TimeOnly.MinValue), FusoBrasilia).ToUniversalTime();
}
