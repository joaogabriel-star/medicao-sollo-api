namespace MedicaoSollo.Infrastructure.Importacao.Ponto;

// Fronteira entre as duas camadas do leitor do PDF de ponto (etapa 2, passo 4):
// 1. ExtratorPdfPonto (PdfPig) transforma o PDF nestas páginas de palavras posicionadas;
// 2. InterpretadorPonto (código puro) transforma as páginas em cartões, dias e páginas anexas.
// Os testes alimentam a camada 2 com estas páginas em JSON (fixtures com dados fictícios).

/// <summary>
/// Palavra do PDF com a posição em pontos (origem no canto inferior esquerdo, como no PDF).
/// <see cref="X"/> é a borda esquerda e <see cref="Y"/> a base. O texto já vem sem o "negrito" do Tirvu
/// (cada letra repetida 3 vezes).
/// </summary>
public sealed record PalavraPdf(string Texto, double X, double Y, double Largura, double Altura);

/// <summary>
/// Uma página. <see cref="PalavrasGiradas"/> guarda o texto que não é horizontal: no ponto da Tirvu é o carimbo
/// vertical da margem direita ("Arquivo assinado digitalmente por …"), que não pode se misturar à grade.
/// </summary>
public sealed record PaginaPdf(
    int Numero,
    double Largura,
    double Altura,
    IReadOnlyList<PalavraPdf> Palavras,
    IReadOnlyList<PalavraPdf> PalavrasGiradas);
