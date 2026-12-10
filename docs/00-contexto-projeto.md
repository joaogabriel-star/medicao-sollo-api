# Medição Sollo: Contexto completo do projeto

**Para quê serve este arquivo:** passar o projeto para outra máquina (a do serviço) e para sessões novas do Claude Code, sem perder nada do que foi decidido.
**Posição registrada:** 23/10/2026, com as **fases** e as decisões D18 a D23 acrescentadas em 30/11/2026 (seções 3, 4 e 10). O estado dos repositórios (seção 6) ainda é o de 23/10: **confira** antes de continuar.

Leia na ordem: este arquivo, depois [01-escopo-mvp.md](01-escopo-mvp.md) (regras e decisões) e [02-api-e-telas.md](02-api-e-telas.md) (contrato da API e telas).

---

## 1. Resumo em poucas linhas

O Ministério das Cidades (MCID) fiscaliza o contrato de terceirização CA nº 22/2025 com a Sollo Serviços Ltda. (280 postos de apoio administrativo, cerca de 263 ocupados). Todo mês a Sollo manda uma planilha Excel, PDFs de ponto e atestados, e a COSEG confere **tudo à mão**, colaborador por colaborador. Estamos construindo um sistema que importa esses dados, cruza as fontes por regras, gera as pendências e a minuta do ofício de saneamento e calcula glosa e IMR. O projeto vai **por fases**: primeiro só a fiscalização usa (Fase 1, o MVP); depois a preposta da Sollo anexa documentos e responde pendências (Fase 2); depois a Sollo registra as ocorrências durante o mês numa grade (Fase 3); e, se o Tirvu permitir, o ponto entra direto por API (Fase 4). Detalhes no `01`, seção 1.1.

O trabalho é um **protótipo**, só com **dados anonimizados**: CPF com os dois últimos dígitos `XX` e último sobrenome só com a inicial.

## 2. O negócio

**Fluxo atual** (processo oficial no fluxograma de maio/2025, prazo de 15 dias corridos sem pendências):
1. A Sollo protocola a documentação no SEI e manda o Excel por e-mail (dia 8).
2. A COSEG confere e emite um **ofício de saneamento** (Ofício 33 em agosto, 44 em setembro).
3. A Sollo responde por e-mail. A COSEG fecha a medição e autoriza a NF.
4. A Sollo emite a NF em horas. A COSEG monta o processo de pagamento, que tramita COSEG → CGSL → SPOA → CGEOF → COEF → DIEF → pagamento.

**O gargalo** está entre o dia 8 e o fechamento da medição (em agosto, 08/09 a 18/09). Do passo da NF em diante o processo já funciona.

**Por que o Ofício 33 é quase todo regra:** das cerca de 25 pendências, só uma (desvio de função) exige julgamento humano. O resto é cruzamento de dados: falta sem cobertura e sem e-mail de dispensa, cobertura que não aparece no ponto de quem cobriu, atestado ausente, saldo de banco de horas, intervalo sem registro.

**Pessoas e papéis** (gravação da reunião de 06/10): o gestor do contrato é Raimundo (Coordenador de Serviços Gerais). A Mayra é gestora substituta e fiscal administrativa. A Julia e o João Paulo (JP) operam a medição no dia a dia. A Jakelyne vai montar uma base histórica de janeiro a setembro. Você (João Gabriel) atua como gerente de projeto de melhoria e automação. Pela Sollo: Simone (faturamento) e Nathally (preposta).

**Decisões da reunião** que afetam o sistema: outubro é o piloto das melhorias; o peticionamento deve virar processo sigiloso no SEI (LGPD); FGTS e INSS só podem ser conferidos com um mês de atraso; outros contratos serão parametrizados depois (Braz e Braz, Léo, Serpro, Claro); a meta é rodar o novo modelo em novembro e deixar tudo organizado antes de janeiro.

## 3. Decisões tomadas (resumo)

Os detalhes e a fonte de cada uma estão no `01-escopo-mvp.md`, seção 2 (D1 a D23).

