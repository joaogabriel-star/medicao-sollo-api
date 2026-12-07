using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Importacao;
using MedicaoSollo.Infrastructure.Importacao.Planilha;

namespace MedicaoSollo.Infrastructure.Importacao.Vinculos;

/// <summary>
/// Colaborador candidato a dono de uma linha da planilha ou de uma página anexa: em geral, os donos dos cartões
/// de ponto da competência (o CPF do cartão cria ou atualiza o cadastro, docs/02 seção 3.6).
/// </summary>
public sealed record CandidatoColaborador(
    Guid Id,
    string Nome,
    string? Cpf,
    IReadOnlyList<string> Matriculas,
    IReadOnlyList<string> NomesAlternativos);

/// <summary>Como o vínculo de uma linha foi decidido (para contagens e testes; não vai para o DTO).</summary>
public enum CriterioVinculo { NomeIdentico, Matricula, Similaridade, Nenhum }

public sealed record VinculoLinha(
    int Linha,
    StatusVinculo Status,
    Guid? ColaboradorId,
    IReadOnlyList<SugestaoVinculo> Sugestoes,
    CriterioVinculo Criterio,
    bool CargoReconhecido)
{
    /// <summary>Aplica o resultado na entidade (passo 6). Não mexe em vínculos já confirmados pela fiscalização.</summary>
    public void AplicarEm(LancamentoPlanilha lancamento)
    {
        if (Status == StatusVinculo.Confirmado && ColaboradorId is { } id)
        {
            lancamento.VincularAutomaticamente(id);
        }
        else
        {
            lancamento.Sugerir(Sugestoes);
        }
    }
}

public sealed record ResultadoVinculoPlanilha(IReadOnlyList<VinculoLinha> Vinculos, IReadOnlyList<AvisoPlanilha> Avisos);

/// <summary>
/// Liga cada linha da planilha a um colaborador (docs/02 seção 3.5-A), nesta ordem, parando no primeiro que achar:
/// <list type="number">
/// <item>nome normalizado (sem acento e sem pontuação, <see cref="TextoNormalizado.NormalizarNome"/>) idêntico ao do
/// cadastro (o do cartão) ou a um nome alternativo confirmado → Confirmado;</item>
/// <item>matrícula igual a uma matrícula conhecida → Sugerido (matrícula diverge entre as fontes, D10);</item>
/// <item>Jaro-Winkler ≥ 0,85 sobre o nome normalizado → Sugerido (até 3 candidatos);</item>
/// <item>nada → SemSugestao.</item>
/// </list>
/// Um colaborador só pode estar confirmado em UMA linha: se duas linhas casarem pelo nome com o mesmo colaborador
/// (nome repetido na planilha) ou uma linha casar com dois homônimos, nada é confirmado sozinho; vira Sugerido.
/// Também confere o cargo de cada linha contra os cargos do contrato (PLAN_CARGO_DESCONHECIDO).
/// </summary>
public static class VinculadorPlanilha
{
    /// <summary>Etapa 3a: só a linha confirmada vira linha da medição.</summary>
    public const string ForaDoCalculo = "A linha fica fora do cálculo até o vínculo ser confirmado.";

    /// <summary>Corte decidido em 04/12. É parâmetro do método para a coordenação poder avaliar outros valores.</summary>
    public const double CorteSimilaridadePadrao = 0.85;

    public static ResultadoVinculoPlanilha Vincular(
        IReadOnlyList<LinhaPlanilhaLida> linhas,
        IReadOnlyList<CandidatoColaborador> candidatos,
        IReadOnlyList<Cargo> cargos,
        double corteSimilaridade = CorteSimilaridadePadrao)
    {
        if (corteSimilaridade is <= 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(corteSimilaridade), "O corte fica entre 0 (exclusive) e 1.");
        }

        var preparados = candidatos.Select(c => new Preparado(c)).ToList();
        var vinculos = linhas.Select(l => VincularLinha(l, preparados, cargos, corteSimilaridade)).ToList();
        vinculos = DesfazerConfirmacoesRepetidas(vinculos);

        var avisos = new List<AvisoPlanilha>();
        foreach (var (linha, vinculo) in linhas.Zip(vinculos))
        {
            if (!vinculo.CargoReconhecido)
            {
                var cargo = linha.Cargo is null ? "vazio" : $"'{linha.Cargo}'";
                avisos.Add(new AvisoPlanilha(CodigosAvisoPlanilha.CargoDesconhecido, linha.Linha, "CARGO",
                    $"Linha {linha.Linha}: o cargo {cargo} não corresponde a nenhum cargo nem alias. A linha fica fora do cálculo até ser corrigida."));
            }

            if (vinculo.Status == StatusVinculo.Sugerido)
            {
                avisos.Add(new AvisoPlanilha(CodigosAvisoPlanilha.NomeSemVinculo, linha.Linha, ColunasPlanilha.TituloNome,
                    $"Linha {linha.Linha}: nome sem correspondência exata no ponto; há sugestão. Confirme o vínculo na T03. {ForaDoCalculo}"));
            }
            else if (vinculo.Status == StatusVinculo.SemSugestao)
            {
                avisos.Add(new AvisoPlanilha(CodigosAvisoPlanilha.NomeSemVinculo, linha.Linha, ColunasPlanilha.TituloNome,
                    $"Linha {linha.Linha}: sem colaborador correspondente no ponto. Escolha o colaborador na T03. {ForaDoCalculo}"));
            }
        }

