# Prompt: sessão BACKEND, etapa 2 (leitor do PDF único, planilha atual e vínculos)

> Cole todo o texto abaixo da linha numa sessão **nova** do Claude Code aberta em `C:\dev\medicao-sollo-api`.
>
> **Modelo: Opus 5.5. Esforço: alto.**
> **Por quê:** é a etapa mais difícil do projeto. O leitor do PDF precisa entender um layout real e cheio de exceções. A ligação da planilha pelo nome envolve decisões de desenho. E a sessão vai lidar com arquivos que têm dados pessoais sem nunca deixá-los vazar para o repositório. Erro de desenho aqui contamina as regras da etapa 3.
> Nos passos mecânicos (endpoints de upload, ajustes de teste), você pode trocar para o Sonnet 5.5 e voltar ao Opus no leitor do PDF e na planilha.
>
> **Antes de colar:**
> 1. Rode o `sincronizar-docs.ps1` (o `docs/02` agora é v0.7).
> 2. Confirme que a janela do PowerShell desta sessão está em `C:\dev\medicao-sollo-api`.
> 3. **Não copie ainda** os arquivos reais para `dados-locais/`. A sessão vai pedir isso no passo 0, depois de conferir o `.gitignore`.
>
> **Sessão longa:** esta etapa tem 7 passos. Se a conversa ficar muito grande, peça à sessão um "texto de continuação" e abra uma sessão nova com ele.

---

Este projeto é o sistema **Medição Sollo**. Leia, antes de qualquer coisa, `docs/00-contexto-projeto.md`, `docs/01-escopo-mvp.md` (v0.7) e `docs/02-api-e-telas.md` (**v0.7**). Atenção especial a: `docs/01` seções 1.1 (fases), 5.1 (planilha atual, D18), 5.2 (PDF de ponto), 5.3 (anexos), D10 (a planilha não tem CPF) e D25; `docs/02` seções 3.4, 3.5, **3.5-A** (vínculos), 3.6 (processamento), 5 (códigos de erro) e 7 (dados de teste). Os arquivos em `docs/` são **somente leitura**: se o contrato precisar mudar, pare e me diga o que e por quê.

A etapa 1 está fechada (veja o `docs/00`, seção 6). Agora vamos fazer a **etapa 2: ler o PDF único (cartões de ponto e páginas de atestado), ler a planilha atual da Sollo, ligar as linhas da planilha aos colaboradores, guardar os arquivos e processar os passos 1 a 3 da seção 3.6.** Cálculos e regras (C01–C06, R01–R20) são da etapa 3: **não implemente**.

Estou aprendendo: trabalhe em passos pequenos, explique brevemente cada decisão, e faça **um commit por tema** (Conventional Commits). **Pare ao fim de cada passo** e me mostre o resultado antes de seguir.

## Como trabalhamos (regras desta máquina)

- **Sem terminal?** Se você não tiver ferramenta de shell, me diga cada comando; eu rodo na janela do PowerShell desta pasta e colo a saída. PowerShell 5: sem `&&`.
- **Senhas:** nunca me peça senha. Use marcadores como `[SENHA]`.
- **Build e testes antes de cada commit:** `dotnet build` e `dotnet test` (o `TESTS_DB` aponta para o Neon).
- Dinheiro sempre `decimal`.

## Dados pessoais: regra mais importante desta etapa

Os arquivos reais de agosto (a planilha FINAL e o PDF único de 473 páginas) têm nomes, CPFs e atestados médicos de pessoas reais.

1. Eles ficam **só** em `dados-locais/`, que **precisa** estar no `.gitignore`. Confira isso antes de eu copiar qualquer arquivo.
2. **Nunca abra esses arquivos com as suas ferramentas de leitura** (nem o PDF, nem a planilha). Tudo o que você souber sobre eles deve vir de **código que imprime só estrutura**: títulos de colunas, contagens, números de página, tipos de layout. Nunca nomes, CPFs, matrículas ou textos de observação.
3. O que entra no repositório são **fixtures com nomes e CPFs fictícios** (seção 7 do `docs/02`), geradas por uma ferramenta local. **Antes de qualquer fixture entrar num commit, eu confiro uma amostra.**
4. Testes que usam os arquivos reais ficam marcados com um atributo de skip (como o `[FactSkipSemBanco]`), por exemplo `[FactSkipSemDadosLocais]`, e afirmam **só contagens**.
5. Mensagens de erro e logs do leitor também não imprimem dados pessoais: usam número de página e de linha.

