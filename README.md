# Medição Sollo: API

Backend do sistema que automatiza a conferência da medição mensal do contrato **CA 22/2025**
(Ministério das Cidades × Sollo Serviços).

- Escopo, decisões (D), regras (R) e cálculos (C): [`docs/01-escopo-mvp.md`](docs/01-escopo-mvp.md)
- **Contrato da API** (endpoints, enums e DTOs): [`docs/02-api-e-telas.md`](docs/02-api-e-telas.md)

> Ambiente de protótipo: **só dados anonimizados** (D8). Nunca coloque dados pessoais reais neste repositório.
> Arquivos de teste locais ficam em `dados-locais/`, que está no `.gitignore`.

## Stack

.NET 10 · ASP.NET Core Web API (Controllers) · EF Core 10 + Npgsql (PostgreSQL 17) · JWT Bearer ·
OpenAPI nativo + Scalar (só em Development) · xUnit + Shouldly.

## Pré-requisitos

- [.NET SDK 10](https://dotnet.microsoft.com/download)
- **Dois bancos PostgreSQL**, separados:
  - **Desenvolvimento**: projeto Supabase `medicao-sollo-dev`, pelo **Session pooler** (porta 5432).
  - **Testes**: banco dedicado `medicao-sollo-testes` no Neon, com **conexão direta** (sem pooling).
    **Ele é apagado e recriado a cada `dotnet test`**, então nunca aponte para um banco com dados que importam.
- Alternativa local: Docker Desktop com o `docker-compose.yml` (Postgres 17). Veja o fim da seção "Como rodar".

## Como rodar (primeira vez)

Os comandos abaixo são para PowerShell, na raiz do repositório.

### 1. Escolher o banco de desenvolvimento

Use a connection string do Supabase (Session pooler) no formato chave=valor do Npgsql, com `SSL Mode=Require`.
URL `postgresql://...` **não** funciona.

> **Alternativa com Docker** (Postgres 17 local): `Copy-Item .env.example .env`, troque `POSTGRES_PASSWORD` no `.env`,
> rode `docker compose up -d` e use `Host=localhost;Port=5432;Database=medicao_sollo;Username=medicao;Password=...`.

### 2. Configurar os segredos (fora do repositório)

Os segredos ficam no `dotnet user-secrets`, guardado no seu perfil de usuário e nunca no Git.
Troque `[SENHA]` e os demais marcadores pelos valores reais **só no seu terminal**.

```powershell
dotnet user-secrets --project src/MedicaoSollo.Api set "ConnectionStrings:Default" "Host=[HOST_DO_POOLER];Port=5432;Database=postgres;Username=[USUARIO];Password=[SENHA];SSL Mode=Require"
dotnet user-secrets --project src/MedicaoSollo.Api set "Jwt:Chave" "COLE_AQUI_UMA_CHAVE_ALEATORIA"
dotnet user-secrets --project src/MedicaoSollo.Api set "SEED_DEFAULT_PASSWORD" "UMA_SENHA_PARA_OS_USUARIOS_DE_TESTE"
```

Armazenamento de arquivos (planilha, PDF de ponto e anexos), numa pasta **fora do repositório**:

```powershell
dotnet user-secrets --project src/MedicaoSollo.Api set "Armazenamento:Pasta" "C:\dev\medicao-sollo-arquivos"
dotnet user-secrets --project src/MedicaoSollo.Api set "Armazenamento:ChaveUrl" "[CHAVE_ALEATORIA]"
```

A `ChaveUrl` assina as URLs temporárias de download (5 min). Gere-a com o mesmo comando da chave JWT abaixo,
mas **use outro valor**. Sem esses dois segredos a API não sobe.

Para gerar uma chave JWT aleatória (com no mínimo 32 bytes):

```powershell
$b = New-Object byte[] 48; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); [Convert]::ToBase64String($b)
```

Em servidor (Railway), use variáveis de ambiente com `__` no lugar de `:`:
`ConnectionStrings__Default`, `Jwt__Chave`, `SEED_DEFAULT_PASSWORD`, `Armazenamento__Pasta`, `Armazenamento__ChaveUrl`,
`Cors__Origins`.

### 3. Restaurar as ferramentas e compilar

```powershell
dotnet tool restore     # instala o dotnet-ef na versão fixada em .config/dotnet-tools.json
dotnet build
```

### 4. Migration inicial (só se a pasta `Persistencia/Migrations` ainda não existir)

```powershell
dotnet ef migrations add Inicial --project src/MedicaoSollo.Infrastructure --startup-project src/MedicaoSollo.Api --output-dir Persistencia/Migrations
```

> Se o comando reclamar da connection string, rode antes `$env:ASPNETCORE_ENVIRONMENT="Development"`.
> Os user-secrets só são lidos no ambiente Development.

### 5. Aplicar a migration e rodar o seed

```powershell
dotnet run --project src/MedicaoSollo.Api -- seed
```

O comando aplica as migrations pendentes, cria os cadastros (contrato, 8 cargos com valores, parâmetros padrão e
5 usuários) e sai. Pode rodar quantas vezes quiser: o seed é **idempotente**.

Alternativa só para a migration: `dotnet ef database update --project src/MedicaoSollo.Infrastructure --startup-project src/MedicaoSollo.Api`.

### 6. Subir a API

```powershell
dotnet run --project src/MedicaoSollo.Api
```

- API: <http://localhost:5080>
- Documentação interativa (Scalar): <http://localhost:5080/scalar>
- Documento OpenAPI: <http://localhost:5080/openapi/v1.json>

### 7. Testar pelo Scalar

1. `POST /api/v1/auth/login` com `{ "email": "gestor@teste.local", "senha": "<SEED_DEFAULT_PASSWORD>" }`.
2. Copie o `token` da resposta e cole em **Authentication → Bearer**.
3. `GET /api/v1/contratos` → copie o `id` do contrato 22/2025.
4. `GET /api/v1/contratos/{contratoId}/cargos` → os 8 cargos com valores.
5. Faça login como `fiscal@teste.local` e chame `POST /api/v1/contratos/{contratoId}/competencias` com `{ "mes": "2026-09" }`
   (com `solloOperaEnvio` desligado, a Sollo recebe 403).
6. `GET /api/v1/contratos/{contratoId}/competencias` → `status: "Rascunho"`. No detalhe (`GET /api/v1/competencias/{id}`), o Fiscal vê
   `acoesPermitidas: ["processar", "enviar"]` e a Sollo vê `[]`.
7. Envie a planilha e o PDF de ponto (`/arquivos/planilha` e `/arquivos/ponto`), chame `POST /api/v1/competencias/{id}/processar`,
   confirme os vínculos pendentes e então `POST .../enviar` e `POST .../iniciar-conferencia`.
   **Use só arquivos anonimizados** no banco de desenvolvimento (D8).

Usuários de teste (todos com a senha `SEED_DEFAULT_PASSWORD`):

| E-mail | Perfil |
|---|---|
| `sollo@teste.local` | Sollo |
| `operador@teste.local` | Operador |
| `fiscal@teste.local` | Fiscal |
| `gestor@teste.local` | Gestor |
| `leitura@teste.local` | Leitura |

## Testes

```powershell
dotnet test
```

> Pare a API (Ctrl+C) antes de `dotnet test` ou `dotnet build`: o processo em execução trava as DLLs.

- **Domínio** (`tests/.../Dominio`): testes puros, sem banco. Cobrem as 450 combinações status × perfil × ação da máquina de estados.
- **Integração** (`tests/.../Integracao`): usam o banco dedicado indicado pela variável de ambiente **`TESTS_DB`**. A cada execução
  a fixture apaga e recria o schema `public`, aplica as migrations e o seed, e chama a API por HTTP (`WebApplicationFactory`).

Para rodar a integração, defina `TESTS_DB` na janela do PowerShell (formato chave=valor do Npgsql, `SSL Mode=Require`):

```powershell
$env:TESTS_DB = "Host=[HOST_DO_NEON];Port=5432;Database=[BANCO];Username=[USUARIO];Password=[SENHA];SSL Mode=Require"
dotnet test
```

- **Sem `TESTS_DB`**, os testes de integração são **ignorados** (aparecem como "ignorado", com a mensagem explicando o motivo)
  e só os de domínio rodam. Para rodar só o domínio: `dotnet test --filter "FullyQualifiedName!~Integracao"`.
- **Trava de segurança:** a fixture se recusa a rodar se `TESTS_DB` apontar para o mesmo servidor, porta, banco e usuário da
  connection string de desenvolvimento.

**Por que Shouldly e não FluentAssertions:** a partir da versão 8, o FluentAssertions exige licença comercial paga para uso
profissional. O Shouldly é MIT, e para um projeto do setor público isso evita problema de licenciamento. A API também é mais
curta (`valor.ShouldBe(esperado)`).

## Estrutura

```
src/
  MedicaoSollo.Domain/          entidades, enums, máquina de estados. Sem EF, sem ASP.NET.
  MedicaoSollo.Infrastructure/  DbContext, configurações EF (Fluent API), migrations, seed
  MedicaoSollo.Api/             controllers, DTOs (os do docs/02), auth JWT, auditoria, ProblemDetails
tests/
  MedicaoSollo.Tests/           xUnit: Dominio/ (puros) e Integracao/ (banco dedicado via TESTS_DB)
docs/                           SOMENTE LEITURA: cópia do escopo e do contrato da API
```

## Endpoints da etapa 1

| Método | Rota | Perfis |
|---|---|---|
| POST | `/api/v1/auth/login` | público |
| GET | `/api/v1/auth/me` | todos |
| GET | `/api/v1/contratos` · `/api/v1/contratos/{id}` | todos |
| GET / PUT | `/api/v1/contratos/{id}/parametros` (inclui `restringirValoresSollo` e `solloOperaEnvio`, ambos padrão `false`) | O F G L / G |
| GET | `/api/v1/contratos/{id}/cargos` | todos |
| POST | `/api/v1/contratos/{id}/cargos/{cargoId}/valores` | G |
| PUT | `/api/v1/contratos/{id}/cargos/{cargoId}/requisitos` | G |
| GET | `/api/v1/contratos/{id}/colaboradores` · `/api/v1/colaboradores/{id}` | O F G L |
| PUT | `/api/v1/colaboradores/{id}/qualificacoes` | O F G |
| GET / POST | `/api/v1/contratos/{id}/competencias` | todos / O F G (S só com `solloOperaEnvio`) |
| GET | `/api/v1/competencias/{id}` | todos |
| GET | `/api/v1/competencias/{id}/medicao/totais` | todos (a Sollo recebe 403 antes de `Fechada`, **se** o contrato tiver `restringirValoresSollo = true`) |
| GET | `/api/v1/auditoria` | G |

## Endpoints da etapa 2

| Método | Rota | Perfis |
|---|---|---|
| POST | `/api/v1/competencias/{id}/arquivos/planilha` · `/ponto` · `/anexos` (multipart, campo `arquivo`) | O F G (S só com `solloOperaEnvio`) |
| GET | `/api/v1/competencias/{id}/arquivos` (`?tipo=`) | todos |
| GET | `/api/v1/arquivos/{id}/download` → `{ url, expiraEm }` | todos |
| GET | `/api/v1/arquivos/conteudo?t=` (URL temporária, sem login) | — |
| DELETE | `/api/v1/arquivos/{id}` (só em `Rascunho`) | O F G (S só com `solloOperaEnvio`) |

| POST | `/api/v1/competencias/{id}/processar` → `ResultadoProcessamentoDto` (passos 1 a 3 da seção 3.6; síncrono; erro de layout volta 200 com `sucesso: false`) | O F G (S só com `solloOperaEnvio`) |
| GET / PUT | `/api/v1/competencias/{id}/planilha/vinculos[/{vinculoId}]` | O F G L (S só com `solloOperaEnvio`) / O F G |
| POST | `/api/v1/competencias/{id}/planilha/vinculos/confirmar-lote` body `{ minimoSimilaridade }` (0,70 a 1,00) → `{ confirmados, ignorados }`; uma transação, auditoria por linha | O F G |
| GET / PUT | `/api/v1/competencias/{id}/paginas-anexas[/{paginaId}]` | O F G L (S só com `solloOperaEnvio`) / O F G |
| POST | `/api/v1/competencias/{id}/enviar` (`Rascunho → Enviada`; 422 sem processamento, com erro de layout ou com arquivos trocados depois dele) | O F G (S só com `solloOperaEnvio`) |
| POST | `/api/v1/competencias/{id}/iniciar-conferencia` (`Enviada → EmConferencia`) | O F G |

O processamento lê o PDF (PdfPig) e a planilha (ClosedXML) em memória, cria ou atualiza colaboradores pelo CPF do cartão
(com `LogAcesso` de cada mudança; admissão ilegível fica vazia, com o aviso `PONTO_ADMISSAO_AUSENTE`), recria cartões, dias,
linhas e páginas anexas numa transação e mantém as confirmações e decisões da fiscalização ao reprocessar.
Os cálculos e as regras (passos 4 a 8) chegam na etapa 3.

`solloOperaEnvio` é um parâmetro do contrato (padrão `false`: a fiscalização opera o envio; liga na Fase 3). Desligado,
a Sollo também não processa em nenhum status. Os botões do front vêm de `acoesPermitidas`: o da competência (na lista
e no detalhe) e o do contrato (`"criar-competencia"`).

## Etapa 3a: decisões em aberto como parâmetros do contrato

Cada questão ainda sem resposta virou um parâmetro (`GET/PUT /contratos/{id}/parametros`). Quando a resposta chegar,
muda o parâmetro, não o código. Parâmetros gravados antes destes campos existirem são lidos com o padrão.

| Parâmetro | Padrão | Questão | Efeito |
|---|---|---|---|
| `descontoVaFalta` | `true` | Q27.1 | VA só nos dias úteis do vínculo, menos falta, licença, férias e desligamento (como o Conferidor) |
| `meioPeriodoSemBatidaEhAusencia` | `true` | Q27.2 | Meio período sem nenhuma batida no dia conta como ausência; com batida, vale a D14 |
| `diasLicencaRegistro` | `10` | Q27.3 | Licença a partir de 10 dias no mês só é registrada; o efeito (folha e VA) é da etapa 3b |
| `imrSobreFaturaPosGlosa` | `true` | Q18-bis | O desconto do IMR incide sobre postos + VA depois da glosa |
| `feriasIsentasGeramGlosa` | `false` | Q28 | Férias dos cargos da R17 sem cobertura não geram glosa |
| `feriadosExtras` | `[]` | — | Datas `AAAA-MM-DD` somadas aos feriados detectados no ponto (dia útil em que metade ou mais dos cartões marca feriado) |
| `toleranciaValoresReais` | `0,05` | — | Diferença em R$ abaixo disso não gera R19 (como o Conferidor) |

Sem parâmetro, só registro: **Q24** (dois meios períodos em turnos diferentes somam dia inteiro e exigem cobertura, R10)
e **Q25** (e-mail da chefia negando a cobertura = dispensa, D5; o sistema não lê e-mails, então não há como distinguir).
`toleranciaChegadaCoberturaMinutos` fica só por compatibilidade (R18 removida em 07/12).

O IMR segue o modelo oficial (D29): 12 indicadores com pesos 2, 5 ou 12 e 9 faixas de 0% a 15% (C06). O seed troca
o IMR antigo (de antes da D29) pelo oficial uma única vez; parâmetros já no modelo novo, mesmo editados, não são tocados.
