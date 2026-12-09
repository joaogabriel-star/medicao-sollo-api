using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Tests.Dominio;

/// <summary>
/// Etapa 3c, passo 3 (docs/02 3.5-A, <c>cadastrar-colaborador</c>): o CPF digitado precisa de 11 dígitos, não pode ter
/// todos iguais e precisa dos dígitos verificadores certos. CPFs gerados por <see cref="CpfFicticio"/> (fictícios).
/// </summary>
public sealed class CpfTests
{
    [Theory]
    [InlineData("901234567")]
    [InlineData("100200300")]
    [InlineData("555444333")]
    [InlineData("000000001")]
    public void Cpf_ficticio_com_digito_certo_e_aceito_com_ou_sem_pontuacao(string nove)
    {
        var cpf = CpfFicticio.Gerar(nove);

        Cpf.Validar(cpf).ShouldBe(ProblemaCpf.Nenhum);
        Cpf.Validar(CpfFicticio.SoDigitos(cpf)).ShouldBe(ProblemaCpf.Nenhum);
        Cpf.Validar($" {cpf} ").ShouldBe(ProblemaCpf.Nenhum);
    }

    [Theory]
    [InlineData("901234567")]
    [InlineData("100200300")]
    public void Digito_verificador_errado_e_recusado(string nove)
    {
        Cpf.Validar(CpfFicticio.ComDigitoErrado(CpfFicticio.Gerar(nove))).ShouldBe(ProblemaCpf.DigitoVerificador);
    }

    [Fact]
    public void Primeiro_digito_verificador_errado_tambem_e_recusado()
    {
        var digitos = CpfFicticio.SoDigitos(CpfFicticio.Gerar("901234567"));
        var trocado = digitos[..9] + (char)('0' + (digitos[9] - '0' + 1) % 10) + digitos[10];

        Cpf.Validar(trocado).ShouldBe(ProblemaCpf.DigitoVerificador);
    }

    [Theory]
    [InlineData("00000000000")]
    [InlineData("111.111.111-11")] // tem os dígitos verificadores "certos", mas é recusado
    [InlineData("99999999999")]
    public void Todos_os_digitos_iguais_e_recusado(string cpf)
    {
        Cpf.Validar(cpf).ShouldBe(ProblemaCpf.TodosIguais);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234567890")]      // 10 dígitos
    [InlineData("123456789012")]    // 12 dígitos
    [InlineData("123.456.789-0X")]  // letra
    [InlineData("123/456/789-01")]  // separador que não é pontuação de CPF
    public void Tamanho_ou_caractere_invalido_e_recusado(string? cpf)
    {
        Cpf.Validar(cpf).ShouldBe(ProblemaCpf.Tamanho);
    }

    [Fact]
    public void Formata_e_extrai_digitos()
    {
        var cpf = CpfFicticio.Gerar("901234567");
        var digitos = Cpf.Digitos(cpf);

        digitos.Length.ShouldBe(11);
        Cpf.Formatar(digitos).ShouldBe(cpf);
        Cpf.Mascarar(cpf).ShouldEndWith("XX");
    }
}
