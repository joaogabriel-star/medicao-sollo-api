using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R07 (P, seção 1, uma por SUBSTITUTO, Q4): quem cobriu tem escolaridade INFERIOR à exigida pelo cargo do titular
/// coberto (Q9 e D25: compatível, nunca inferior). Só coberturas efetivas, de titular com linha na medição (o cargo
/// coberto é o da linha). A escolaridade vem das qualificações do cadastro (<see cref="QualificacoesColaborador"/>;
/// padrão Médio enquanto ninguém cadastrar). Registro, idioma e experiência ficam para depois (Q9).
/// </summary>
public static class RegraR07
{
    public const string Titulo = "Requisito do substituto";

    public static IEnumerable<PendenciaGerada> Gerar(
        IEnumerable<Cobertura> coberturas, IEnumerable<LinhaConferida> linhas, IReadOnlyList<Cargo> cargos,
        IReadOnlyDictionary<Guid, Escolaridade> escolaridades)
    {
        var cargoDoTitular = linhas.GroupBy(l => l.Linha.ColaboradorId).ToDictionary(g => g.Key, g => g.First().Linha.CargoId);
        var cargoPorId = cargos.ToDictionary(c => c.Id);

        var abaixo = coberturas
            .Where(c => c.Efetiva && c.SubstitutoId is not null)
            .Select(c => (Cobertura: c,
                Cargo: cargoDoTitular.TryGetValue(c.TitularId, out var id) ? cargoPorId.GetValueOrDefault(id) : null))
            .Where(x => x.Cargo is not null &&
                        x.Cargo.Requisitos.Escolaridade > escolaridades.GetValueOrDefault(x.Cobertura.SubstitutoId!.Value, Escolaridade.Medio))
            .GroupBy(x => x.Cobertura.SubstitutoId!.Value);

        foreach (var g in abaixo.OrderBy(g => g.Min(x => x.Cobertura.Data)))
        {
            var datas = g.Select(x => x.Cobertura.Data).Distinct().Order().ToList();
            var exigida = g.Max(x => x.Cargo!.Requisitos.Escolaridade);
            var nomesCargos = string.Join(", ", g.Select(x => x.Cargo!.Nome).Distinct().Order(StringComparer.Ordinal));
            yield return new PendenciaGerada(
                RegraId.R07, null, Severidade.Pendencia, g.Key, datas, Titulo,
                $"Cobertura de posto de {nomesCargos} em {string.Join(", ", datas.Select(TextoPendencia.Data))} por colaborador " +
                $"com escolaridade {Rotulo(escolaridades.GetValueOrDefault(g.Key, Escolaridade.Medio))}, inferior à exigida " +
                $"({Rotulo(exigida)}).");
        }
    }

    public static string Rotulo(Escolaridade e) => e switch
    {
        Escolaridade.Medio => "nível médio",
        Escolaridade.Tecnico => "nível técnico",
        Escolaridade.Superior => "nível superior",
        Escolaridade.PosGraduacao => "pós-graduação",
        _ => e.ToString(),
    };
}