| Tema | Decisão |
|---|---|
| Ponto | **Sem CSV.** A Sollo não envia, porque CSV poderia ser alterado. Entra o **PDF original assinado** (sistema Tirvu), lido com **PdfPig**. Um teste de viabilidade leu 273 de 273 cartões e 8.463 dias sem falha. O sistema guarda o arquivo intacto com SHA-256 |
| Atestados | São imagens escaneadas, sem leitura automática. Entram como anexos, com os dados informados pela Sollo na planilha |
| Planilha | **Continua a planilha atual da Sollo** (layout A–AD, D18). O sistema lê cadastro e lançamentos (falta em dias, horas e minutos, cobertura), **recalcula** o resto e aponta as diferenças (R19). O modelo fixo de duas abas foi adiado e serve de base para a grade da Fase 3 |
| Fases | Fase 1 só fiscalização; Fase 2 preposta; Fase 3 grade preenchida pela Sollo durante o mês; Fase 4 ponto via API do Tirvu (hipótese). Mesmo modelo de dados em todas (D19) |
| Preposta | Usa a rede interna e tem conta `@cidades.gov.br`. Acesso na Fase 2 não é impedimento (D20) |
| Cobertura recusada | Só registro, **sem efeito na glosa** (D22) |
| Hospedagem | Externa (Vercel, Railway, Supabase) liberada pela TI, **inclusive com dados reais**. No futuro, banco ou VM da TI. Código **portátil**. Os repositórios continuam sem dados reais (D23) |
| Identificação | Internamente pelo **CPF**, que vem do cartão de ponto. **A planilha não tem CPF**: liga-se pelo nome normalizado e pela matrícula, e a fiscalização confirma os casos duvidosos. O nome confirmado fica gravado para os meses seguintes (D10) |
| Glosa | Fórmula da planilha atual: `P = (K−L+O)×E/d − M×E/(d×8,8) − N×E/(d×8,8×60) + V` |
| Meio período | **Não exige cobertura e não gera glosa** |
| Dispensa de cobertura | **Gera glosa desde setembro/2026.** Basta o e-mail da chefia imediata como prova, mais o "ciente" do fiscal |
| Saldo de horas | Sem tolerância |
| Valores | Houve repactuação. Valem os da planilha de agosto/2026 (tabela na seção 9 do `01`). VA/dia: R$ 47,00 para o secretariado, R$ 46,38 para os demais |
| IMR | Modelo oficial (D29): 12 indicadores com peso 2, 5 ou 12 por ocorrência; faixas de 0% a 15% sobre a fatura (66 a 74 pontos = **8%**). Outubro/2026 deu 15 pontos (100% da fatura) |
| Provisões | Percentuais da planilha (soma 32,82%), parametrizáveis. Não alteram o valor faturado |
| Visibilidade | **A Sollo vê glosa e medição** (D24), porque precisa delas para o pagamento. O mecanismo `valoresRestritos` continua no contrato, mas só restringe se o parâmetro `restringirValoresSollo` estiver ligado (padrão: desligado). Falta a Mayra confirmar se vale antes do fechamento (Q14) |
| Ajuste manual | A fiscalização pode ajustar um valor ou dispensar uma pendência, **com justificativa obrigatória**. Fica registrado quem, quando e o valor original |
| LGPD | O contrato (cláusula 11.10) exige ambiente controlado e **registro de cada acesso** a dados. Há `LogAcesso` desde a etapa 1 |

**Pontos ainda abertos** (respostas da Mayra de 01/12 em D25; pendências em Q15 a Q21 do `01`): pontos do IMR, aviso de chegada após 1h, férias sem cobertura, fórmula da glosa, contagem da advertência por falta de intervalo e critério de possível desvio de função; o termo de repactuação oficial (só temos os valores da planilha, sem data de vigência formal); a vigência do contrato de 31/12/2025 a 30/12/2026 foi inferida da data da assinatura, e é preciso confirmar se houve termo aditivo; a árvore do processo de pagamento (SEI 80000.010859/2026-11), necessária só mais adiante, para montar TRP, TRD e Atesto.

## 4. O que o sistema faz (MVP = Fase 1, usada só pela fiscalização)

