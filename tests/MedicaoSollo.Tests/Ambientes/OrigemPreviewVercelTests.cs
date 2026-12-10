using MedicaoSollo.Infrastructure.Ambientes;

namespace MedicaoSollo.Tests.Ambientes;

/// <summary>D33: o CORS aceita só o link fixo do preview de branch do front deste projeto, com o padrão exato.</summary>
public class OrigemPreviewVercelTests
{
    [Theory]
    [InlineData("https://medicao-sollo-web-git-feat-3c-c-joaogabriel-stars-projects.vercel.app")]
    [InlineData("https://medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app")]
    [InlineData("https://medicao-sollo-web-git-x1-joaogabriel-stars-projects.vercel.app")]
    public void Aceita_o_preview_de_branch_do_projeto(string origem) =>
        OrigemPreviewVercel.Aceita(origem).ShouldBeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app")]           // http
    [InlineData("https://medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app/")]         // barra no fim
    [InlineData("https://medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app:443")]      // porta
    [InlineData("https://medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app/x")]        // caminho
    [InlineData("https://medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app\n")]        // quebra de linha
    [InlineData("https://medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app.exemplo")]  // outro domínio
    [InlineData("https://x.medicao-sollo-web-git-main-joaogabriel-stars-projects.vercel.app")]        // subdomínio
    [InlineData("https://medicao-sollo-web-git--joaogabriel-stars-projects.vercel.app")]              // branch vazio
    [InlineData("https://medicao-sollo-web-git-a--b-joaogabriel-stars-projects.vercel.app")]          // hífen duplo
    [InlineData("https://medicao-sollo-web-git-Main-joaogabriel-stars-projects.vercel.app")]          // maiúscula
    [InlineData("https://medicao-sollo-web-git-a.b-joaogabriel-stars-projects.vercel.app")]           // ponto no branch
    [InlineData("https://medicao-sollo-web-joaogabriel-stars-projects.vercel.app")]                   // sem "-git-"
    [InlineData("https://outro-web-git-main-joaogabriel-stars-projects.vercel.app")]                  // outro projeto
    [InlineData("https://medicao-sollo-web-git-main-outra-equipe.vercel.app")]                        // outra equipe
    [InlineData("https://medicao-sollo-web.vercel.app")]                                              // produção do front: vem de Cors:Origins
    [InlineData("https://*.vercel.app")]
    public void Recusa_qualquer_outra_origem(string? origem) =>
        OrigemPreviewVercel.Aceita(origem).ShouldBeFalse();
}
