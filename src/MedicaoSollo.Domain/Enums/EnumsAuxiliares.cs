namespace MedicaoSollo.Domain.Enums;

// Enums que aparecem como literais dentro dos DTOs do docs/02 (não na seção 2).

/// <summary>
/// LinhaMedicaoDto.semaforo (docs/02 seção 3.7). A ordem importa: "-semaforo" (padrão da T04) põe Vermelho primeiro.
/// Vermelho = pendência (severidade Pendencia) Aberta ou Respondida; Amarelo = só avisos abertos; Verde = nada.
/// </summary>
public enum Semaforo
{
    Verde,
    Amarelo,
    Vermelho,
}

/// <summary>Escolaridade (CargoDto.requisitos e ColaboradorDto.qualificacoes).</summary>
public enum Escolaridade
{
    Medio,
    Tecnico,
    Superior,
    PosGraduacao,
}

/// <summary>Layout do cartão de ponto (docs/01 seção 5.2).</summary>
public enum LayoutCartao
{
    Simples,
    Estendido,
}

/// <summary>Ponta da cobertura lida no ponto: "Cob.:" no titular, "Sub.:" no ferista.</summary>
public enum TipoCoberturaPonto
{
    Cob,
    Sub,
}

/// <summary>
/// Interpretação de um dia do cartão. Quando é <see cref="Ocorrencia"/>, o tipo fica em
/// <c>DiaPonto.TipoOcorrencia</c>. O DTO junta os dois num único campo (tipoInterpretado).
/// </summary>
public enum TipoDiaPonto
{
    Normal,
    FolgaEscala,
    SemRegistro,
    Ocorrencia,

    /// <summary>Feriado ou ponto facultativo marcado no cartão (07/12; docs/02 DiaPontoDto.tipoInterpretado).</summary>
    Feriado,
}

/// <summary>"Planilha" | "Ponto" | "Anexo" em ErroImportacaoDto.arquivo (docs/02 seção 3.6).</summary>
public enum ArquivoErroImportacao
{
    Planilha,
    Ponto,
    Anexo,
}

/// <summary>Origem do item do IMR (ImrDto.itens.origem).</summary>
public enum OrigemItemImr
{
    Automatico,
    Manual,
}

/// <summary>Campos da linha de medição que aceitam ajuste manual (AjusteManualDto.campo).</summary>
public enum CampoAjustavel
{
    FaltaDias,
    FaltaHoras,
    FaltaMinutos,
    CoberturaDias,
    VaDias,
    VtValor,
}