1. **Importa** a planilha atual da Sollo, o PDF de ponto e os anexos. Quem importa é a fiscalização.
2. **Cruza** as fontes com 19 regras numeradas (R01 a R19): cobertura, dispensa, compensação, atestado, requisito do substituto, saldo de horas, intervalo, ponto sem assinatura, demissão sem TRCT, cálculo da planilha divergente etc.
3. **Gera pendências** por colaborador. A conversa com a Sollo dentro de cada pendência já existe no modelo, mas só é usada a partir da Fase 2.
4. **Calcula** a medição (C01 a C06) e o IMR.
5. **Gera** a minuta do ofício (docx, na estrutura do Ofício 33), a planilha no layout atual A–AD, o IMR e o relatório de pendências.

**Fora do MVP:** integração direta com o SEI, validação criptográfica da assinatura do PDF, conferência de FGTS e INSS, montagem do processo de pagamento, vários contratos na interface, login gov.br, importação do histórico.

## 5. Arquitetura

| Camada | Tecnologia | Onde roda |
|---|---|---|
| Frontend | React + TypeScript (Vite), React Router, TanStack Query, **Mantine**, **MSW** (API simulada), Vitest | Vercel |
| Backend | .NET 10, ASP.NET Core com Controllers, EF Core (Npgsql), JWT, PdfPig, xUnit com Shouldly | Railway |
| Banco | PostgreSQL (`jsonb` é usado) | Supabase |
| Arquivos | Bucket privado | Supabase Storage |

A Vercel **não roda .NET**, por isso a API vai para o Railway.

**Dois repositórios**, cada um com sua sessão do Claude Code. O banco **não** tem sessão própria: o esquema mora no backend, nas migrations do EF Core.

| Repositório | Pasta | Conteúdo |
|---|---|---|
| `medicao-sollo-api` | `C:\dev\medicao-sollo-api` | Solução .NET: `Domain`, `Infrastructure`, `Api` e `Tests` |
| `medicao-sollo-web` | `C:\dev\medicao-sollo-web` | Projeto Vite |
| (pasta de specs) | `...\Projetos\medicao_sollo\docs` | **Fonte única** das especificações |

O `sincronizar-docs.ps1` copia `docs\*.md` para os dois repositórios. Edite sempre na fonte e sincronize. Os `docs/` dentro dos repositórios são **somente leitura** para as sessões. Se uma sessão achar que o contrato precisa mudar, ela para e avisa, a mudança é feita primeiro no `docs/02` e depois nas duas pontas.

## 6. Estado dos repositórios

