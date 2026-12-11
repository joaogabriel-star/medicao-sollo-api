using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Api.Comum;

/// <summary>Texto do 400 de CPF (sem repetir o CPF digitado). Usado no <c>cadastrar-colaborador</c> e na admissão.</summary>
public static class MensagensCpf
{
    public static string Para(ProblemaCpf problema) => problema switch
    {
        ProblemaCpf.Tamanho => "Informe o CPF com 11 dígitos.",
        ProblemaCpf.TodosIguais => "CPF inválido: todos os dígitos são iguais.",
        _ => "CPF inválido: o dígito verificador não confere.",
    };
}
