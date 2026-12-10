using System.Text.Json;
using MedicaoSollo.Domain.Cadastros;
using MedicaoSollo.Domain.Contratos;
using MedicaoSollo.Domain.Enums;

namespace MedicaoSollo.Infrastructure.Seed;

/// <summary>
/// Dados de cadastro do seed (docs/02 seção 7; docs/01 seções 6 e 9, v0.4).
/// Nada aqui é dado pessoal real: só o contrato, os cargos e usuários de teste.
/// </summary>
internal static class DadosSeed
{
    // O contrato é o "CA nº 22/2025"; o número cadastrado é "22/2025" (exemplo do ContratoDto no docs/02).
    public const string NumeroContrato = "22/2025";
    public const string Contratante = "Ministério das Cidades";
    public const string Contratada = "Sollo Serviços Ltda.";
    public const string CnpjContratada = "24.921.066/0001-82";
    public const string Objeto = "Apoio administrativo, 280 postos";

    /// <summary>
    /// Vigência inferida da última assinatura (31/12/2025) + 12 meses (Contrato, cláusula 2.1).
    /// Confirmar se houve termo aditivo (docs/01 seção 9).
    /// </summary>
    public static readonly DateOnly VigenciaContratoInicio = new(2025, 12, 31);
    public static readonly DateOnly VigenciaContratoFim = new(2026, 12, 30);

    /// <summary>Valores vigentes "a partir da competência 08/2026" (D15: não há data formal).</summary>
    public static readonly DateOnly InicioVigenciaValores = new(2026, 8, 1);

    public sealed record CargoSeed(
        string Nome,
        string[] Aliases,
        decimal ValorPosto,
        decimal Remuneracao,
        decimal VaDia,
        bool SemCoberturaNasFerias,
        RequisitosCargo Requisitos);

    // VA/dia: R$ 47,00 para o secretariado e R$ 46,38 para os demais (D17).
    // Férias sem cobertura: Assistente Administrativo I e II e Assistente Técnico Especializado (R17).
    // Aliases e requisitos: docs/01 seção 9 (Anexo I do TR, págs. 2 a 17).
    // Propriedade (=>) e não campo: cada leitura cria objetos novos, sem estado compartilhado entre execuções.
    public static CargoSeed[] Cargos =>
    [
        new("Assistente Administrativo I",
            ["ASSISTENTE ADMINISTRATIVO I", "ASS. ADMINISTRATIVO"],
            7147.92m, 3320.02m, 46.38m, true,
            Requisitos(Escolaridade.Medio, experiencia: 12, experienciaAdmPublica: 0,
                cursos:
                [
                    "Direito Administrativo ou Gestão Pública (mín. 16h)",
                    "Informática intermediária",
                    "Pacote Office básico",
                    "Língua portuguesa",
                ])),

        // O Anexo I indica preferência por Administração, Gestão Pública ou Direito; não há campo para isso.
        new("Assistente Administrativo II",
            ["ASSISTENTE ADMINISTRATIVO II"],
            11274.72m, 5602.24m, 46.38m, true,
            Requisitos(Escolaridade.Superior, experiencia: 24, experienciaAdmPublica: 6,
                cursos:
                [
                    "Direito Administrativo (mín. 40h)",
                    "Novas tecnologias: IA, BI etc. (mín. 20h)",
                    "Pacote Office intermediário",
                    "Língua portuguesa",
                ])),

        new("Assistente Técnico Especializado",
            ["ASSISTENTE TECNICO ESPECIALIZADO"],
            16056.97m, 8224.95m, 46.38m, true,
            Requisitos(Escolaridade.PosGraduacao, experiencia: 60, experienciaAdmPublica: 6,
                cursos:
                [
                    "Direito Administrativo (mín. 40h)",
                    "Área de domínio (mín. 120h, pode somar cursos)",
                    "Novas tecnologias (mín. 60h)",
                    "Pacote Office intermediário",
                    "Língua portuguesa",
                ])),

        new("Técnico em Secretariado",
            ["TEC SECRETARIADO"],
            7167.08m, 3280.70m, 47.00m, false,
            Requisitos(Escolaridade.Tecnico, experiencia: 12, experienciaAdmPublica: 0,
                registro: true,
                cursos:
                [
                    "Direito Administrativo (mín. 16h)",
                    "Pacote Office básico",
                    "Língua portuguesa",
                ])),

        new("Secretário Executivo I",
            ["SECRETARIA EXECUTIVA"],
            12638.04m, 6256.66m, 47.00m, false,
            Requisitos(Escolaridade.Superior, experiencia: 12, experienciaAdmPublica: 6,
                cursos:
                [
                    "Direito Administrativo (mín. 40h)",
                    "Pacote Office intermediário",
                    "Língua portuguesa",
                ])),

        new("Secretário Executivo II – Bilíngue",
            ["SECRETARIA EXECUTIVA BILINGUE"],
            14176.89m, 7088.07m, 47.00m, false,
            Requisitos(Escolaridade.Superior, experiencia: 12, experienciaAdmPublica: 6,
                idioma: true,
                cursos:
                [
                    "Direito Administrativo (mín. 40h)",
                    "Pacote Office intermediário",
                    "Língua portuguesa",
                ])),

        new("Recepcionista",
            ["RECEPCIONISTA"],
            6282.49m, 2749.17m, 46.38m, false,
            Requisitos(Escolaridade.Medio, experiencia: 6, experienciaAdmPublica: 0,
                cursos:
                [
                    "Recepção ou atendimento",
                    "Pacote Office básico",
                ])),

        new("Encarregado Geral",
            ["ENCARREGADA GERAL", "ENCARREGADO GERAL"],
            9116.60m, 4418.68m, 46.38m, false,
            Requisitos(Escolaridade.Superior, experiencia: 12, experienciaAdmPublica: 6,
                cursos:
                [
                    "Gestão de pessoas (mín. 20h)",
                    "Direito trabalhista (mín. 20h)",
                    "Pacote Office intermediário",
                ])),
    ];

