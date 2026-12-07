using System.Diagnostics;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Comum;
using MedicaoSollo.Domain.Enums;
using MedicaoSollo.Infrastructure.Importacao.Planilha;
using MedicaoSollo.Infrastructure.Importacao.Ponto;
using MedicaoSollo.Infrastructure.Importacao.Vinculos;
using MedicaoSollo.Infrastructure.Seed;
using Xunit.Abstractions;

namespace MedicaoSollo.Tests.Importacao.Vinculos;

/// <summary>
/// Vínculos com os arquivos REAIS de agosto (dados-locais/, fora do Git). Só CONTAGENS, como a coordenação pediu
/// (04/12): linhas por status e por faixa de similaridade, páginas por origem da sugestão e cargos sem correspondência.
/// Os candidatos são os donos dos cartões (um por CPF), como o processamento fará no passo 6.
/// </summary>
public sealed class VinculosArquivoRealTests(ITestOutputHelper saida)
{
    [FactSkipSemDadosLocais(DadosLocais.PlanilhaAgosto)]
    public void Vincula_a_planilha_e_as_paginas_reais_de_agosto()
    {
        if (!DadosLocais.Existe(DadosLocais.PontoAgosto))
        {
            return; // os dois arquivos são necessários
        }

        var ponto = LerPonto();
        using var xlsx = File.OpenRead(DadosLocais.Caminho(DadosLocais.PlanilhaAgosto));
        var planilha = LeitorPlanilha.Ler(xlsx, MesCompetencia.De(2026, 8));

        var porCpf = ponto.Cartoes.GroupBy(c => c.Cpf!).ToDictionary(g => g.Key, _ => Guid.NewGuid());
        var candidatos = ponto.Cartoes
            .GroupBy(c => c.Cpf!)
            .Select(g => new CandidatoColaborador(porCpf[g.Key], g.First().Nome ?? string.Empty, g.Key,
                g.Select(c => c.Matricula).OfType<string>().ToList(), []))
            .ToList();
        var cargos = DadosSeed.Cargos.Select(c => new Cargo(Guid.Empty, c.Nome, c.Aliases, c.Requisitos)).ToList();

        var cronometro = Stopwatch.StartNew();
        var vPlanilha = VinculadorPlanilha.Vincular(planilha.Linhas, candidatos, cargos);
        var vPaginas = VinculadorPaginas.Sugerir(
            ponto.PaginasNaoCartao, ponto.Cartoes.Select(c => new CartaoComDono(c.Pagina, porCpf[c.Cpf!])).ToList(), candidatos);
        cronometro.Stop();

        var vinculos = vPlanilha.Vinculos;
        var porSimilaridade = vinculos
            .Where(v => v.Criterio == CriterioVinculo.Similaridade)
            .Select(v => v.Sugestoes[0].Similaridade)
            .ToList();
        var paginas = vPaginas.Paginas;

        // Só números na saída.
        saida.WriteLine($"Vínculo em {cronometro.ElapsedMilliseconds} ms");
        saida.WriteLine($"PLANILHA: {vinculos.Count} linhas; candidatos (CPFs de cartão): {candidatos.Count}");
        saida.WriteLine($"  Por status: {Contar(vinculos.GroupBy(v => v.Status))}");
        saida.WriteLine($"  Por critério: {Contar(vinculos.GroupBy(v => v.Criterio))}");
        saida.WriteLine($"  Similaridade (melhor sugestão), faixas: 0,85-0,90: {porSimilaridade.Count(s => s < 0.90m)}; " +
                        $"0,90-0,95: {porSimilaridade.Count(s => s is >= 0.90m and < 0.95m)}; >= 0,95: {porSimilaridade.Count(s => s >= 0.95m)}");
        // Pedido da coordenação (04/12): a matrícula pode estar apontando para a pessoa errada?
        // Semelhança (Jaro-Winkler, nome sem pontuação) entre o nome da linha e o nome do cartão sugerido. Só contagens.
        var nomeDaLinha = planilha.Linhas.ToDictionary(l => l.Linha, l => TextoNormalizado.NormalizarNome(l.Nome));
        var nomeDoCartao = candidatos.ToDictionary(c => c.Id, c => TextoNormalizado.NormalizarNome(c.Nome));
        var semelhancaMatricula = vinculos
            .Where(v => v.Criterio == CriterioVinculo.Matricula)
            .Select(v => JaroWinkler.Similaridade(nomeDaLinha[v.Linha], nomeDoCartao[v.ColaboradorId!.Value]))
            .ToList();
        saida.WriteLine($"  Sugeridas pela matrícula, semelhança do nome (planilha x cartão): " +
                        $"abaixo de 0,70: {semelhancaMatricula.Count(s => s < 0.70)}; " +
                        $"0,70 a 0,85: {semelhancaMatricula.Count(s => s is >= 0.70 and < 0.85)}; " +
                        $"0,85 ou mais: {semelhancaMatricula.Count(s => s >= 0.85)}");
        saida.WriteLine($"  Sugeridas com mais de um candidato: {vinculos.Count(v => v.Sugestoes.Count > 1)}");
        saida.WriteLine($"  Colaboradores confirmados em mais de uma linha: " +
                        $"{vinculos.Where(v => v.Status == StatusVinculo.Confirmado).GroupBy(v => v.ColaboradorId).Count(g => g.Count() > 1)}");
        saida.WriteLine($"  Cartões sem linha confirmada na planilha: " +
                        $"{candidatos.Count(c => vinculos.All(v => v.Status != StatusVinculo.Confirmado || v.ColaboradorId != c.Id))}");
        // Prévia do PONTO_CPF_SEM_POSTO (regra de 04/12): colaborador do cartão nem confirmado nem sugerido em nenhuma linha.
        var citados = vinculos.SelectMany(v => v.Sugestoes.Select(s => (Guid?)s.ColaboradorId).Append(v.ColaboradorId)).ToHashSet();
        saida.WriteLine($"  Cartões sem linha (nem confirmada nem sugerida), prévia do PONTO_CPF_SEM_POSTO: " +
                        $"{candidatos.Count(c => !citados.Contains(c.Id))}");
        saida.WriteLine($"  Cargos sem correspondência: {vinculos.Count(v => !v.CargoReconhecido)}");
        saida.WriteLine($"PÁGINAS ANEXAS: {paginas.Count} (com texto {paginas.Count(p => p.TemTexto)}; sem texto {paginas.Count(p => !p.TemTexto)})");
        saida.WriteLine($"  Por origem: {Contar(paginas.GroupBy(p => p.Origem?.ToString() ?? "SemSugestao"))}");
        saida.WriteLine($"  Sem sugestão com texto: {paginas.Count(p => p.TemTexto && p.ColaboradorId is null)} " +
                        $"(ambíguas: {paginas.Count(p => p.Ambigua && p.ColaboradorId is null)})");
        saida.WriteLine($"  Itens (PaginaAnexaDto): {vPaginas.Itens.Count}; páginas por item: " +
                        $"{Contar(vPaginas.Itens.GroupBy(i => $"{i.PaginaFinal - i.PaginaInicial + 1} pág."))}");
        saida.WriteLine($"Avisos: {Contar(vPlanilha.Avisos.Select(a => a.Codigo).Concat(vPaginas.Avisos.Select(a => a.Codigo)).GroupBy(c => c))}");

        // Contagens fixadas em 04/12 (arquivos reais de agosto, corte 0,85). Se mudarem, é regressão ou arquivo novo.
        vinculos.Count.ShouldBe(263);
        candidatos.Count.ShouldBe(273);
        vinculos.Count(v => v.Status == StatusVinculo.Confirmado).ShouldBe(229);
        vinculos.Count(v => v.Status == StatusVinculo.Sugerido).ShouldBe(33);
        vinculos.Count(v => v.Status == StatusVinculo.SemSugestao).ShouldBe(1);
        vinculos.Count(v => v.Criterio == CriterioVinculo.NomeIdentico).ShouldBe(229);
        vinculos.Count(v => v.Criterio == CriterioVinculo.Matricula).ShouldBe(33);
        semelhancaMatricula.Count.ShouldBe(33);
        vinculos.Count(v => v.Criterio == CriterioVinculo.Similaridade).ShouldBe(0);
        vinculos.Count(v => v.Sugestoes.Count > 1).ShouldBe(0);
        candidatos.Count(c => vinculos.All(v => v.Status != StatusVinculo.Confirmado || v.ColaboradorId != c.Id)).ShouldBe(44);
        vPlanilha.Avisos.Count(a => a.Codigo == CodigosAvisoPlanilha.NomeSemVinculo).ShouldBe(34);
        paginas.Count(p => p.TemTexto).ShouldBe(178);
        paginas.Count(p => p.Origem == OrigemSugestao.Nome).ShouldBe(55);
        paginas.Count(p => p.Origem == OrigemSugestao.NomeParcial).ShouldBe(23);
        paginas.Count(p => p.Origem == OrigemSugestao.Cpf).ShouldBe(15);
        // Q26 (coordenação, 07/12): busca tolerante (16 páginas) e ordem alfabética (2 escaneadas) sobre as 107 sem sugestão.
        paginas.Count(p => p.Origem == OrigemSugestao.NomeAproximado).ShouldBe(16);
        paginas.Count(p => p.Origem == OrigemSugestao.OrdemAlfabetica).ShouldBe(2);
        paginas.Count(p => p.Origem is null).ShouldBe(89);
        paginas.Count(p => p.TemTexto && p.ColaboradorId is null).ShouldBe(69);
        vPaginas.Avisos.Count(a => a.Codigo == CodigosAvisoPonto.PaginaSemDono).ShouldBe(89);
        vinculos.Count(v => !v.CargoReconhecido).ShouldBe(0); // as 9 grafias casam com o seed (04/12)
        vinculos.Where(v => v.Status == StatusVinculo.Confirmado).GroupBy(v => v.ColaboradorId).ShouldAllBe(g => g.Count() == 1);
        paginas.Count.ShouldBe(200);
        paginas.Count(p => !p.TemTexto && p.ColaboradorId is null).ShouldBe(20); // scans sem sugestão (22 menos 2 pela ordem alfabética)
        paginas.Count(p => p.Origem == OrigemSugestao.Posicao).ShouldBe(0);    // os documentos vêm todos depois dos cartões
        vPaginas.Itens.Sum(i => i.PaginaFinal - i.PaginaInicial + 1).ShouldBe(200);
        cronometro.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }

    private static ResultadoLeituraPonto LerPonto()
    {
        using var pdf = File.OpenRead(DadosLocais.Caminho(DadosLocais.PontoAgosto));
        return InterpretadorPonto.Interpretar(ExtratorPdfPonto.Extrair(pdf));
    }

    private static string Contar<TChave, TItem>(IEnumerable<IGrouping<TChave, TItem>> grupos) =>
        string.Join("; ", grupos.Select(g => $"{g.Key} {g.Count()}"));
}
