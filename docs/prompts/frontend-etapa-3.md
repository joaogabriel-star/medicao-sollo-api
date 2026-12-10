# Prompt: sessão FRONTEND, etapa 3 (T05 Conferência e T06 Colaborador no mês)

> Cole todo o texto abaixo da linha numa sessão **nova** do Claude Code aberta em `C:\dev\medicao-sollo-web`.
>
> **Modelo: Sonnet 5.5. Esforço: médio.** Suba para **alto** no calendário da T06 se a sessão errar a mesma coisa duas vezes.
>
> **Antes de colar:** rode o `sincronizar-docs.ps1`. O backend está fazendo a etapa 3a em paralelo; esta sessão trabalha **com mocks**.

---

Este projeto é o sistema **Medição Sollo**. Leia `docs/00-contexto-projeto.md`, `docs/01-escopo-mvp.md` (seções 6 e 7, D27 e D29), `docs/02-api-e-telas.md` (seções 2, **3.7, 3.8, 3.10**, as telas **T05 e T06** e a matriz de permissões) e `docs/03-conferidor-referencia.md` (seção 7, ideias de tela). Os arquivos em `docs/` são **somente leitura**: se o contrato precisar mudar, pare e me diga o que e por quê.

A etapa 2 do front está fechada (T03). Nesta etapa: **T05 Conferência** e **T06 Colaborador no mês**, com mocks.

Estou aprendendo: passos pequenos, explique brevemente cada decisão, **um commit por tema**, e **pare ao fim de cada passo**. Antes de cada commit: `npm.cmd test`, `npm.cmd run lint` e `npm.cmd run build`.

## Passo 0. Limpeza

1. `git status` e `git log --oneline -5`.
2. Se ainda existirem, apague o `.env.local` e a pasta `%TEMP%\medicao-teste` (sobras do teste contra o backend real), para o dev voltar aos mocks.

## Passo 1. Tipos e mocks

1. Atualize `src/api/types.ts` com o que mudou no contrato: `RegraId` com `"R21"`, `IndicadorImr` com os 12 indicadores (D29), e confira `LinhaMedicaoDto`, `TotaisMedicaoDto`, `ColaboradorCompetenciaDto`, `DiaPontoDto`, `OcorrenciaDto`, `CoberturaDto`, `PendenciaDto` e `ImrDto` contra o `docs/02`.
2. Mocks MSW de `GET /medicao`, `/medicao/totais`, `/colaboradores/{id}`, `/pendencias`, `/pendencias/{id}` e `/imr`, com dados **fictícios**: uns 30 colaboradores em estados variados (verde, amarelo, vermelho; com e sem glosa; com coberturas recebidas e realizadas; um com ajuste).

Commit.

## Passo 2. T05 Conferência

Siga a T05 do `docs/02`: tabela com semáforo, filtros, ordenação, **vermelhos primeiro**, e clique abrindo a T06. Ideia central: a fiscalização trabalha de cima para baixo e para quando os vermelhos acabam (o Conferidor faz o mesmo: mostra só erros e dúvidas). Valores pela regra do `valoresRestritos`. Testes. Commit.

## Passo 3. T06 Colaborador no mês

Siga a T06: as três colunas (calendário, dados, documentos e pendências).
- **Calendário:** uma célula por dia, cor por tipo, passar o mouse mostra batidas, saldos e a `observacaoBruta`; dias com pendência com borda vermelha.
- **Documentos:** reaproveite o visualizador da T03 (página certa do PDF).
- Nesta etapa as **ações** (ajustar, criar pendência, decidir) aparecem **desabilitadas** com a dica "disponível na próxima etapa", porque o backend só as implementa na etapa 4.

Testes. Commit.

## Passo 4. Ajustes pendentes da T03 (se ainda faltar algo)

Confira se todos os itens de "Ajustes de fluxo planejados" da T03 estão feitos. Termine o que faltar, um commit por item.

## Passo 5. Fechamento

`npm.cmd test`, lint, build e `npm.cmd run dev`; `git push`; e um **briefing para a coordenação**: commits, o que ficou com mock, divergências com o contrato e pendências.

## Regras permanentes

- Os tipos espelham o `docs/02`; não renomeie campos.
- Permissões vêm de `acoesPermitidas`; valores, de `valoresRestritos`.
- `docs/` é somente leitura. Formatação sempre pt-BR.
- Nada de dados reais, nem nos mocks.
