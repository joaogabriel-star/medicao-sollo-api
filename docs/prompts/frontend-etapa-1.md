# Prompt: sessão FRONTEND, etapa 1 (fundação)

> Cole todo o texto abaixo da linha numa sessão do Claude Code aberta em `C:\dev\medicao-sollo-web`.
>
> **Modelo: Sonnet 5.5.** Escolha no seletor de modelo do app antes de colar, ou digite `/model claude-sonnet-5-5`.
> **Por quê:** esta etapa é estrutura de projeto bem especificada (Vite, rotas, login, layout, uma tabela, mocks). Os tipos e as regras já estão definidos no `docs/02`, então há pouca decisão de arquitetura em aberto. O Sonnet faz isso bem e mais rápido.
> Se a sessão errar repetidamente algo conceitual (por exemplo, a regra de visibilidade ou o uso de `acoesPermitidas`), troque para o Opus 5.5.

---

Vamos construir o frontend do sistema **Medição Sollo**. Ele automatiza a conferência da medição mensal do contrato de terceirização CA 22/2025, entre o Ministério das Cidades e a Sollo Serviços. Estou aprendendo, então **trabalhe em passos pequenos, explique brevemente cada decisão importante e faça um commit ao fim de cada passo**, com mensagens no padrão Conventional Commits.

## Leitura obrigatória antes de começar

- `docs/01-escopo-mvp.md`: contexto do negócio, perfis (seção 3) e estados da competência (seção 4).
- `docs/02-api-e-telas.md`: **contrato da API** (convenções, enums, DTOs) e **telas** (seção 4). É o acordo com o backend.

**Os arquivos em `docs/` são somente leitura para você.** Eles são cópias de uma fonte mantida em outro lugar. Se achar que o contrato precisa mudar, **pare e me diga** o que mudar e por quê.

## Stack

- Vite + React + TypeScript (modo `strict`).
- React Router (rotas de dados) e TanStack Query (cache e requisições).
- **Mantine** como biblioteca de componentes. Ela já traz tabela, modal, dropzone, notificações e datas, e cabe bem num sistema denso em dados. Use a versão estável mais recente.
- **MSW (Mock Service Worker)** para simular a API. Isso deixa o front avançar sem esperar o backend.
- Vitest + Testing Library. ESLint + Prettier.
- Sem bibliotecas de estado global além do TanStack Query e de um contexto de autenticação.

## Estrutura sugerida

```
src/
  api/
    client.ts        fetch com base URL, token, tratamento de ProblemDetails
    types.ts         enums e DTOs, transcritos FIELMENTE do docs/02
    endpoints/       funções por recurso (auth.ts, competencias.ts…)
  mocks/
    handlers.ts      handlers MSW que devolvem DTOs válidos
    data/            dados fictícios anonimizados
  auth/              AuthProvider, useAuth, rota protegida
  components/        StatusBadge, Dinheiro, BotoesAcoes, TabelaPaginada, ModalJustificativa
  features/
    login/           T01
    competencias/    T02
  layout/            AppShell (cabeçalho, menu lateral, faixa de protótipo)
  utils/format.ts    moeda, data, CPF, horas (pt-BR)
CLAUDE.md
```

## Entregas da etapa 1

1. **Projeto** com a estrutura acima, mais `.gitignore`, `README.md` (como rodar, com e sem mock) e `.env.example`:
   - `VITE_API_URL=http://localhost:5080/api/v1`;
   - `VITE_USE_MOCKS=true`.
2. **Tipos:** todos os enums da seção 2 e todos os DTOs da seção 3 do `docs/02`, em `src/api/types.ts`. **Transcreva fielmente**, sem renomear campos.
3. **Cliente HTTP:**
   - injeta o `Authorization: Bearer`;
   - converte `application/problem+json` num erro tipado;
   - redireciona para o login quando recebe 401;
   - mostra uma notificação Mantine nos demais erros.
4. **Autenticação:**
   - `AuthProvider` que guarda o token em `sessionStorage`, carrega `/auth/me` ao iniciar e expõe `usuario` e `perfil`;
   - rotas protegidas;
   - logout.