**Atualização de 01/12/2026:**
- Os repositórios ficam em **`C:\dev\medicao-sollo-api`** e **`C:\dev\medicao-sollo-web`**. As cópias que estavam dentro da pasta de coordenação, no OneDrive, são **antigas e não devem ser usadas**.
- **Frontend: etapa 1 fechada.** Último commit `4321aca`. O `docs/02` v0.6 está aplicado (`valoresRestritos`, "Contrato nº", `TotaisMedicaoDto`). Resultado: 57 testes, lint e build ok. O `npm run dev` sobe em `http://localhost:5173`. Restam 3 vulnerabilidades do npm, só no Vitest (ambiente de testes); corrigir exige subir para o Vitest 5 e fica para depois. Falta o teste contra o backend real.
- **Backend: etapa 1 fechada (02/12/2026).** Último commit `d6e23e6`. Migrations `Inicial` e `AdicionaRestringirValoresSollo`. `dotnet test` com 590 de 590 (516 de domínio e os de integração no Neon); sem pacotes vulneráveis. Login e `GET /contratos` testados por HTTP contra o Supabase. Os testes de integração usam `TESTS_DB` com os atributos `[FactSkipSemBanco]` e `[TheorySkipSemBanco]`, sem Docker. Pendências registradas no `CLAUDE.md` do backend: auditar login falho e 403, `ForwardedHeaders` antes do deploy, concorrência (`xmin`) em `Competencia` e `Pendencia`.
- **Conferidor de Faturamento (07/12, D27 e D28):** uma integrante da equipe da COSEG fez uma ferramenta local que já confere a medição contra ponto, folha, pagamentos, VA/VT, FGTS, INSS e atestados. Ela liberou o código e trabalha no projeto. A fiscalização **usa o Conferidor como Fase 1 imediata**. O sistema incorpora as regras dele na **etapa 3** (especificação no `docs/03`) e amplia o escopo com os documentos do pacote mensal.
- **Etapa 3c concluída nos branches (09/12):** backend `feat/etapa-3c` (11 commits, 3 migrations aditivas, 2.015 testes) e front `feat/etapa-3c` (no remoto). Sem merge nem deploy. Novembro em memória: R02 de 218 para 6 dias (Q33); R12 de 151 para 851 dias, com tolerância provisória de 10 min (Q34). Próximo: tolerância da R12, integração local (API e front dos branches, banco de dev, dados fictícios), depois deploy (migrations → API → front → reprocessar novembro).
- **Produção e etapa 3c (08/12, D31 e D32):** front na Vercel (`medicao-sollo-web.vercel.app`), API na Railway, banco Supabase de produção, 4 usuários. Novembro processado (PDF único de 100,8 MB; limite subiu para 300 MB). Do teste saiu a **etapa 3c** (`docs/02` v0.8; prompts `backend-etapa-3c.md` e `frontend-etapa-3c.md`), feita em branches (`feat/etapa-3c`) e só mesclada com liberação. Bloco A do front (visualizador grande e visual da T03) no branch `feat/piloto-ux`.
- **Piloto de novembro (08/12, D30):** API e front na máquina do serviço, banco num Supabase só do piloto; ensaio antes com agosto. Backend no passo 7 concluído; propostas de modo pseudônimo e de Docker recebidas. Docker para a VM Linux da TI fica para depois do piloto.
- **Frontend: etapa 3 fechada (08/12).** Commit `fc85540` no `main`. T05 e T06 com mocks (30 colaboradores fictícios), visualizador de PDF e imagem, telas carregadas sob demanda (pacote principal de 776 kB para 460 kB), 285 testes. `npm audit --omit=dev` sem vulnerabilidades. Falta o passeio manual (Gestor e Sollo). As ações de escrita da T06 ficam para a etapa 4.
- **Backend etapa 3a, passos 0 a 6 concluídos (08/12):** commit `d26d7f7`, 1.656 testes. Agosto com os vínculos já confirmados: IMR de 498 pontos (415 da R01), faixa 8, mais 1.130 possíveis da R11; é um teto, antes das confirmações da T03. Faltam o passo 7 (GETs), o 8 (comparação com o Conferidor) e o 9 (fechamento). Antes disso: linha da medição, R19 (a) e (b) e R09 prontas; rodada de agosto em memória feita (R01: 83 dias; R08: 145; R04: 37; R07: 9; R11: 226 de 229, que levou à Q30, resolvida: pontos só com a pendência mantida). O usuário achou os 83 dias de R01 coerentes com o Ofício 33. Passo 5 (regras e pendências) a seguir. Front: `9d1c032` com os pontos possíveis no card de IMR da T04.
- **Etapa 3a liberada (07/12):** prompts em `docs/prompts/backend-etapa-3a.md` (ocorrências, coberturas, cálculos C01–C06, regras R01–R17 e R21, IMR, endpoints de leitura, comparação com o Conferidor) e `docs/prompts/frontend-etapa-3.md` (T05 e T06 com mocks). Backend no `faabc59` (1.291 testes). A 3b (pacote mensal, D28) vem depois. Piloto: novembro/2026.
- **Etapa 2 concluída (04/12):**
  - **Backend:** leitor do PDF (PdfPig), importador da planilha (ClosedXML), vínculos (planilha→colaborador e página→dono), `processar` (passos 1 a 3 da seção 3.6), `enviar` e `iniciar-conferencia`. 1.275 testes no Neon. Agosto inteiro processa em cerca de 3,3 s.
  - **Frontend:** T03 completa em duas telas com abas (Envio e Conferência), 187 testes, commit `5763ba0`. Prévia do ofício "Em construção".
  - **Dados de agosto:** planilha com 263 linhas, 229 ligadas sozinhas pelo nome, 33 sugeridas pela matrícula (todas com nome ≥ 0,85) e 1 sem sugestão; 273 cartões, 6 sem assinatura (Q22); 200 páginas anexas (CPF 15, nome 55, nome parcial 23, sem sugestão 107).
  - **Para a etapa 3:** linha 37 da planilha com demissão em 08/07/2026 (talvez dia e mês trocados); cerca de 11 cartões sem linha na planilha (R14); 9 dias de ponto com motivo não reconhecido (págs. 24, 194, 251; faltam as palavras); Q15–Q21 e Q23 com a Mayra.
  - **Ainda do backend (etapa 1):** auditar login falho e 403, `ForwardedHeaders` antes do deploy, concorrência geral em `Competencia` e `Pendencia`.
