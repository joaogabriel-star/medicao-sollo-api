namespace MedicaoSollo.Domain.Comum;

/// <summary>Violação de uma regra de negócio. A API converte em ProblemDetails (422).</summary>
public class ExcecaoDominio(string mensagem) : Exception(mensagem);