5. **Layout (AppShell):**
   - cabeçalho com o nome do usuário, o perfil e o botão Sair;
   - menu lateral com Competências e Cadastros (Auditoria só aparece para o Gestor);
   - **faixa fixa "Ambiente de protótipo: dados anonimizados"**.
6. **T01 Login** (seção 4 do `docs/02`).
7. **T02 Competências:**
   - tabela com mês, `StatusBadge`, total faturável, glosa, pendências (abertas/respondidas) e data de atualização;
   - **regra de visibilidade:** para o perfil Sollo, as colunas de valores (glosa) ficam ocultas enquanto o status não for `Fechada` ou posterior (seção 3.7 do `docs/02`). Centralize essa regra numa função testada, por exemplo `podeVerValores(perfil, status)`;
   - botão "Nova competência", só para a Sollo, que abre um modal pedindo o mês;
   - clicar numa linha navega para `/competencias/:id`. Por enquanto, essa rota mostra uma página "em construção" com o `CompetenciaDetalheDto` e os botões de `BotoesAcoes`.
8. **Componentes base:**
   - `StatusBadge`: cor por status;
   - `Dinheiro`: formata como `R$ 2.642.526,52` usando `Intl` pt-BR;
   - `BotoesAcoes`: renderiza **somente** o que vier em `acoesPermitidas`. Nunca deduza permissões no front;
   - `ModalJustificativa`: texto obrigatório com mínimo de 10 caracteres.
9. **Mocks MSW:**
   - handlers para `POST /auth/login` (os 5 usuários de teste, um por perfil: `sollo@teste.local`, `operador@teste.local`, `fiscal@teste.local`, `gestor@teste.local` e `leitura@teste.local`, todos com a senha `teste123` **somente no mock**), `GET /auth/me`, `GET /contratos`, `GET /contratos/:id/competencias`, `POST /contratos/:id/competencias` e `GET /competencias/:id`;
   - dados fictícios com competências em vários status (`Fechada` 07/2026, `EmSaneamento` 08/2026, `Rascunho` 09/2026), para exercitar a regra de visibilidade;
   - o mock deve devolver `acoesPermitidas` coerentes com a máquina de estados da seção 3.4.
10. **Testes:** `Dinheiro`, `podeVerValores`, `BotoesAcoes` (renderiza só as ações recebidas) e o fluxo de login com MSW.
11. **`vercel.json`** com o rewrite de SPA (todas as rotas para `index.html`), já preparado para o deploy.
12. **`CLAUDE.md`** na raiz, com as convenções deste repositório:
    - como rodar;
    - estrutura;
    - regras: tipos espelham o `docs/02`; permissões vêm do backend (`acoesPermitidas`); formatação sempre pt-BR; nunca dados reais; `docs/` somente leitura.

## Regras importantes

- **Toda a interface em português do Brasil.** Datas em `dd/mm/aaaa`, moeda em `R$`, competência exibida como "Agosto/2026".
- **O front não decide permissão.** Ele esconde botões para conforto visual, mas quem autoriza é o backend.
- **Nunca coloque dados pessoais reais** em mocks, testes ou commits. Os dados fictícios seguem a D8: CPF terminado em XX (ex.: `123.456.789-XX`) e último sobrenome só com a inicial (ex.: "Maria Souza L.").
- Não implemente nesta etapa as telas T03 a T10. Elas vêm nas próximas etapas.
- Acessibilidade básica: labels em todos os campos, foco visível, contraste adequado.

## Critério de pronto

Eu devo conseguir, seguindo o README:
1. `npm install` e `npm run dev` com `VITE_USE_MOCKS=true`;
2. entrar com `gestor@teste.local` e ver as 3 competências, com valores;
3. sair, entrar com `sollo@teste.local` e ver a glosa **oculta** em 08/2026 e 09/2026 e **visível** em 07/2026; criar a competência 10/2026;
4. ver os botões de ação mudarem conforme o perfil e o status na página da competência;
5. `npm test` e `npm run lint` passando, e `npm run build` sem erros.

No final, me dê um **resumo**: o que foi feito, como rodar, quais decisões você tomou e por quê, e o que ficou pendente.