## Passo 0. Preparação

1. `git status` e `git log --oneline -5`. Diga em que estado o repositório está.
2. Confira se `dados-locais/` está no `.gitignore` e se a pasta existe. Se não estiver, corrija num commit `chore:`.
3. Me peça para copiar os dois arquivos originais para `dados-locais/` e diga **exatamente** com que nomes eles devem ficar (por exemplo, `dados-locais/2026-08/planilha.xlsx` e `dados-locais/2026-08/ponto.pdf`). Depois, eu rodo `git status` para provar que não aparecem.

## Passo 1. Permissões da Fase 1 (`docs/02` v0.7, item 1)

Criar competência, enviar arquivos, processar e `enviar` passam a valer para **S, O, F e G** (seções 3.4 e 6). Ajuste as policies, o `acoesPermitidas` e os testes de autorização. Commit.

## Passo 2. Armazenamento e upload de arquivos (seção 3.5)

1. Crie uma interface de armazenamento (D23: portabilidade). Implemente **só** a versão de **pasta local**, configurável e **fora do repositório** (por exemplo, `Armazenamento:Pasta` nos user-secrets). O bucket privado entra na etapa 6.
2. Endpoints da seção 3.5: planilha, ponto (até 100 MB), anexos (um por chamada, com `tipoAnexo`, `colaboradorId?` e `data?`), listar, download por URL temporária e exclusão lógica. O SHA-256 é calculado no upload; o mesmo hash não cria nova versão. O arquivo do ponto é guardado **sem alteração**.
3. A URL temporária de download precisa funcionar com a pasta local. Proponha a solução antes de implementar (por exemplo, uma rota de conteúdo com um token assinado de 5 minutos).
4. Testes de integração. Commit.

## Passo 3. Inspeção estrutural dos arquivos reais (sem dados pessoais)

Crie uma ferramenta de console, em `tools/`, que eu rodo localmente e que imprime **só estrutura**:

- **Planilha:** nomes das abas; em qual aba e linha está o cabeçalho; os **títulos das colunas com a letra** de cada uma; quantas linhas parecem de colaborador; linhas que parecem de total ou de separação (só o número da linha); quais colunas têm fórmula.
- **PDF:** número de páginas; quantas têm texto e quantas não têm; quantas parecem cartão de cada layout (simples ou estendido); **o padrão das páginas que não são cartão** (quantas vêm logo depois de um cartão, quantas no começo do arquivo, quantos grupos de páginas consecutivas), sem imprimir o conteúdo; quantos cartões têm a linha "Arquivo assinado digitalmente".

Eu rodo e te colo a saída. Com ela:
1. Proponha o **mapeamento coluna → campo** da planilha (pelos títulos, não pela letra) e me mostre numa tabela. Inclua quais colunas são obrigatórias (a ausência delas gera `PLAN_COLUNA_AUSENTE`).
2. Diga se a hipótese do `docs/02` se confirma: as páginas de atestado vêm logo depois do cartão do dono. Se não se confirmar, **pare** e me diga, porque muda o contrato.

**Espere minha confirmação do mapeamento** antes do passo 5.

## Passo 4. Leitor do PDF único (o coração da etapa)

Siga a seção 5.2 do `docs/01`. Separe em duas camadas:
1. **Extração:** PdfPig → páginas com as **palavras e suas posições** (página, texto, x, y) e a informação "tem texto ou não". Só esta camada conhece o PdfPig.
2. **Interpretação:** palavras posicionadas → cartões (cabeçalho com CPF, dias, até 4 batidas com a flag `*`, saldos, observação bruta, `Cob.:`/`Sub.:`, rodapé, assinatura) e **páginas anexas** (grupos de páginas sem cartão, com o dono sugerido pelo cartão imediatamente anterior).

