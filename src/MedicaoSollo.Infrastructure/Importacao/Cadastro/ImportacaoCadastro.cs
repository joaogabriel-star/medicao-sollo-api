using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Infrastructure.Importacao.Cadastro;

/// <summary>Linha da planilha que não achou ninguém no cadastro (ou achou mais de um). Vai para o <c>semCpf</c>.</summary>
public sealed record LinhaSemCadastro(int Linha, string NomeNaPlanilha, string? Matricula, string? Cargo);

/// <summary>Um colaborador que mudou, com os NOMES dos campos alterados (para o log; nunca os valores).</summary>
public sealed record ColaboradorAtualizado(Colaborador Colaborador, int Linha, IReadOnlyList<string> Campos);

public sealed record ResultadoImportacaoCadastro(
    IReadOnlyList<ColaboradorAtualizado> Atualizados,
    IReadOnlyList<LinhaSemCadastro> SemCadastro,
    IReadOnlyList<Colaborador> AusentesDaPlanilha);

/// <summary>
/// D35 (docs/04 seção 4, <c>POST /colaboradores/importar-planilha</c>): a planilha da Sollo (layout D18) não tem CPF,
/// então só ATUALIZA quem já existe e nunca cria ninguém (decisão da coordenação, opção b). Puro: altera as entidades
/// recebidas e devolve o que mudou; quem chama grava.
/// <list type="bullet">
/// <item>Quem é: primeiro a matrícula (atual ou do histórico); sem matrícula ou sem resultado único, o nome (do cadastro
/// ou alternativo confirmado, sem acento e sem pontuação). Mais de um candidato = ninguém (não adivinha).</item>
/// <item>Duas linhas no mesmo colaborador: vale a primeira; a outra vai para o <c>semCpf</c> para alguém olhar.</item>
/// <item>O que muda: cargo (pelo nome ou apelido do cargo; não reconhecido = mantém), matrícula (vira a atual, sem
/// apagar o histórico), admissão e demissão. Célula vazia NÃO apaga o que o cadastro tem. Se a combinação ficar com a
/// demissão antes da admissão, as duas datas ficam como estavam.</item>
/// <item>Nome não muda (a planilha costuma abreviar o último sobrenome).</item>
/// <item>Ausentes da planilha = ativos hoje que nenhuma linha achou. Ninguém é desligado automaticamente.</item>
/// </list>
/// </summary>
public static class ImportacaoCadastro
{
    public static ResultadoImportacaoCadastro Aplicar(
        IReadOnlyList<LinhaPlanilhaLida> linhas,
        IReadOnlyList<Colaborador> colaboradores,
        IReadOnlyList<Cargo> cargos,
        DateOnly hoje)
    {
        var atualizados = new List<ColaboradorAtualizado>();
        var semCadastro = new List<LinhaSemCadastro>();
        var achados = new HashSet<Guid>();

        foreach (var linha in linhas.OrderBy(l => l.Linha))
        {
            var colaborador = Achar(linha, colaboradores);
            if (colaborador is null || !achados.Add(colaborador.Id))
            {
                semCadastro.Add(new LinhaSemCadastro(linha.Linha, linha.Nome, linha.Matricula, linha.Cargo));
                continue;
            }

            var campos = Atualizar(colaborador, linha, cargos);
            if (campos.Count > 0)
            {
                atualizados.Add(new ColaboradorAtualizado(colaborador, linha.Linha, campos));
            }
        }

        var ausentes = colaboradores
            .Where(c => !achados.Contains(c.Id) && (c.Demissao is null || c.Demissao >= hoje))
            .OrderBy(c => c.NomeNormalizado, StringComparer.Ordinal)
            .ThenBy(c => c.Id)
            .ToList();

        return new ResultadoImportacaoCadastro(atualizados, semCadastro, ausentes);
    }

    /// <summary>Matrícula com resultado único; senão, nome com resultado único; senão, ninguém.</summary>
    public static Colaborador? Achar(LinhaPlanilhaLida linha, IReadOnlyList<Colaborador> colaboradores)
    {
        var matricula = TextoNormalizado.LimparEspacos(linha.Matricula);
        if (matricula.Length > 0)
        {
            var porMatricula = colaboradores
                .Where(c => c.Matriculas.Any(m => string.Equals(m, matricula, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (porMatricula.Count == 1)
            {
                return porMatricula[0];
            }
        }

        var porNome = colaboradores.Where(c => c.TemNome(linha.Nome)).ToList();
        return porNome.Count == 1 ? porNome[0] : null;
    }

    private static List<string> Atualizar(Colaborador colaborador, LinhaPlanilhaLida linha, IReadOnlyList<Cargo> cargos)
    {
        var campos = new List<string>();

        var cargo = cargos.Where(c => c.ContratoId == colaborador.ContratoId && c.Corresponde(linha.Cargo)).ToList();
        if (cargo.Count == 1 && colaborador.CargoAtualId != cargo[0].Id)
        {
            colaborador.DefinirCargo(cargo[0].Id);
            campos.Add("cargo");
        }

        var matricula = TextoNormalizado.LimparEspacos(linha.Matricula);
        if (matricula.Length > 0 && colaborador.Matriculas.FirstOrDefault() != matricula)
        {
            colaborador.DefinirMatriculaAtual(matricula);
            campos.Add("matricula");
        }

        var admissao = linha.Admissao ?? colaborador.Admissao;
        var demissao = linha.Demissao ?? colaborador.Demissao;
        var datasValidas = admissao is null || demissao is null || demissao >= admissao;
        if (datasValidas && (admissao != colaborador.Admissao || demissao != colaborador.Demissao))
        {
            if (admissao != colaborador.Admissao)
            {
                campos.Add("admissao");
            }

            if (demissao != colaborador.Demissao)
            {
                campos.Add("desligamento");
            }

            colaborador.DefinirAdmissaoEDemissao(admissao, demissao);
        }

        return campos;
    }
}
