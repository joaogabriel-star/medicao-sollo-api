using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Infrastructure.Importacao.Cadastro;

/// <summary>Códigos de <c>rejeitadas[].motivo</c> (docs/04 4-B). O front traduz; a resposta nunca traz nome nem CPF.</summary>
public static class MotivosRejeicaoAtivos
{
    /// <summary>CPF vazio, com tamanho errado, todos os dígitos iguais ou dígito verificador errado.</summary>
    public const string CpfInvalido = "CPF_INVALIDO";

    /// <summary>Cargo vazio ou que não corresponde a nenhum cargo do contrato (nome ou apelido).</summary>
    public const string CargoDesconhecido = "CARGO_DESCONHECIDO";

    /// <summary>O mesmo CPF já apareceu numa linha anterior (vale a primeira).</summary>
    public const string LinhaRepetida = "LINHA_REPETIDA";

    /// <summary>Admissão preenchida e ilegível; ou vazia para um colaborador novo (obrigatória na criação).</summary>
    public const string AdmissaoInvalida = "ADMISSAO_INVALIDA";

    /// <summary>Colaborador novo sem nome (ou com mais de <see cref="ImportacaoAtivos.TamanhoNome"/> caracteres).</summary>
    public const string NomeInvalido = "NOME_INVALIDO";
}

public sealed record LinhaRejeitada(int Linha, string Motivo);

/// <summary>Criado ou alterado, com a linha e os NOMES dos campos (para o log; nunca os valores).</summary>
public sealed record ColaboradorImportado(Colaborador Colaborador, int Linha, IReadOnlyList<string> Campos);

public sealed record ResultadoImportacaoAtivos(
    IReadOnlyList<ColaboradorImportado> Criados,
    IReadOnlyList<ColaboradorImportado> Atualizados,
    int SemMudanca,
    IReadOnlyList<LinhaRejeitada> Rejeitadas,
    IReadOnlyList<Colaborador> AusentesDaPlanilha);

/// <summary>
/// docs/04 4-B (Q41), <c>POST /colaboradores/importar-ativos</c>. Puro: altera as entidades recebidas, cria as novas e
/// devolve tudo; quem chama grava.
/// <list type="bullet">
/// <item>Ordem por linha: CPF (<see cref="MotivosRejeicaoAtivos.CpfInvalido"/>) → repetido → cargo → admissão → nome.</item>
/// <item>CPF existente no contrato (comparado pelos dígitos): atualiza matrícula (vira a atual), cargo e admissão.
/// Célula vazia não apaga. Nome e status (desligamento) nunca mudam. Admissão que ficaria depois do desligamento: a
/// data fica como estava.</item>
/// <item>CPF novo: cria ativo, com nome, cargo, admissão (obrigatória) e matrícula.</item>
/// <item>Ausentes = ativos hoje no contrato cujo CPF não aparece em nenhuma linha com CPF válido (mesmo rejeitada por
/// outro motivo: a pessoa está na planilha). Ninguém é desligado.</item>
/// </list>
/// </summary>
public static class ImportacaoAtivos
{
    public const int TamanhoNome = 200;

