namespace MedicaoSollo.Domain.Enums;

/// <summary>
/// O que a pendência é, na linguagem da fiscalização (docs/02 seção 2, v0.8, D32). Nada é glosado sem decisão da
/// fiscalização. Natureza padrão de cada regra na tabela da seção 3.8.
/// </summary>
public enum NaturezaPendencia
{
    /// <summary>O próprio documento mostra o problema (ponto sem cobertura, sem assinatura, batidas sem intervalo).</summary>
    Comprovada,

    /// <summary>Sinal que precisa de verificação (escolaridade presumida, possível desvio de função).</summary>
    Indicio,

    /// <summary>Depende de documento ou explicação da empresa (atestado não localizado, dispensa sem e-mail).</summary>
    Esclarecimento,
}
