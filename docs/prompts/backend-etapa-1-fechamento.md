# Prompt: sessão BACKEND, fechamento da etapa 1 na máquina do serviço

> Cole todo o texto abaixo da linha numa sessão do Claude Code aberta em `C:\dev\medicao-sollo-api`.
>
> **Modelo: Sonnet 5.5. Esforço: médio.**
> **Por quê:** não há desenho novo aqui. É conferir o estado, compilar, atualizar pacotes, trocar o Testcontainers por um banco de testes e fazer os commits. Tudo isso já está especificado. Se a sessão errar a mesma coisa duas vezes (por exemplo, a fixture dos testes de integração), suba o esforço para **alto**. Só troque para o Opus se o erro for de conceito, não de detalhe.
>
> **Antes de colar:** rode o `sincronizar-docs.ps1` na pasta de coordenação, para o repositório receber o `docs/00` e o `docs/01` atualizados (v0.5, com as fases).

---

Este projeto é o sistema **Medição Sollo**. Leia `docs/00-contexto-projeto.md`, `docs/01-escopo-mvp.md` e `docs/02-api-e-telas.md` antes de qualquer coisa. Os arquivos em `docs/` são **somente leitura** para você: se o contrato precisar mudar, pare e me diga.

Estamos numa **máquina nova, sem Docker**. O objetivo desta sessão é **fechar a etapa 1**: deixar o backend compilando, testado e commitado. **Não comece a etapa 2** (leitor do PDF, importador da planilha). O `docs/01` v0.5 mudou o importador para a planilha atual da Sollo (D18), mas isso é assunto da etapa 2.

Estou aprendendo: trabalhe em passos pequenos, explique brevemente cada decisão, rode você mesmo os comandos e faça **um commit por tema** (Conventional Commits). O terminal é PowerShell 5: não use `&&`.

## Passo 1. Diagnóstico (não altere nada ainda)

1. `git status` e `git log --oneline`. Diga se há commits e o que está fora do controle de versão.
2. Confira o `.gitignore`: `bin/`, `obj/`, `.env`, `dados-locais/` e arquivos de user-secrets não podem ser versionados.
3. `dotnet --version` (esperado 10.x) e `dotnet tool restore`.
4. `dotnet build`. Liste erros e avisos.
5. Me mostre um resumo: o que está pronto, o que falta, e o que você propõe fazer em cada passo abaixo. **Espere minha confirmação.**

## Passo 2. Commit inicial

Se o repositório ainda não tiver commits, faça o primeiro commit com o código como está (desde que compile), antes de qualquer alteração. Assim temos um ponto de retorno.

## Passo 3. Pacotes e avisos

1. Atualize `Npgsql.EntityFrameworkCore.PostgreSQL` para a versão estável mais recente compatível com .NET 10.
2. Atualize `dotnet-ef` (manifesto de ferramentas) e `Microsoft.EntityFrameworkCore.Design` para a **mesma versão** (10.0.13, ou a mais recente da linha 10.0 se houver).
3. Resolva o aviso de segurança do `SSH.NET` (chega pelos testes). Se ele vier do Testcontainers, o passo 4 resolve; diga isso e siga.
4. Corrija os avisos `CS8604` nos testes **sem** usar `!` para silenciar: trate o nulo de verdade.
5. `dotnet build` sem avisos novos. Commit.

## Passo 4. Testes de integração sem Docker

Hoje `tests/MedicaoSollo.Tests/Integracao/ApiFixture.cs` usa **Testcontainers**. Troque por um banco de testes real:

1. A fixture lê a connection string de um **servidor** Postgres na variável de ambiente `TESTS_DB`.
2. Em cada execução, cria um banco com **nome aleatório** (por exemplo, `medicao_test_<guid curto>`), aplica a migration e o seed, e **apaga o banco** no final, mesmo se os testes falharem.
3. Se `TESTS_DB` não estiver definida, os testes de integração são **pulados com mensagem clara**, sem falhar a suíte.
4. Remova o pacote `Testcontainers.PostgreSql`.
5. **Não use SQLite nem banco em memória**: o modelo usa `jsonb`, arrays e índices únicos.
6. Rode `dotnet test --filter "FullyQualifiedName!~Integracao"` (testes de domínio). Commit.

## Passo 5. Banco de desenvolvimento

Eu vou escolher uma das opções da seção 7 do `docs/00` (Postgres instalado, Supabase/Neon, ou Postgres portátil). **Pergunte qual eu escolhi** e me guie para guardar a connection string nos **user-secrets** (nunca no `appsettings.json`). Se for banco na nuvem, me ajude a testar antes se a rede deixa sair na porta 5432 ou 6543 (`Test-NetConnection`).

Depois:
1. `$env:ASPNETCORE_ENVIRONMENT="Development"`, aplique a migration e o seed (o comando do README).
2. Suba a API e teste o **login por HTTP** com um usuário do seed (`Invoke-RestMethod`). Mostre o resultado sem exibir o token inteiro.
3. Com `TESTS_DB` definida, rode **todos** os testes: `dotnet test`.

## Passo 5-A. Visibilidade de valores para a Sollo (`docs/02` v0.6)

A restrição de valores para a Sollo passa a depender do parâmetro do contrato **`restringirValoresSollo`**, com padrão **`false`**. Com `false`, a Sollo recebe os mesmos valores que a fiscalização e `valoresRestritos` vem `false`. Com `true`, vale o comportamento atual. Crie uma migration para o novo parâmetro, ajuste os testes que esperavam `null` para a Sollo (cubra os dois valores do parâmetro) e faça um commit próprio.

## Passo 6. Documentação do repositório

Atualize o `CLAUDE.md` e o `README.md` do repositório (não os de `docs/`): troque as instruções de Docker pela opção de banco escolhida e explique a variável `TESTS_DB`. O `docker-compose.yml` fica como alternativa para quem tiver Docker. Commit.

## Passo 7. Fechamento

Mostre `git log --oneline` e um resumo de três linhas: o que funciona, o que foi testado, o que ficou pendente. Pergunte se eu quero configurar um **repositório remoto privado** (GitHub) para backup. Não crie nem faça push sem minha confirmação.

## Regras permanentes

- Nunca coloque dados pessoais reais no repositório. Os arquivos originais (planilhas, PDF de ponto, atestados) **não** entram aqui.
- Dinheiro é sempre `decimal`.
- Segredos só em user-secrets ou variáveis de ambiente.
- Rode `dotnet build` e `dotnet test` antes de cada commit.
