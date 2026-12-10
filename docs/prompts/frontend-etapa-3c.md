# Prompt: sessão FRONTEND, etapa 3c (ajustes do piloto de novembro)

> Cole o texto abaixo da linha na sessão do frontend (`C:\dev\medicao-sollo-web`). Pode ser a sessão atual.
>
> **Modelo: Sonnet 5.5. Esforço: médio** (suba para **alto** no modal do visualizador se a mesma coisa der errado duas vezes).
>
> **Antes de colar:** rode o `sincronizar-docs.ps1`. Se a sessão não tiver terminal, o usuário roda os comandos e cola o resultado.

---

Etapa **3c**: ajustes que saíram do piloto de novembro. Leia, nos `docs/` sincronizados:
- `docs/02` **v0.8**: o bloco "Mudanças da v0.8" no topo, as seções 2, 3.5-A, 3.7 e 3.8, e as telas **T03, T05 e T06**;
- `docs/03`: seções 8 e 9.

O backend faz a parte dele em paralelo; aqui tudo é **com mocks**, no formato exato do contrato.

**Regras desta etapa:**
- **Branch `feat/etapa-3c`, criado a partir do `feat/piloto-ux`** (bloco A: visualizador grande e visual da T03), para reaproveitar o modal. O `main` está em produção com o piloto em andamento: **nada vai para o `main` sem a liberação da coordenação.**
- Um commit por passo. Antes de cada commit: `npm.cmd test`, `npm.cmd run lint` e `npm.cmd run build`.
- `docs/` é somente leitura: se o contrato não fechar, pare e me diga.
- Mocks com dados **fictícios**. Valores pela regra do `valoresRestritos`. Formatação pt-BR.
- Pare ao fim de cada passo, com um resumo curto e os comandos.

## Passo 1. Tipos e mocks v0.8

- Enums novos: `NaturezaPendencia`, `SituacaoDocumento`, `ResultadoAusencia` e `"R30"`.
- Tipos: `DocumentosColaboradorDto`, `AusenciaDiaDto`, `PaginaAnexaDto.datas`, `PendenciaDto.natureza` e `evidencias`, `ColaboradorCompetenciaDto.ausencias` e `ParametrosDto.limiteJornadaContinuaMinutos`.
- Mocks de `GET /documentos-por-colaborador`, `GET /ausencias`, `PUT /paginas-anexas` com `datas` e `POST .../cadastrar-colaborador` (201, 409 por CPF existente e 422).
- Cenários dos mocks: os três resultados de ausência, as três naturezas e um colaborador sem cartão.

## Passo 2. T03, atestados com contexto

- **Por colaborador:** o `resumo` e o **mês em quadradinhos**, coloridos pela `situacao` (verde, amarelo, vermelho; cinza para dia sem exigência), com legenda. Filtro "Só com dia sem documento".
- **No modal do visualizador:**
  - a página do atestado **e, ao lado, a página do cartão** (`cartao.paginaPdf`);
  - os quadradinhos clicáveis, que marcam as `datas` enviadas no `PUT`;
  - Confirmar, Trocar e Descartar;
  - avanço automático para o próximo pendente.
- As páginas sem sugestão continuam num grupo próprio.
- Testes.

## Passo 3. T03, linha sem cartão

- Na aba Nomes, a linha `SemSugestao` ganha o botão "Cadastrar a partir da planilha", com um modal que pede o CPF (máscara e validação do dígito verificador no front, só para ajudar; quem decide é o servidor).
- No **409** por CPF existente, oferecer "Ligar ao colaborador existente", que usa o `PUT` do vínculo.
- Testes.

## Passo 4. T05, aba "Ausências e coberturas"

- Aba ao lado da tabela de colaboradores, ativa em `?aba=`.
- Contadores por resultado, com a soma de `valorGlosa`.
- Tabela com selos de documento e de resultado, a explicação e os filtros, com `Pendente` primeiro.
- Clicar abre a T06 no dia.
- "Restrito" quando `valoresRestritos`.
- Testes.

## Passo 5. T06, ausências, natureza e evidências

- **Bloco "Ausências do mês"** com o resultado e a explicação. Clicar num dia do calendário destaca a ausência.
- **Pendências:** selo de natureza (Comprovada, Indício, Esclarecimento) e evidências como links que abrem o visualizador na página.
- Testes.

## Passo 6. Fechamento

- Testes, lint e build.
- `git push` **do branch**.
- Briefing para a coordenação: commits, o que ficou com mock, divergências com o contrato e pendências.
- **Sem merge no `main`.**
