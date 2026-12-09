namespace MedicaoSollo.Domain.Enums;

/// <summary>v0.8 (docs/02 seção 3.7): efeito de um dia de ausência na fatura. O sistema sugere; a fiscalização decide.</summary>
public enum ResultadoAusencia
{
    SemGlosa,
    Glosa,
    Pendente,
}

/// <summary>Por que o dia entrou na lista de ausências (<c>AusenciaDia</c>).</summary>
public enum OrigemAusenciaDia
{
    /// <summary>Ocorrência reconhecida no ponto (atestado, falta, férias, abono, compensação, meio período...).</summary>
    Ocorrencia,

    /// <summary>O ponto traz um motivo fora da tabela de códigos: tratado como ausência (<c>motivo: "NaoReconhecido"</c>).</summary>
    NaoReconhecido,

    /// <summary>Dia útil com carga, sem batida e sem motivo (<c>motivo: "SemRegistro"</c>).</summary>
    SemMarcacao,

    /// <summary>O cartão não tem a linha do dia (<c>motivo: "SemRegistro"</c>).</summary>
    SemRegistro,
}

/// <summary>Ausência que não vira falta na linha da medição (não exige cobertura, ou D5).</summary>
public enum IsencaoAusencia
{
    /// <summary>Meio período com batida (D14/R10): não é ausência no posto.</summary>
    MeioPeriodo,

    /// <summary>Férias de cargo sem cobertura de férias, com o Q28 desligado (R17).</summary>
    FeriasR17,

    /// <summary>Dispensa antes da competência de <c>vigenciaGlosaDispensa</c> (D5).</summary>
    DispensaAntesVigencia,
}