    public sealed record UsuarioSeed(string Email, string Nome, Perfil Perfil);

    public static readonly UsuarioSeed[] Usuarios =
    [
        new("sollo@teste.local", "Sollo (teste)", Perfil.Sollo),
        new("operador@teste.local", "Operador COSEG (teste)", Perfil.Operador),
        new("fiscal@teste.local", "Fiscal COSEG (teste)", Perfil.Fiscal),
        new("gestor@teste.local", "Gestor COSEG (teste)", Perfil.Gestor),
        new("leitura@teste.local", "Leitura (teste)", Perfil.Leitura),
        new("preposta@teste.local", "Preposta RH (teste)", Perfil.Preposta), // D35
    ];

    /// <summary>Parâmetros padrão (ParametrosDto).</summary>
    public static ParametrosContrato ParametrosPadrao(IEnumerable<Guid> cargosSemCoberturaFerias) => new()
    {
        DivisorHoraDia = 8.8m, // C01
        Percentuais = new PercentuaisProvisao // D16: itemizados, total 32,82
        {
            DecimoTerceiro = 8.33m,
            Ferias = 12.10m,
            FgtsRescisao = 5.00m,
            GrupoA = 7.39m,
        },
        ImrFaixas = FaixasImrPadrao(),
        ImrPontos = PontosImrPadrao(),
        ToleranciaSaldoHorasMinutos = 0, // D12
        ToleranciaChegadaCoberturaMinutos = 60, // R18
        CargosSemCoberturaFerias = cargosSemCoberturaFerias.ToList(), // R17
        VigenciaGlosaDispensa = "2026-09", // D5
        RestringirValoresSollo = false, // D24: a Sollo vê glosa e medição
        SolloOperaEnvio = false, // v0.7 (revisão de 03/12): até a Fase 3, a fiscalização opera o envio
        // Etapa 3a (07/12): decisões em aberto com o padrão provisório (docs/02 ParametrosDto).
        DescontoVaFalta = true, // Q27.1
        MeioPeriodoSemBatidaEhAusencia = true, // Q27.2
        DiasLicencaRegistro = 10, // Q27.3
        ImrSobreFaturaPosGlosa = true, // Q18-bis
        FeriasIsentasGeramGlosa = false, // Q28
        FeriadosExtras = [],
        ToleranciaValoresReais = 0.05m, // R19, como o Conferidor
        LimiteJornadaContinuaMinutos = 360, // v0.8: R12 ampliada (6 horas seguidas sem intervalo)
        ToleranciaJornadaContinuaMinutos = 10, // Q34 (provisório)
    };

