namespace MedicaoSollo.Api.Dtos;

/// <summary>Resposta paginada: { items, page, pageSize, total } (docs/02 seção 1).</summary>
public sealed record PaginaDto<T>(IReadOnlyList<T> Items, int Page, int PageSize, int Total);

public static class Paginacao
{
    public const int TamanhoPadrao = 50;
    public const int TamanhoMaximo = 200;

    public static (int Page, int PageSize) Normalizar(int? page, int? pageSize) =>
        (Math.Max(1, page ?? 1), Math.Clamp(pageSize ?? TamanhoPadrao, 1, TamanhoMaximo));
}