    public static ResultadoImportacaoAtivos Aplicar(
        IReadOnlyList<LinhaAtivos> linhas,
        IReadOnlyList<Colaborador> colaboradores,
        IReadOnlyList<Cargo> cargos,
        Guid contratoId,
        DateOnly hoje)
    {
        var porCpf = colaboradores
            .Where(c => c.ContratoId == contratoId)
            .GroupBy(c => Cpf.Digitos(c.Cpf))
            .ToDictionary(g => g.Key, g => g.First());
        var cargosDoContrato = cargos.Where(c => c.ContratoId == contratoId).ToList();

        var criados = new List<ColaboradorImportado>();
        var atualizados = new List<ColaboradorImportado>();
        var rejeitadas = new List<LinhaRejeitada>();
        var semMudanca = 0;
        var vistos = new HashSet<string>();

        foreach (var linha in linhas.OrderBy(l => l.Linha))
        {
            if (Cpf.Validar(linha.Cpf) != ProblemaCpf.Nenhum)
            {
                rejeitadas.Add(new LinhaRejeitada(linha.Linha, MotivosRejeicaoAtivos.CpfInvalido));
                continue;
            }

            var digitos = Cpf.Digitos(linha.Cpf);
            if (!vistos.Add(digitos))
            {
                rejeitadas.Add(new LinhaRejeitada(linha.Linha, MotivosRejeicaoAtivos.LinhaRepetida));
                continue;
            }

            var cargo = cargosDoContrato.Where(c => c.Corresponde(linha.Cargo)).ToList();
            if (cargo.Count != 1)
            {
                rejeitadas.Add(new LinhaRejeitada(linha.Linha, MotivosRejeicaoAtivos.CargoDesconhecido));
                continue;
            }

            if (linha.AdmissaoIlegivel)
            {
                rejeitadas.Add(new LinhaRejeitada(linha.Linha, MotivosRejeicaoAtivos.AdmissaoInvalida));
                continue;
            }

            if (porCpf.TryGetValue(digitos, out var existente))
            {
                var campos = Atualizar(existente, linha, cargo[0]);
                if (campos.Count == 0)
                {
                    semMudanca++;
                }
                else
                {
                    atualizados.Add(new ColaboradorImportado(existente, linha.Linha, campos));
                }

                continue;
            }

            if (linha.Admissao is null)
            {
                rejeitadas.Add(new LinhaRejeitada(linha.Linha, MotivosRejeicaoAtivos.AdmissaoInvalida));
                continue;
            }

            var nome = TextoNormalizado.LimparEspacos(linha.Nome);
            if (nome.Length == 0 || nome.Length > TamanhoNome)
            {
                rejeitadas.Add(new LinhaRejeitada(linha.Linha, MotivosRejeicaoAtivos.NomeInvalido));
                continue;
            }

            var novo = new Colaborador(contratoId, Cpf.Formatar(digitos), nome, linha.Admissao);
            novo.DefinirCargo(cargo[0].Id);
            var camposNovo = new List<string> { "nome", "cpf", "cargo", "admissao" };
            if (!string.IsNullOrWhiteSpace(linha.Matricula))
            {
                novo.RegistrarMatricula(linha.Matricula);
                camposNovo.Add("matricula");
            }

            criados.Add(new ColaboradorImportado(novo, linha.Linha, camposNovo));
        }

        var naPlanilha = vistos;
        var ausentes = colaboradores
            .Where(c => c.ContratoId == contratoId
                        && (c.Demissao is null || c.Demissao >= hoje)
                        && !naPlanilha.Contains(Cpf.Digitos(c.Cpf)))
            .OrderBy(c => c.NomeNormalizado, StringComparer.Ordinal)
            .ThenBy(c => c.Id)
            .ToList();

        return new ResultadoImportacaoAtivos(criados, atualizados, semMudanca, rejeitadas, ausentes);
    }

    private static List<string> Atualizar(Colaborador colaborador, LinhaAtivos linha, Cargo cargo)
    {
        var campos = new List<string>();

        var matricula = TextoNormalizado.LimparEspacos(linha.Matricula);
        if (matricula.Length > 0 && colaborador.Matriculas.FirstOrDefault() != matricula)
        {
            colaborador.DefinirMatriculaAtual(matricula);
            campos.Add("matricula");
        }

        if (colaborador.CargoAtualId != cargo.Id)
        {
            colaborador.DefinirCargo(cargo.Id);
            campos.Add("cargo");
        }

        if (linha.Admissao is { } admissao && admissao != colaborador.Admissao
            && (colaborador.Demissao is null || colaborador.Demissao >= admissao))
        {
            colaborador.DefinirAdmissaoEDemissao(admissao, colaborador.Demissao);
            campos.Add("admissao");
        }

        return campos;
    }
}
