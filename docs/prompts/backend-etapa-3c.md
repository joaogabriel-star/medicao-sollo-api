# Prompt: sessão BACKEND, etapa 3c (ajustes do piloto de novembro)

> Cole o texto abaixo da linha na sessão do backend (`C:\dev\medicao-sollo-api`). Pode ser a sessão atual.
>
> **Modelo: Opus 5.5. Esforço: alto.**
>
> **Antes de colar:** rode o `sincronizar-docs.ps1`.

---

Etapa **3c**: ajustes que saíram do piloto de novembro e dos pedidos da autora do Conferidor. Leia, nos `docs/` sincronizados:
- `docs/02` **v0.8**: o bloco "Mudanças da v0.8" no topo e as seções 2, 3.2, 3.5-A, 3.7 e 3.8;
- `docs/01`: **D32**, R12, R14 e **R30**;
- `docs/03`: seções 8 e 9.

Tudo é **acréscimo**: nenhum campo existente muda de tipo.

**Regras desta etapa:**
- **Branch `feat/etapa-3c`.** O `main` está em produção na Railway, com o piloto em andamento. **Nada vai para o `main`, e nenhum deploy acontece, sem a liberação da coordenação.**
- Um commit por passo, com testes (`TESTS_DB` no Neon). `docs/` é somente leitura: se o contrato não fechar, pare e me diga o que mudar e por quê.
- Dados reais só em `dados-locais/`, nunca no Git, em teste ou em log. Textos de pendência e de explicação **sem nome nem CPF**.
- Todo `GET` novo com dado pessoal é auditado. `valorGlosa` segue o `valoresRestritos`.
- Pare ao fim de cada passo, com um resumo curto.

## Passo 0. Leitura (sem código)

Em no máximo 15 linhas, me diga:
- onde cada item entra no código;
- as migrations necessárias;
- as dúvidas, **cada uma com uma proposta de resposta**.

Se não houver dúvida que bloqueie, siga direto para o passo 1.

## Passo 1. Natureza e evidências das pendências

- `PendenciaDto.natureza` e `evidencias`, com a natureza padrão e as evidências por regra (tabelas da seção 3.8).
- R07: `Indicio` com escolaridade presumida e `Comprovada` com escolaridade cadastrada.
- Pendência manual exige `natureza` no `POST`.
- Pendências que já existem no banco recebem a natureza padrão da regra na migration.

## Passo 2. R12 ampliada e R30

- R12: trecho contínuo acima de `limiteJornadaContinuaMinutos` (360, novo em `ParametrosDto`), em qualquer jornada. O texto da pendência traz a data e os horários. A advertência a partir da 3ª ocorrência continua.
- R30: aviso para batidas em número ímpar, fora de ordem ou repetidas no mesmo minuto.
- Testes com cartões fictícios:
  - 08:00–12:00 / 13:00–17:00 → nada;
  - 07:00–14:00 sem pausa → R12;
  - 3 batidas → R30;
  - carga 06:00 com 2 batidas de 6 h exatas → nada (o limite é "acima de").

## Passo 3. Linha sem cartão

- `POST .../vinculos/{id}/cadastrar-colaborador` (seção 3.5-A): CPF validado, 201, 409 e 422 como no contrato, transação e auditoria.
- R14: sem pendência para o demitido **sem nenhum dia útil trabalhado** no mês.
- Testes dos dois.

## Passo 4. Atestados com contexto

- `GET /documentos-por-colaborador`, calculado na leitura, com o `resumo` sem nome.
- `PaginaAnexaDto.datas`.
- `PUT /paginas-anexas` com `datas` opcional (422 para data sem ocorrência que exija documento). A ligação automática continua quando `datas` não vier.
- Testes: o dia passa de `Sugerido` para `Comprovado` ao confirmar, **sem reprocessar**.

## Passo 5. Ausências e coberturas por dia

- `GET /ausencias` e `ColaboradorCompetenciaDto.ausencias`, com o `resultado` seguindo **exatamente** a tabela "Como o resultado do dia é decidido" (seção 3.7).
- `explicacao` em frase pronta, sem nome.
- `valorGlosa` = valor do dia (E/d, ou a fração), `null` quando `SemGlosa` ou com `valoresRestritos`.
- Teste por linha da tabela, mais um teste com a Sollo restrita.
- Confira que a soma de `valorGlosa` dos dias `Glosa` bate com a glosa da linha da medição. Se não bater, explique por quê (horas e minutos, ajustes) antes de seguir.

## Passo 6. Rodada de novembro (só contagens)

- Rode novembro **em memória** com os arquivos de `dados-locais/2026-11`, como fez com agosto, **antes e depois** da 3c.
- Traga contagens por regra (inclusive R12 antiga × nova e R30) e por `resultado` de ausência, mais a natureza das pendências.
- Nada gravado, nenhum nome.

## Passo 7. Fechamento

- Testes completos com `TESTS_DB`.
- `git push` **do branch**.
- Briefing para a coordenação: commits, migrations, o que mudou para o front, divergências com o contrato e pendências.
- **Não faça merge nem deploy.**