- **GitHub (privado):** `joaogabriel-star/medicao-sollo-api` e `joaogabriel-star/medicao-sollo-web`.
- **Falta testar** o frontend contra o backend real: `VITE_USE_MOCKS=false`, `VITE_API_URL=http://localhost:5080/api/v1` e CORS liberando `http://localhost:5173`.
- **Banco de desenvolvimento:** Supabase, projeto `medicao-sollo-dev`, região `us-west-2`, conexão pelo **Session pooler** na porta 5432 (a rede do órgão libera). A exposição pela Data API está **desligada** e o RLS automático está ligado. A conta tem **outro projeto em produção**, que **não pode ser tocado**: antes de copiar uma conexão, confira se o usuário `postgres.<código>` é o do `medicao-sollo-dev`.
- **Banco de testes (`TESTS_DB`):** **Neon**, projeto `medicao-sollo-testes`, conexão direta (sem pooling). Fica num serviço separado porque o plano gratuito do Supabase só tem 2 projetos e os testes apagam o schema a cada execução.

Abaixo, o estado registrado em **23/10/2026**, mantido como histórico:

| | Backend | Frontend |
|---|---|---|
| Feito | Solução completa da etapa 1 (entidades, máquina de estados, auth JWT, seed, auditoria, restrição de valores, `valoresRestritos`). Docker e Postgres funcionaram. `dotnet build` passou. Migration `Inicial` criada | 11 commits. T01 Login e T02 Competências, 52 testes passando, lint e build ok |
| Nunca confirmado | `dotnet test`, o seed e o login por HTTP | Teste no navegador contra o backend real |
| Pendente | **Nenhum commit** no backend. Atualizar `Npgsql.EntityFrameworkCore.PostgreSQL` e o pacote com aviso de segurança `SSH.NET` (vem pelos testes). Corrigir avisos `CS8604` nos testes. Atualizar `dotnet-ef` e `Microsoft.EntityFrameworkCore.Design` para 10.0.13 | Aplicar `docs/02` v0.4 e v0.5: `valoresRestritos`, "Contrato nº" no lugar de "Contrato CA", tipo `TotaisMedicaoDto` |

**Confira na máquina em que o trabalho ficou:** `git log --oneline` e `git status` em cada repositório. O que não estiver commitado **não vai** para a máquina do serviço.

## 7. Trabalhar sem Docker

O Docker aparece em **dois lugares** do backend:

1. **Banco de desenvolvimento:** o `docker-compose.yml` sobe o Postgres 17.
2. **Testes de integração:** o `tests/MedicaoSollo.Tests/Integracao/ApiFixture.cs` usa **Testcontainers** para criar um Postgres descartável. Só esse arquivo e o pacote `Testcontainers.PostgreSql` no `.csproj` dependem disso.

O frontend não usa Docker.

**Alternativas para o banco de desenvolvimento**, da mais simples para a mais trabalhosa:

| Opção | Vantagem | Cuidado |
|---|---|---|
| **A. Postgres instalado no Windows** (instalador oficial da EDB, versão 17) | Sem Docker e sem internet. É o mais próximo do que já funcionou | Costuma exigir **administrador** na máquina do serviço. Se a TI não liberar, use a opção B |
| **B. Banco na nuvem** (Supabase ou Neon, plano gratuito) | Não instala nada. É o banco que o projeto já usa no deploy | A rede do órgão pode **bloquear** a saída na porta 5432 ou 6543. Teste antes. Só com dados anonimizados |
| **C. Postgres portátil** (zip dos binários da EDB, sem instalador) | Dispensa administrador | Mais manual: `initdb` e `pg_ctl` |

Qualquer uma delas só muda a **connection string** guardada nos user-secrets. O código não muda.
**Não use SQLite nem banco em memória:** o modelo usa `jsonb`, arrays e índices únicos que se comportam diferente.

