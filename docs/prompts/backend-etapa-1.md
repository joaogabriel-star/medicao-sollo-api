# Prompt: sessão BACKEND, etapa 1 (fundação)

> Cole todo o texto abaixo da linha numa sessão do Claude Code aberta em `C:\dev\medicao-sollo-api`.
>
> **Modelo: Opus 5.5.** Escolha no seletor de modelo do app antes de colar, ou digite `/model claude-opus-5-5`.
> **Por quê:** esta etapa define a fundação de todo o backend: modelo de domínio com 15 entidades, máquina de estados, autenticação, permissões e auditoria. Um erro de desenho aqui se espalha pelas etapas seguintes, então vale o modelo mais forte.
> Se a sessão travar em ajustes pequenos depois de entregar (um teste quebrado, um erro de compilação), você pode trocar para o Sonnet 5.5 nesses ajustes.

---

Vamos construir o backend do sistema **Medição Sollo**. Ele automatiza a conferência da medição mensal do contrato de terceirização CA 22/2025, entre o Ministério das Cidades e a Sollo Serviços. Estou aprendendo, então **trabalhe em passos pequenos, explique brevemente cada decisão importante e faça um commit ao fim de cada passo**, com mensagens no padrão Conventional Commits.

## Leitura obrigatória antes de começar

- `docs/01-escopo-mvp.md`: escopo, decisões (D), regras (R), cálculos (C) e entidades (seção 10).
- `docs/02-api-e-telas.md`: **contrato da API**, com convenções, enums e DTOs. É o acordo com o frontend.

**Os arquivos em `docs/` são somente leitura para você.** Eles são cópias de uma fonte mantida em outro lugar. Se achar que o contrato precisa mudar, **pare e me diga** o que mudar e por quê. Não altere os DTOs por conta própria.

## Stack

- .NET 10 (LTS), ASP.NET Core Web API com **Controllers** (sem minimal APIs, para manter as rotas explícitas).
- EF Core com Npgsql (PostgreSQL). Migrations neste repositório.
- Autenticação JWT Bearer. Hash de senha com `PasswordHasher<T>` do ASP.NET Core Identity (sem o Identity completo).
- OpenAPI nativo (`Microsoft.AspNetCore.OpenApi`) e uma interface de documentação (Scalar), só em Development.
- Testes com xUnit. Use FluentAssertions ou Shouldly, à sua escolha, e justifique.
- Banco local em **Docker** (`docker-compose.yml` com `postgres:17`). O Supabase só entra na etapa de deploy.

## Estrutura da solução

```
MedicaoSollo.sln
src/
  MedicaoSollo.Domain/          entidades, enums, máquina de estados, sem dependência de EF
  MedicaoSollo.Infrastructure/  DbContext, configurações EF, migrations, seed
  MedicaoSollo.Api/             controllers, DTOs (exatamente os do docs/02), auth, middlewares
tests/
  MedicaoSollo.Tests/
docker-compose.yml
CLAUDE.md
```

## Entregas da etapa 1

1. **Solução e projetos** com a estrutura acima, mais `.gitignore` (.NET), `.editorconfig` e `README.md` com instruções para rodar.
2. **Domínio:** todas as entidades da seção 10 do `docs/01`, os enums da seção 2 do `docs/02` e a **máquina de estados da competência** (seção 3.4 do `docs/02`) como lógica de domínio pura. A máquina deve ter um método que, dado o status e o perfil, devolve as `acoesPermitidas`.
3. **Persistência:**
   - DbContext e configurações (Fluent API);
   - convenção de nomes `snake_case` nas tabelas;
   - `decimal(18,2)` para dinheiro e `decimal(18,6)` para valores intermediários;
   - **migration inicial**.
