using MedicaoSollo.Domain.Comum;

namespace MedicaoSollo.Domain.Cadastros;

/// <summary>
/// Colaborador da contratada. Identificado pelo CPF (D10), porque matrícula e nome divergem entre as fontes.
/// No protótipo, o CPF e o nome já chegam anonimizados (D8).
/// </summary>
public sealed class Colaborador : EntidadeBase
{
    private Colaborador()
    {
        // Usado pelo EF Core.
    }

    /// <param name="admissao">Null quando o cartão não traz a data legível (D2 de 04/12): nunca se inventa a data.</param>
    public Colaborador(Guid contratoId, string cpf, string nome, DateOnly? admissao)
    {
        if (string.IsNullOrWhiteSpace(cpf))
        {
            throw new ExcecaoDominio("O CPF é obrigatório.");
        }

        ContratoId = contratoId;
        Cpf = cpf.Trim();
        Admissao = admissao;
        AtualizarNome(nome);
    }

    public Guid ContratoId { get; private set; }
    public string Cpf { get; private set; } = string.Empty;
    public string Nome { get; private set; } = string.Empty;

    /// <summary>Nome sem acentos, em maiúsculas: usado em buscas e no casamento entre fontes.</summary>
    public string NomeNormalizado { get; private set; } = string.Empty;

    /// <summary>Matrícula atual primeiro, depois as alternativas já vistas.</summary>
    public List<string> Matriculas { get; private set; } = new();

    /// <summary>
    /// Nomes (já normalizados) com que o colaborador aparece na planilha da Sollo e que a fiscalização confirmou
    /// (docs/02 seção 3.5-A). No mês seguinte, o mesmo nome é ligado sozinho.
    /// </summary>
    public List<string> NomesAlternativos { get; private set; } = new();

    public Guid? CargoAtualId { get; private set; }
    /// <summary>Null = desconhecida (cartão sem admissão legível, D2). O processamento preenche quando um cartão trouxer.</summary>
    public DateOnly? Admissao { get; private set; }
    public DateOnly? Demissao { get; private set; }
    public QualificacoesColaborador Qualificacoes { get; private set; } = new();

    /// <summary>
    /// docs/04 4-H (16/12): optante do VT. Todos começam como não optantes; o dado vale para os meses seguintes até mudar
    /// (a geração da medição grava o que usou).
    /// </summary>
    public bool OptanteVt { get; private set; }

    /// <summary>VT GO mensal do optante (V na medição). Null quando não é optante. Dinheiro sempre decimal.</summary>
    public decimal? VtGo { get; private set; }

    /// <summary>
    /// Define o VT. Não optante: o valor é apagado. Optante: o valor é obrigatório e maior que zero.
    /// </summary>
    public void DefinirVt(bool optante, decimal? vtGo)
    {
        if (!optante)
        {
            OptanteVt = false;
            VtGo = null;
            return;
        }

        if (vtGo is not > 0m)
        {
            throw new ExcecaoDominio("Informe o valor do VT GO, maior que zero, para o optante.");
        }

        OptanteVt = true;
        VtGo = vtGo;
    }

    public void AtualizarNome(string nome)
    {
        if (string.IsNullOrWhiteSpace(nome))
        {
            throw new ExcecaoDominio("O nome é obrigatório.");
        }

        Nome = TextoNormalizado.LimparEspacos(nome);
        NomeNormalizado = TextoNormalizado.Normalizar(nome);
    }

    /// <summary>Registra uma matrícula. Se ela for nova, passa a ser a atual.</summary>
    public void RegistrarMatricula(string matricula)
    {
        var limpa = TextoNormalizado.LimparEspacos(matricula);
        if (limpa.Length == 0 || Matriculas.Contains(limpa))
        {
            return;
        }

        Matriculas.Insert(0, limpa);
    }

    /// <summary>
    /// D35 (docs/04, PUT do colaborador): a matrícula informada passa a ser a atual, mesmo que já esteja no histórico.
    /// O histórico não é apagado (as fontes antigas continuam reconhecendo as matrículas anteriores).
    /// </summary>
    public void DefinirMatriculaAtual(string matricula)
    {
        var limpa = TextoNormalizado.LimparEspacos(matricula);
        if (limpa.Length == 0)
        {
            return;
        }

        Matriculas.Remove(limpa);
        Matriculas.Insert(0, limpa);
    }

    /// <summary>
    /// Grava um nome alternativo, na forma de comparação de nomes (<see cref="TextoNormalizado.NormalizarNome"/>, sem
    /// pontuação). Ignora vazio, o próprio nome e repetidos.
    /// </summary>
    public void RegistrarNomeAlternativo(string nome)
    {
        var normalizado = TextoNormalizado.NormalizarNome(nome);
        if (normalizado.Length == 0 || normalizado == TextoNormalizado.NormalizarNome(Nome) || NomesAlternativos.Contains(normalizado))
        {
            return;
        }

        NomesAlternativos.Add(normalizado);
    }

    /// <summary>O nome é o do cadastro ou um alternativo confirmado (comparados sem acento e sem pontuação).</summary>
    public bool TemNome(string nome)
    {
        var normalizado = TextoNormalizado.NormalizarNome(nome);
        return normalizado.Length > 0 &&
               (normalizado == TextoNormalizado.NormalizarNome(Nome) || NomesAlternativos.Contains(normalizado));
    }

    public void DefinirCargo(Guid? cargoId) => CargoAtualId = cargoId;

    public void DefinirAdmissaoEDemissao(DateOnly? admissao, DateOnly? demissao)
    {
        if (admissao is not null && demissao is not null && demissao < admissao)
        {
            throw new ExcecaoDominio("A demissão não pode ser anterior à admissão.");
        }

        Admissao = admissao;
        Demissao = demissao;
    }

    public void AtualizarQualificacoes(QualificacoesColaborador qualificacoes)
    {
        ArgumentNullException.ThrowIfNull(qualificacoes);
        if (qualificacoes.ExperienciaMeses < 0 || qualificacoes.ExperienciaAdmPublicaMeses < 0)
        {
            throw new ExcecaoDominio("A experiência não pode ser negativa.");
        }

        qualificacoes.ComprovanteArquivoIds = (qualificacoes.ComprovanteArquivoIds ?? []).Distinct().ToList();
        Qualificacoes = qualificacoes;
    }

    /// <summary>Sem admissão conhecida, só a demissão limita.</summary>
    public bool AtivoEm(DateOnly data) => (Admissao is null || Admissao <= data) && (Demissao is null || data <= Demissao);
}