    /// <summary>
    /// Parâmetros gravados com o IMR antigo (sem os 12 indicadores da D29): devolve uma cópia com os pontos e as faixas
    /// do modelo oficial e o resto igual. Já no modelo novo (inclusive editado pelo gestor): null, nada muda.
    /// </summary>
    public static ParametrosContrato? ComImrDoModeloOficial(ParametrosContrato atuais)
    {
        if (Enum.GetValues<IndicadorImr>().All(atuais.ImrPontos.ContainsKey))
        {
            return null;
        }

        var copia = JsonSerializer.Deserialize<ParametrosContrato>(JsonSerializer.Serialize(atuais))!;
        copia.ImrPontos = PontosImrPadrao();
        copia.ImrFaixas = FaixasImrPadrao();
        return copia;
    }

    /// <summary>C06 (D29): 9 faixas, de 0% (tolerância) a 15%, com 66–74 = 8% (D11).</summary>
    public static List<FaixaImr> FaixasImrPadrao() =>
    [
        new FaixaImr { De = 0, Ate = 25, DescontoPercentual = 0m },
        new FaixaImr { De = 26, Ate = 35, DescontoPercentual = 1m },
        new FaixaImr { De = 36, Ate = 44, DescontoPercentual = 2m },
        new FaixaImr { De = 45, Ate = 54, DescontoPercentual = 4m },
        new FaixaImr { De = 55, Ate = 65, DescontoPercentual = 6m },
        new FaixaImr { De = 66, Ate = 74, DescontoPercentual = 8m },
        new FaixaImr { De = 75, Ate = 90, DescontoPercentual = 10m },
        new FaixaImr { De = 91, Ate = 100, DescontoPercentual = 12m },
        new FaixaImr { De = 101, Ate = null, DescontoPercentual = 15m },
    ];

    /// <summary>Pontos por ocorrência de cada indicador (D29, docs/01 seção 6): leve 2, média 5, grave 12.</summary>
    public static Dictionary<IndicadorImr, int> PontosImrPadrao() => new()
    {
        [IndicadorImr.Cobertura] = 5,
        [IndicadorImr.Cracha] = 2,
        [IndicadorImr.GestaoJornada] = 5,
        [IndicadorImr.DocumentacaoTrabalhista] = 5,
        [IndicadorImr.AtrasoVerbas] = 12,
        [IndicadorImr.ExposicaoInformacao] = 12,
        [IndicadorImr.DocumentacaoNaoApresentada] = 5,
        [IndicadorImr.ControlePonto] = 5,
        [IndicadorImr.PoliticaAssedio] = 12,
        [IndicadorImr.ReservaVagas] = 12,
        [IndicadorImr.QualificacaoTecnica] = 2,
        [IndicadorImr.Lgpd] = 12,
    };

    /// <param name="experiencia">Experiência total mínima, em meses.</param>
    /// <param name="experienciaAdmPublica">Experiência mínima na Administração Pública, em meses.</param>
    private static RequisitosCargo Requisitos(
        Escolaridade escolaridade,
        int experiencia,
        int experienciaAdmPublica,
        string[] cursos,
        bool registro = false,
        bool idioma = false) => new()
    {
        Escolaridade = escolaridade,
        ExigeRegistroProfissional = registro,
        ExigeIdiomaAvancado = idioma,
        ExperienciaMesesMin = experiencia,
        ExperienciaAdmPublicaMesesMin = experienciaAdmPublica,
        Cursos = cursos.ToList(),
    };
}