4. **Seed** (seção 7 do `docs/02`, só a parte de cadastros):
   - contrato CA 22/2025;
   - os 8 cargos, com os valores da seção 9 do `docs/01` (vigentes desde 2026-08-01), os requisitos do Anexo I resumidos na mesma seção e os aliases (ex.: "ASS. ADMINISTRATIVO", "TEC SECRETARIADO", "SECRETARIA EXECUTIVA");
   - os parâmetros padrão (`ParametrosDto`: divisor 8,8, percentuais da D16, faixas do IMR da D11, tolerância 0 da D12, 60 min da R18, cargos sem cobertura nas férias da R17, glosa de dispensa a partir de "2026-09" da D5);
   - um usuário por perfil (`sollo@teste.local`, `operador@teste.local`, `fiscal@teste.local`, `gestor@teste.local`, `leitura@teste.local`), com a senha vinda da variável de ambiente `SEED_DEFAULT_PASSWORD`.
   - O seed é **idempotente**: pode rodar várias vezes sem duplicar.
5. **Infra da API:**
   - JSON em camelCase, **enums como string** e `ProblemDetails` para todos os erros;
   - CORS configurável por variável de ambiente (`Cors__Origins`, padrão `http://localhost:5173`);
   - porta local `http://localhost:5080`.
6. **Autenticação e autorização:**
   - `POST /api/v1/auth/login` e `GET /api/v1/auth/me` (seção 3.1);
   - o JWT carrega `sub`, `perfil` e `contratoIds`;
   - **policies** por perfil, seguindo a matriz da seção 6 do `docs/02`;
   - o usuário só acessa os contratos listados em `contratoIds`.
7. **Auditoria (`LogAcesso`):**
   - um filtro ou middleware grava usuário, perfil, ação (método + rota), entidade, id, IP e data e hora;
   - grava em toda escrita e em todo GET que devolve dados de colaborador (cláusula 11.10 do contrato, ver o `docs/01`);
   - `GET /api/v1/auditoria`, só para o Gestor.
8. **Endpoints da etapa 1:**
   - seção 3.2: contratos e parâmetros;
   - seção 3.3: cargos e colaboradores. A lista de colaboradores pode começar vazia;
   - seção 3.4: só `GET` de lista, `POST` de criação e `GET` de detalhe da competência, com `acoesPermitidas` preenchido. Os demais `POST` de transição ficam para a etapa 4, mas a máquina de estados já fica pronta e testada no domínio.
9. **Testes:**
   - máquina de estados: todas as transições válidas e inválidas, e as `acoesPermitidas` por perfil;
   - login: credencial válida, inválida e token expirado;
   - autorização: a Sollo não consegue `PUT /parametros`, por exemplo;
   - seed idempotente.
10. **`CLAUDE.md`** na raiz, com as convenções deste repositório, para as próximas sessões:
    - como rodar;
    - estrutura;
    - regras: `decimal` e nunca `double` para dinheiro; nunca dados reais no repositório; `docs/` somente leitura; os DTOs seguem o `docs/02`.

## Regras importantes

- **Dinheiro sempre `decimal`.** Nunca use `double` ou `float` em cálculo financeiro.
- **Nunca coloque dados pessoais reais no repositório.** O protótipo usa só dados anonimizados (D8: CPF terminado em XX, último sobrenome só com a inicial). Coloque no `.gitignore` uma pasta `dados-locais/`, para eventuais arquivos de teste.
- Segredos (chave JWT, senha do seed, connection string) só por variável de ambiente ou `dotnet user-secrets`. **Nunca** no `appsettings.json` versionado.
- Não implemente nesta etapa: o parser do PDF de ponto, a importação da planilha, uploads, regras R01–R18, cálculos C01–C06, pendências e saídas. Isso vem nas próximas etapas.

## Critério de pronto

Eu devo conseguir, seguindo o README:
1. `docker compose up -d` para subir o Postgres;
2. aplicar a migration e o seed;
3. `dotnet run --project src/MedicaoSollo.Api`;
4. abrir a documentação OpenAPI, fazer login com `gestor@teste.local` e chamar `GET /api/v1/contratos/{id}/cargos`, vendo os 8 cargos com valores;
5. criar uma competência `2026-09` com o usuário Sollo e vê-la na lista com `status: "Rascunho"` e `acoesPermitidas` coerentes;
6. `dotnet test` passando.

No final, me dê um **resumo**: o que foi feito, como rodar, quais decisões você tomou e por quê, e o que ficou pendente.