**Para os testes de integração**, a mudança é pequena, mas é uma mudança de código. O `ApiFixture` deve passar a ler uma connection string de um banco de testes dedicado (por exemplo, uma variável `TESTS_DB`), criar um banco com nome aleatório por execução, aplicar a migration e o seed, e apagá-lo no final. Depois, remova o pacote `Testcontainers.PostgreSql`. Peça isso à sessão do backend, com o **Sonnet 5.5**, em um passo pequeno e com commit próprio. Enquanto isso não for feito, você pode rodar só os testes de domínio, que não usam banco:

```
dotnet test --filter "FullyQualifiedName!~Integracao"
```

**Ajuste no `CLAUDE.md` e no `README.md` do backend:** troque as instruções de Docker pela opção que você escolher. O `docker-compose.yml` pode ficar no repositório, como alternativa para quem usar Docker.

## 8. O que levar e o que NÃO levar

**Leve (é código e especificação, sem dado pessoal):**
- os dois repositórios, de preferência por um repositório Git **privado** (GitHub, por exemplo). Isso também serve de backup, já que hoje o código só existe em `C:\dev` deste computador;
- a pasta `docs\` (`00`, `01` e `02`), `docs\prompts\` e o `sincronizar-docs.ps1`.

**Não leve para repositórios nem para serviços externos:**
- as planilhas originais, o PDF de ponto de 473 páginas, os atestados, o Ofício 33, o `.docx` de pendências e a gravação da reunião. Têm nomes, CPFs e dados de saúde reais;
- as extrações brutas que os subagentes deixaram na pasta temporária da sessão antiga. Elas têm **CPFs completos**, sem anonimização;
- o `.env`, os user-secrets e qualquer chave.

Se a máquina do serviço já sincroniza esta pasta do OneDrive, os originais já estarão lá. Nesse caso, apenas **não os copie para dentro dos repositórios**. Para testar com a planilha e o PDF, vai ser preciso gerar um **dataset anonimizado local** (ainda não feito). Ele fica em `dados-locais/`, que está no `.gitignore` do backend.

**Antes de subir código para um serviço externo a partir de uma máquina do órgão,** vale confirmar com a TI se isso é permitido. O protótipo só tem dados fictícios, mas a regra do órgão sobre ferramentas externas é independente disso.

## 9. Como trabalhar com as sessões

- **Uma sessão por repositório**, abrindo o Claude Code na pasta do repositório. Cada sessão lê o `CLAUDE.md` dela sozinha.
- **Esta conversa de coordenação** (a que escreve os documentos e os prompts) é uma terceira sessão, aberta na pasta `medicao_sollo`. Ela é a "arquiteta": decide, atualiza `docs/01` e `docs/02` e escreve os prompts. As sessões de código não alteram os documentos.
- **Escolha do modelo:** **Opus 5.5** para lógica difícil e decisões de desenho (leitor do PDF, motor de regras, pendências e reprocessamento). **Sonnet 5.5** para implementar o que já está especificado (a maioria das telas, saídas, ajustes, correção de testes). Se um erra repetidamente algo conceitual, suba para o Opus. Se o Opus só corrige detalhes, desça para o Sonnet.
- **Permissões:** as sessões pedem aprovação para rodar `dotnet`, `npm`, `git`. Aprove e deixe-as rodarem os comandos e verem os erros. Se uma sessão disser que não tem terminal, abra uma nova e teste com `dotnet --version`.
- **Cada prompt** diz, no topo, qual modelo usar e por quê.

## 10. Roteiro das etapas

As **etapas** abaixo são técnicas e formam a **Fase 1** (MVP). As fases 2 a 4 virão depois, com etapas próprias (`01`, seção 1.1).

| Etapa | Backend | Frontend | Modelo |
|---|---|---|---|
| 1 | Fundação (código escrito, falta fechar) | Login e Competências (feito, falta atualizar) | Opus / Sonnet |
| 2 | **Leitor do PDF único** (cartões e páginas de atestado, PdfPig), importador da **planilha atual** (D18), vínculos por nome e armazenamento de arquivos, com testes | Teste contra o backend real e **T03**: envio de arquivos, vínculos e atestados, usada **pela fiscalização** na Fase 1 | Opus / Sonnet |
| 3 | Cálculos C01–C06 e regras R01–R19, com o Ofício 33 como gabarito de testes | T05 Conferência e T06 Colaborador no mês | Opus / Sonnet |
| 4 | Pendências, interações, decisões, ajustes, transições de status | T07 Pendências e T04 Painel | Opus / Sonnet |
| 5 | Saídas (ofício, medição, IMR) | T08, T09 e T10 | Sonnet |
| 6 | Deploy no Railway e no Supabase | Deploy na Vercel | Sonnet |

O frontend avança com a API simulada (MSW), sem esperar o backend.
Os prompts ficam em `docs/prompts/`: etapa 1, fechamento da etapa 1 (`*-etapa-1-fechamento.md`) e **etapa 2** (`backend-etapa-2.md` e `frontend-etapa-2.md`, escritos em 02/12/2026 com o `docs/02` v0.7).

## 11. Armadilhas já encontradas

- **O PowerShell 5 não aceita `&&`.** Use `;` ou comandos separados.
- **Cole os comandos do PowerShell um bloco por vez** e confira o resultado esperado antes de seguir.
- **`$env:ASPNETCORE_ENVIRONMENT="Development"` só vale na janela em que foi digitado.** Sem ele, o .NET não lê os user-secrets. Abriu janela nova, rode de novo.
- **Não troque a senha do banco depois da primeira subida.** O Postgres grava a senha no volume ou no banco na criação. Trocar só o `.env` quebra a conexão.
- **Segredos só em user-secrets ou variáveis de ambiente:** connection string, `Jwt:Chave` e `SEED_DEFAULT_PASSWORD`. Nunca no `appsettings.json` versionado.
- **Não versionar `.env`, `bin/` nem `obj/`.** Rode `git status` antes do primeiro commit.
- **Fora do OneDrive:** os repositórios ficam em `C:\dev`, porque o OneDrive tenta sincronizar `node_modules`, `bin` e `obj`.
- **Dinheiro sempre `decimal`.** Nunca `double` ou `float`.
- **Segurança vai no backend.** O front só cuida da aparência. As permissões vêm de `acoesPermitidas`, calculado pelo backend.
- **O `dotnet-ef` e o pacote `Microsoft.EntityFrameworkCore.Design` precisam ter a mesma versão.**
- **Em SQL e em C# o que parece óbvio falha:** o código das sessões foi escrito **sem nunca ter sido compilado** por boa parte da etapa 1. Sempre rode `dotnet build` e `dotnet test` antes de um commit.

## 12. Primeiros passos na máquina do serviço

1. Confirme o que está instalado: `dotnet --version` (deve ser 10.x), `node --version`, `git --version`. Docker é opcional agora.
2. Traga os repositórios (`git clone` do remoto privado ou cópia da pasta, **sem** `bin/`, `obj/`, `node_modules/` e `.env`) para `C:\dev`, **fora do OneDrive**.
3. Traga a pasta `docs\` para a pasta de coordenação e ajuste o caminho dentro do `sincronizar-docs.ps1`, se a pasta tiver outro nome.
4. Escolha a opção de banco da seção 7 e guarde a connection string nos user-secrets.
5. No backend: `dotnet tool restore`, `dotnet build`, e depois a migration. A `Inicial` já foi gerada, então use `dotnet ef database update` (ou o comando `seed` do README, que aplica a migration e o seed).
6. Rode os testes de domínio. Peça à sessão do backend a adaptação dos testes de integração (seção 7).
7. No frontend: `npm install`, `.env` com `VITE_USE_MOCKS=true`, `npm test` e `npm run dev`.
8. Faça o commit pendente de cada repositório e só então siga para a etapa 2.

## 13. Texto para colar numa sessão nova

> Este projeto é o sistema **Medição Sollo**. Antes de qualquer coisa, leia `docs/00-contexto-projeto.md`, `docs/01-escopo-mvp.md` e `docs/02-api-e-telas.md`. Os arquivos em `docs/` são somente leitura para você: se o contrato precisar mudar, pare e me diga. Não existe Docker nesta máquina. Trabalhe em passos pequenos, explique brevemente as decisões, rode você mesmo build, testes e lint, e faça um commit por tema. Nunca coloque dados pessoais reais no repositório. Dinheiro é sempre `decimal`. Comece confirmando `git status` e `git log --oneline` e me diga em que estado o repositório está.
