using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Domain.Medicao;

namespace MedicaoSollo.Infrastructure.Conferencia.Regras;

/// <summary>
/// R07 (P, seção 1, uma por SUBSTITUTO, Q4): quem cobriu tem escolaridade INFERIOR à exigida pelo cargo do titular
/// coberto (Q9 e D25: compatível, nunca inferior). Só coberturas efetivas, de titular com linha na medição (o cargo
/// coberto é o da linha).
/// <para>
/// Escolaridade do substituto (coordenação, 08/12): sem escolaridade cadastrada, presume-se a EXIGIDA PELO CARGO DO
/// PRÓPRIO SUBSTITUTO, porque ele foi contratado cumprindo esse requisito. O cadastro (<see cref="QualificacoesColaborador"/>)
/// não distingue "não cadastrado" de "nível médio" (o padrão é Médio), então vale o MAIOR entre o cadastro e a exigida pelo
/// cargo dele: o cadastro só pesa quando informa mais. A R07 dispara quando o cargo coberto exige mais que isso.
/// O cargo do substituto é o da linha dele na medição; sem linha, o cargo atual do cadastro; sem nenhum, só o cadastro.
/// Registro, idioma e experiência ficam para depois (Q9).
/// </para>
/// </summary>
public static class RegraR07
{
    public const string Titulo = "Requisito do substituto";

    public static IEnumerable<PendenciaGerada> Gerar(
        IEnumerable<Cobertura> coberturas, IEnumerable<LinhaConferida> linhas, IReadOnlyList<Cargo> cargos,
        IReadOnlyDictionary<Guid, Escolaridade> escolaridades, IReadOnlyDictionary<Guid, Guid>? cargosCadastro = null,
        IndiceCartoes? cartoes = null)
    {
        var cargoDaLinha = linhas.GroupBy(l => l.Linha.ColaboradorId).ToDictionary(g => g.Key, g => g.First().Linha.CargoId);
        var cargoPorId = cargos.ToDictionary(c => c.Id);

        Cargo? CargoDe(Guid colaborador)
        {
            if (cargoDaLinha.TryGetValue(colaborador, out var id) || (cargosCadastro is not null && cargosCadastro.TryGetValue(colaborador, out id)))
            {
                return cargoPorId.GetValueOrDefault(id);
            }

            return null;
        }

        (Escolaridade Valor, bool Presumida) EscolaridadeDe(Guid substituto)
        {
            var cadastro = escolaridades.GetValueOrDefault(substituto, Escolaridade.Medio);
            var doCargo = CargoDe(substituto)?.Requisitos.Escolaridade;
            return doCargo is { } exigida && exigida > cadastro ? (exigida, true) : (cadastro, false);
        }

        var abaixo = coberturas
            .Where(c => c.Efetiva && c.SubstitutoId is not null)
            .Select(c => (Cobertura: c, Cargo: cargoDaLinha.TryGetValue(c.TitularId, out var id) ? cargoPorId.GetValueOrDefault(id) : null))
            .Where(x => x.Cargo is not null && x.Cargo.Requisitos.Escolaridade > EscolaridadeDe(x.Cobertura.SubstitutoId!.Value).Valor)
            .GroupBy(x => x.Cobertura.SubstitutoId!.Value);

        foreach (var g in abaixo.OrderBy(g => g.Min(x => x.Cobertura.Data)))
        {
            var datas = g.Select(x => x.Cobertura.Data).Distinct().Order().ToList();
            var exigida = g.Max(x => x.Cargo!.Requisitos.Escolaridade);
            var nomesCargos = string.Join(", ", g.Select(x => x.Cargo!.Nome).Distinct().Order(StringComparer.Ordinal));
            var (doSubstituto, presumida) = EscolaridadeDe(g.Key);
            yield return new PendenciaGerada(
                RegraId.R07, null, Severidade.Pendencia, g.Key, datas, Titulo,
                $"Cobertura de posto de {nomesCargos} em {TextoPendencia.Lista(datas)} por colaborador com escolaridade " +
                $"{Rotulo(doSubstituto)}{(presumida ? " (a exigida pelo cargo dele)" : "")}, inferior à exigida ({Rotulo(exigida)}).",
                NaturezaDefinida: Natureza(doSubstituto, presumida),
                Paginas: (cartoes ?? IndiceCartoes.Vazio).Evidencias(g.Key, datas));
        }
    }

    /// <summary>
    /// v0.8 (D32, coordenação 08/12): <see cref="NaturezaPendencia.Comprovada"/> só quando a escolaridade usada é a
    /// CADASTRADA e está acima de Médio. Médio pode ser "não informado" (o cadastro ainda não distingue), então fica
    /// <see cref="NaturezaPendencia.Indicio"/>, assim como a escolaridade presumida pelo cargo.
    /// </summary>
    public static NaturezaPendencia Natureza(Escolaridade usada, bool presumida) =>
        !presumida && usada > Escolaridade.Medio ? NaturezaPendencia.Comprovada : NaturezaPendencia.Indicio;

    public static string Rotulo(Escolaridade e) => e switch
    {
        Escolaridade.Medio => "nível médio",
        Escolaridade.Tecnico => "nível técnico",
        Escolaridade.Superior => "nível superior",
        Escolaridade.PosGraduacao => "pós-graduação",
        _ => e.ToString(),
    };
}