Requisitos do leitor: os dois layouts; colunas ancoradas pela posição x do cabeçalho da grade; tolerância a matrícula malformada, nome de posto truncado e rodapé em y ligeiramente deslocado; erros por cartão viram aviso (`PONTO_CARTAO_ILEGIVEL`) e não derrubam o resto.

**Testes:**
- **Fixtures versionadas:** uma ferramenta em `tools/` gera, a partir do PDF real, um JSON de palavras posicionadas de **alguns cartões representativos** (os dois layouts, coberturas `Cob.`/`Sub.`, cartão sem assinatura, matrícula malformada, uma página anexa), trocando **nomes, CPFs e matrículas por fictícios** de forma consistente. Mostre-me uma amostra do JSON antes do commit.
- **Testes locais com o PDF real** (`[FactSkipSemDadosLocais]`): afirmam só contagens. Referência do teste de viabilidade de outubro: **273 de 273 cartões e 8.463 de 8.463 dias**, e 6 cartões sem assinatura em agosto.
- Testes unitários da interpretação usando as fixtures.

Commit por tema (extração, interpretação, fixtures, testes).

## Passo 5. Importador da planilha atual e vínculos (seções 3.5-A e 3.6, passos 2 e 3)

1. Leia a planilha **pelos títulos** (mapeamento confirmado no passo 3). Guarde, por linha, o que veio como veio (`LancamentoPlanilha` no `docs/01`, seção 10): número da linha, nome, matrícula, cargo, admissão, demissão, VT, falta em dias, horas e minutos, cobertura, as colunas que a Sollo calculou e a observação.
2. Cargo pelos aliases do `docs/01`, seção 9. Cargo desconhecido gera `PLAN_CARGO_DESCONHECIDO` (aviso).
3. Vínculo com o colaborador, na ordem da seção 3.5-A: nome normalizado ou nome alternativo confirmado → matrícula (só sugere) → similaridade ≥ 0,85 (sugere) → sem sugestão. Explique qual medida de similaridade escolheu e por quê.
4. Endpoints `GET/PUT /competencias/{id}/planilha/vinculos` e `GET/PUT /competencias/{id}/paginas-anexas`. A confirmação de nome grava o nome alternativo no colaborador; a de página fica guardada pela chave SHA-256 do PDF + página. Ambas sobrevivem ao reprocessamento.
5. Fixture da planilha: xlsx no layout real, com nomes fictícios **os mesmos** das fixtures do ponto (para o vínculo poder ser testado de ponta a ponta). Mostre-me uma amostra antes do commit.
6. Testes. Commit por tema.

## Passo 6. Processamento (seção 3.6, passos 1 a 3)

1. `POST /competencias/{id}/processar` executa os passos 1 a 3 e devolve o `ResultadoProcessamentoDto` com as contagens da v0.7 e os códigos de erro da seção 5. Pendências vêm zeradas.
2. **Idempotente:** reprocessar com os mesmos arquivos não duplica nada e mantém as confirmações.
3. Meça o tempo com os arquivos reais de agosto, localmente. A meta é ficar abaixo de 30 s (seção 3.6).
4. Migrations para as entidades novas ou alteradas. Testes de integração. Commit.

## Passo 7. Fechamento

1. Atualize o `README.md` e o `CLAUDE.md` do repositório: como rodar a ferramenta de inspeção, como gerar fixtures, o atributo `[FactSkipSemDadosLocais]`, a pasta de armazenamento.
2. `git push`.
3. Escreva um **briefing para a sessão de coordenação**: o que foi feito (commits), o mapeamento da planilha, o resultado da hipótese das páginas anexas, as contagens com os dados reais (só números), o tempo de processamento, decisões tomadas, pendências e qualquer divergência com o contrato.

## Regras permanentes

- Nenhum dado pessoal real no repositório, em logs, em mensagens de erro ou nesta conversa.
- `docs/` é somente leitura.
- Dinheiro sempre `decimal`.
- Segredos só em user-secrets ou variáveis de ambiente.
- Rode `dotnet build` e `dotnet test` antes de cada commit.
- Não implemente cálculos nem regras (etapa 3).