        return new ResultadoVinculoPlanilha(vinculos, avisos);
    }

    private static VinculoLinha VincularLinha(
        LinhaPlanilhaLida linha, List<Preparado> candidatos, IReadOnlyList<Cargo> cargos, double corteSimilaridade)
    {
        var cargoOk = cargos.Any(c => c.Corresponde(linha.Cargo));
        var nome = TextoNormalizado.NormalizarNome(linha.Nome);

        // 1. Nome idêntico (do cadastro ou alternativo).
        var identicos = candidatos.Where(c => c.Nomes.Contains(nome)).ToList();
        if (identicos.Count == 1)
        {
            return new VinculoLinha(linha.Linha, StatusVinculo.Confirmado, identicos[0].Candidato.Id, [], CriterioVinculo.NomeIdentico, cargoOk);
        }

        if (identicos.Count > 1)
        {
            return Sugerido(linha, identicos.Select(c => (c, 1.0)), CriterioVinculo.NomeIdentico, cargoOk); // homônimos
        }

        // 2. Matrícula.
        if (ChaveMatricula(linha.Matricula) is { } matricula)
        {
            var porMatricula = candidatos.Where(c => c.Matriculas.Contains(matricula)).ToList();
            if (porMatricula.Count > 0)
            {
                return Sugerido(linha, porMatricula.Select(c => (c, c.Similaridade(nome))), CriterioVinculo.Matricula, cargoOk);
            }
        }

        // 3. Nome parecido.
        var parecidos = candidatos
            .Select(c => (Candidato: c, Similaridade: c.Similaridade(nome)))
            .Where(x => x.Similaridade >= corteSimilaridade)
            .ToList();
        if (parecidos.Count > 0)
        {
            return Sugerido(linha, parecidos, CriterioVinculo.Similaridade, cargoOk);
        }

        // 4. Nada.
        return new VinculoLinha(linha.Linha, StatusVinculo.SemSugestao, null, [], CriterioVinculo.Nenhum, cargoOk);
    }

    private static VinculoLinha Sugerido(
        LinhaPlanilhaLida linha, IEnumerable<(Preparado Candidato, double Similaridade)> candidatos, CriterioVinculo criterio, bool cargoOk)
    {
        var sugestoes = candidatos
            .OrderByDescending(x => x.Similaridade)
            .ThenBy(x => x.Candidato.NomeNormalizado, StringComparer.Ordinal)
            .Take(LancamentoPlanilha.MaximoSugestoes)
            .Select(x => new SugestaoVinculo { ColaboradorId = x.Candidato.Candidato.Id, Similaridade = Arredondar(x.Similaridade) })
            .ToList();
        return new VinculoLinha(linha.Linha, StatusVinculo.Sugerido, sugestoes[0].ColaboradorId, sugestoes, criterio, cargoOk);
    }

    /// <summary>Duas linhas confirmadas com o mesmo colaborador: nenhuma fica confirmada (a fiscalização decide).</summary>
    private static List<VinculoLinha> DesfazerConfirmacoesRepetidas(List<VinculoLinha> vinculos)
    {
        var repetidos = vinculos
            .Where(v => v.Status == StatusVinculo.Confirmado)
            .GroupBy(v => v.ColaboradorId)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToHashSet();

        return vinculos
            .Select(v => v.Status == StatusVinculo.Confirmado && repetidos.Contains(v.ColaboradorId)
                ? v with
                {
                    Status = StatusVinculo.Sugerido,
                    Sugestoes = [new SugestaoVinculo { ColaboradorId = v.ColaboradorId!.Value, Similaridade = 1m }],
                }
                : v)
            .ToList();
    }

    /// <summary>
    /// Matrícula para comparação: só os dígitos, sem zeros à esquerda (a planilha guarda 123 como número e o cartão
    /// mostra "00123"). Sem dígitos, o texto normalizado.
    /// </summary>
    internal static string? ChaveMatricula(string? matricula)
    {
        if (string.IsNullOrWhiteSpace(matricula))
        {
            return null;
        }

        var digitos = new string(matricula.Where(char.IsDigit).ToArray()).TrimStart('0');
        if (digitos.Length > 0)
        {
            return digitos;
        }

        return matricula.Any(char.IsDigit) ? "0" : TextoNormalizado.Normalizar(matricula);
    }

    private static decimal Arredondar(double similaridade) => Math.Round((decimal)similaridade, 4);

    private sealed class Preparado
    {
        public Preparado(CandidatoColaborador candidato)
        {
            Candidato = candidato;
            NomeNormalizado = TextoNormalizado.NormalizarNome(candidato.Nome);
            Nomes = candidato.NomesAlternativos.Select(TextoNormalizado.NormalizarNome).Append(NomeNormalizado).ToHashSet(StringComparer.Ordinal);
            Matriculas = candidato.Matriculas.Select(ChaveMatricula).OfType<string>().ToHashSet(StringComparer.Ordinal);
        }

        public CandidatoColaborador Candidato { get; }
        public string NomeNormalizado { get; }
        public HashSet<string> Nomes { get; }
        public HashSet<string> Matriculas { get; }

        /// <summary>A maior similaridade entre o nome da linha e os nomes conhecidos do colaborador.</summary>
        public double Similaridade(string nome) => Nomes.Max(n => JaroWinkler.Similaridade(nome, n));
    }
}
