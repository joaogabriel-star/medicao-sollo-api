# Medição Sollo: Escopo do MVP

**Versão:** 0.7. A v0.7 registra as respostas da Mayra (D25): compensação por e-mail da chefia (R04), escolaridade do substituto (R07), dois meios períodos (R10), possível desvio de função (R20) e as questões Q13 a Q21. A v0.6 corrige a identificação (a planilha não tem CPF, D10), libera a glosa e a medição para a Sollo (D24), libera dados reais na hospedagem (D23), registra a advertência na R12 e as questões Q13 a Q15. A v0.5 organiza o projeto em **fases** (seção 1.1), **mantém a planilha atual da Sollo** no lugar do modelo fixo (D18, seção 5.1) e registra as decisões D18 a D23. A v0.4 acrescentou os requisitos do Anexo I, os aliases de cargo, a vigência do contrato (seção 9) e os pontos do IMR (seção 6)
**Data:** 30/11/2026 (v0.4: 16/10/2026)
**Contrato:** CA nº 22/2025, MCID × Sollo Serviços Ltda. São 280 postos de apoio administrativo, cerca de 263 ocupados.

---

## 1. Objetivo

Hoje a COSEG confere a medição à mão, um colaborador por vez. Cruza três fontes que chegam por canais diferentes: a planilha Excel (por e-mail), os cartões de ponto e os atestados (PDF no SEI).

O sistema faz três coisas:

1. **Recebe** os dados da Sollo: a planilha de medição **no formato que ela já usa** (D18), o PDF de ponto e os anexos.
2. **Cruza** esses dados automaticamente com o ponto, por meio de regras numeradas (seção 6).
3. **Gera** as pendências, a minuta do ofício de saneamento, o IMR e a medição calculada.

Com o tempo (fases 2 e 3), a fiscalização passa a revisar só as exceções e a Sollo vê as pendências antes de enviar.

**Indicador de sucesso:** em agosto/2026 foram 10 dias entre o protocolo (08/09) e a NF (18/09). Com o sistema, a conferência deve caber no prazo do fluxo oficial: 3 dias úteis para a análise e 2 para as correções.

### 1.1 Roadmap por fases

O projeto é entregue em fases. Cada fase usa a anterior como base e **o modelo de dados é o mesmo em todas**: muda só **quem registra** cada informação e **por onde** ela entra. Por isso `Ocorrencia`, `ArquivoImportado` e `PendenciaInteracao` guardam a **origem** e o **autor** desde a Fase 1.

| | Fase 1: fiscalização | Fase 2: preposta | Fase 3: registro durante o mês | Fase 4: integração com o ponto (hipótese) |
|---|---|---|---|---|
| **Quem usa** | Operadores, fiscais e gestor da COSEG | + preposta da Sollo | + faturamento da Sollo | Todos |
| **Planilha** | A Sollo manda a **planilha atual** por e-mail. A **fiscalização importa** | Igual à Fase 1, ou a preposta importa | Substituída por uma **grade no sistema** (uma linha por colaborador), preenchida pela Sollo ao longo do mês | Igual à Fase 3 |
| **Ponto** | Um PDF único (cartões e atestados juntos), importado pela fiscalização | PDF assinado, **anexado pela preposta** | **Folha de ponto de cada pessoa anexada no colaborador**, conferida contra o que a Sollo registrou. O leitor já trabalha cartão a cartão, então serve igual | Dados vindos **direto do Tirvu por API**, sem passar pela Sollo |
| **Atestados e e-mails** | Importados ou vinculados pela fiscalização | **Anexados pela preposta em cada colaborador** | Anexados pela preposta quando o fato acontece | Igual à Fase 3 |
| **Resposta às pendências** | Fora do sistema (ofício e e-mail) | **No sistema**, em cada pendência | No sistema | No sistema |
| **Papel da fiscalização** | Confere tudo com apoio das regras | Confirma o que a preposta anexou | Revisa **só as exceções** e os casos graves | Igual à Fase 3 |
| **Perfil Sollo** | Existe no sistema, **sem usuários ativos** (parâmetro `solloOperaEnvio = false`) | **Continua sem operar o envio.** A preposta ganha um acesso **só para anexar documentos nos colaboradores** (mecanismo a definir no início da Fase 2) | **Ativo** (parâmetro `solloOperaEnvio = true`) | Ativo |

- **Fase 1 imediata = Conferidor de Faturamento (D27).** Enquanto o sistema não tem as regras, a fiscalização confere com o Conferidor, que roda só no computador de quem usa. O sistema assume a Fase 1 quando a etapa 3 estiver pronta, e o piloto compara os dois no mesmo mês.
- **Fase 1 = MVP.** Tudo o que é difícil entra aqui: leitor do PDF, importador da planilha atual, regras R01–R19, cálculos C01–C06, IMR e a minuta do ofício. **Pronta quando** a medição de um mês real anonimizado gerar no sistema um ofício equivalente ao manual (o Ofício 33 é o gabarito).
- **Fase 2.** A **preposta** (colaboradora da Sollo que trabalha no prédio) anexa **cada atestado e documento direto no colaborador** a que ele se refere. Assim, a conferência fica mais fácil, porque o documento já está na pessoa. Ela **não** envia a planilha, não processa e não envia a competência: isso continua com a fiscalização. A forma de acesso dela (um perfil próprio de preposta ou uma permissão limitada) e se ela também responde pendências no sistema são decididas no início da Fase 2. A preposta usa a rede interna e tem conta `@cidades.gov.br` (D20), então o acesso não é um impedimento.
- **Fase 3.** **A Sollo entra no sistema** (parâmetro `solloOperaEnvio = true`): envia os arquivos, vê a pré-checagem e responde pendências. A grade substitui a planilha mensal. A Sollo registra cada ocorrência (falta, atestado, cobertura aceita ou **recusada**, dispensa) **quando ela acontece**, e no dia 8 o mês já está quase pronto. O **PDF de ponto continua sendo a prova**, agora anexado **na ficha de cada colaborador**. O sistema confere o que a Sollo registrou contra o ponto, e essa conferência é um ponto de revisão (D21).
- **Plano de piloto (D26).** Cada fase é testada por **um mês** antes de avançar:
  1. **Fase 1 com um mês já fechado** (agosto/2026): o sistema deve gerar um ofício igual ou melhor que o Ofício 33 **e encontrar pelo menos os mesmos itens que o Conferidor** no mesmo mês (D27);
  2. se der certo, **Fase 1 no mês corrente**, em paralelo ao processo manual. **Mês escolhido: novembro/2026** (a Mayra aprovou as fases e o teste em 07/12; a Sollo envia a medição na semana de 07/12). Novembro é conferido primeiro no **Conferidor** (D27); o sistema roda o mesmo mês quando a etapa 3 estiver pronta, e os resultados são comparados. Rodar dados reais no sistema exige um **ambiente de piloto** separado do banco de dev (decisão D8 do passo 6, a definir);
  3. se der certo, **Fase 2 no mês seguinte**; depois, **Fase 3 no próximo**, e assim por diante.
- **Fase 4 (hipótese, a avaliar).** O Tirvu é um sistema de terceiro. Se ele oferecer API, o ponto pode entrar direto da fonte. Isso não contraria a D1: a D1 recusa um CSV **enviado pela Sollo**, que poderia ser alterado. Dados vindos do próprio Tirvu não passam pela Sollo. Depende de o Tirvu ter API e de a Sollo autorizar o acesso.

---

## 2. Decisões já tomadas

| # | Decisão | Origem |
|---|---|---|
| D1 | **Não haverá CSV de ponto.** O ponto entra como o **PDF original assinado** emitido pela Sollo (sistema Tirvu, certificado ICP-Brasil), porque um CSV poderia ser alterado. | Sollo/COSEG, 16/10 |
| D2 | A leitura do PDF de ponto será feita com **PdfPig** (.NET). Um teste de viabilidade leu 273/273 cartões e 8.463/8.463 dias sem anomalia. | 16/10 |
| D3 | **Fórmula da glosa:** a mesma da planilha de medição atual (seção 7, C01). | 16/10 |
| D4 | **Meio período não exige cobertura.** | 16/10 |
| D5 | **Dispensa de cobertura gera glosa desde a competência setembro/2026.** | 16/10. Ofício 36/2026 e Nota Informativa 5/2026 |
| D6 | **Houve repactuação.** Os valores vigentes são os da planilha de agosto/2026, não os do contrato. A tabela de valores tem vigência (seção 9). | 16/10 |
| D7 | ~~A Sollo aceita usar portal e planilha em modelo fixo.~~ **Substituída pela D18.** O portal para a Sollo fica para a Fase 2 | 16/10; revista em 30/11 |
| D8 | **Dados de protótipo anonimizados:** CPF com os 2 últimos dígitos "XX" e último sobrenome reduzido à inicial. Exemplo: `054.841.861-XX`, "Giovana Yumi Claudino N." | 16/10 |
| D9 | **Stack:** React na Vercel, API .NET no Railway (Docker), Postgres e Storage no Supabase. | 16/10 |
| D10 | Internamente, o colaborador é identificado pelo **CPF**, que vem do **cabeçalho do cartão de ponto**. **A planilha de medição não tem CPF, só o nome** (e a matrícula, quando houver). Por isso a ligação planilha → colaborador é feita **pelo nome normalizado** (sem acento, maiúsculas, espaços únicos), depois pela matrícula. Quando não houver correspondência exata, o sistema **sugere** o colaborador mais parecido e a fiscalização confirma. O nome confirmado fica gravado como **nome alternativo** do colaborador, e no mês seguinte a ligação é automática. | Análise dos dados; corrigida por João Gabriel em 30/11 |
| D11 | **IMR, faixa de 66 a 74 pontos = 8% de desconto.** O "0%" do Anexo IV é erro de digitação. | Fiscalização, 16/10 |
| D12 | **Saldo de horas sem tolerância:** qualquer saldo diferente de zero sem compensação formalizada é irregular. | Fiscalização, 16/10 |
| D13 | **Dispensa:** basta o e-mail da chefia imediata como evidência. O fiscal dá "ciente", o que no sistema é um registro feito pelo fiscal, sem bloquear o fluxo. | Fiscalização, 16/10 |
| D14 | **Meio período abonado por atestado:** não exige cobertura (D4) e **não gera glosa**. Não conta como falta. | Fiscalização, 16/10 |
| D17 | **VA/dia depende do cargo:** R$ 47,00 para o secretariado (Técnico em Secretariado, Secretário Executivo I e II Bilíngue) e R$ 46,38 para os demais (seção 9). | Fiscalização, 16/10; confere com a planilha de agosto e o TR 5.3.5.4–5 |
| D15 | **Remuneração e valor do posto:** os do print da planilha e de agosto/2026 (seção 9). **Não há data de vigência formal.** O sistema registra "vigente a partir da competência 08/2026". | Fiscalização, 16/10 |
| D16 | **Provisões:** seguem os percentuais **itemizados** da planilha (Grupo A = 7,39%, total de 32,82%). O "33,03%" do cabeçalho fica como divergência conhecida. Os percentuais ficam **parametrizáveis**, para corrigir sem alterar código. As provisões **não alteram o valor faturado** (P), porque servem à conta vinculada. | Aceito pela fiscalização, 16/10 |
| D18 | **A planilha continua a atual da Sollo** (layout de `Medição Agosto MCID_FINAL_Sollo_backup.xlsx`, colunas A–AD). A equipe da Sollo está acostumada a ela e o projeto ainda está evoluindo, então **não se troca o formato agora**. O sistema lê esse layout, **recalcula** as colunas calculadas e **aponta as diferenças** (R19). O modelo fixo de duas abas sai do MVP. Na Fase 3 a planilha é substituída por uma grade no sistema | João Gabriel, 30/11 |
| D19 | **Projeto em fases** (seção 1.1). A Fase 1 (MVP) é usada só pela fiscalização | João Gabriel, 30/11 |
| D20 | A **preposta** usa a rede interna do MCID e tem conta institucional `@cidades.gov.br`, como terceirizada do órgão. O acesso dela ao sistema na Fase 2 não depende de liberação externa. A Sollo já conhece os nomes dos colaboradores (é a empregadora), então mostrar nomes à preposta não é exposição nova | João Gabriel, 30/11 |
| D26 | **A Sollo fica fora do envio até a Fase 3.** Na Fase 2 só a preposta participa, e só anexando documentos nos colaboradores. O parâmetro `solloOperaEnvio` (docs/02) liga a Sollo na Fase 3. **Piloto:** cada fase é testada por um mês, começando pela Fase 1 com agosto/2026 (comparação com o Ofício 33), depois o mês corrente, e só então a fase seguinte (seção 1.1) | João Gabriel, 03/12 |
| D25 | **Respostas da Mayra (01/12).** Confirmados: cobertura nos dois cartões com a mesma pessoa; requisito do substituto com escolaridade nunca inferior (R07); dois meios períodos = dia inteiro (R10); TRCT na demissão (R15); divergência planilha × ponto gera pedido de esclarecimento à empresa (R09); provisões só para retenção na conta vinculada (D16); FGTS e INSS com um mês de atraso. **Mudou:** a compensação é comprovada por **e-mail da chefia autorizando** (R04); o sistema **aponta possível desvio de função** e a equipe valida (R20); a conferência dos atestados fica mais fácil se o sistema **já sugerir os atestados de cada colaborador** (seção 5.3). Os documentos chegam **protocolados no SEI ou por e-mail** (Q9). Pendentes: Q15 e Q17 a Q20 | Mayra, 01/12 |
| D24 | **A Sollo pode ver a glosa e a medição**, porque precisa delas para acompanhar o pagamento. **Substitui** a restrição de valores decidida em 16/10. Para não desfazer o que já foi construído, o mecanismo `valoresRestritos` **continua no contrato da API**, mas passa a ser controlado por um parâmetro do contrato, `restringirValoresSollo`, com **padrão `false`**. Com `false`, a Sollo vê os mesmos valores que a fiscalização, em qualquer status. Vale também antes do fechamento: é a própria Sollo que preenche a planilha de medição (Q14) | João Gabriel, 30/11 |
| D21 | Na Fase 3 a Sollo **continua registrando** as ocorrências e **anexa o PDF de ponto**. A comparação "registro da Sollo × ponto" é um ponto de revisão, não uma etapa a ser removida | João Gabriel, 30/11 |
| D22 | **Cobertura recusada** (o substituto convidado recusou) **não tem efeito na glosa**. É só registro. A ausência do titular segue as regras normais: se ninguém cobriu e não há dispensa, R01 se aplica | João Gabriel, 30/11 |
| D27 | **O Conferidor de Faturamento é a Fase 1 imediata e a especificação da etapa 3.** Uma integrante da equipe da COSEG fez uma ferramenta local (página HTML, sem servidor) que já confere a medição contra ponto, folha, pagamentos, VA/VT, FGTS, INSS, atestados e admissões/demissões, e gera planilha corrigida, relatório e ofício. Ela liberou o código e **trabalha no projeto**. Decisão (caminho A): a fiscalização **usa o Conferidor já**, como está, enquanto o sistema incorpora as regras dele na etapa 3 e acrescenta o que ele não tem (histórico, vários usuários, auditoria, Fases 2 e 3). Os dois **se completam**. As regras e as divergências estão no `docs/03`. "COMPARECIMENTO DP" passa a ser meio período **sem documento exigido**, como no Conferidor | João Gabriel, 07/12 |
| D29 | **O IMR segue o modelo oficial do CA 22/2025** (o mesmo assinado para outubro/2026): 12 indicadores com peso leve (2), médio (5) ou grave (12) por ocorrência, faixas de 0% a 15% sobre a fatura, apuração mensal e não cumulativa, e glosa separada do IMR (seção 6 e C06). Substitui os "6 pontos" que tínhamos anotado. Confirma a D11 (66–74 = 8%) | Mayra e modelo do IMR, 07/12 |
| D28 | **Escopo ampliado agora:** os documentos do pacote mensal que o Conferidor já confere entram no sistema: relação nominal VA/VT, folha de pagamento, comprovante de salários, comprovantes de VA e VT, FGTS (relação e guia), INSS/DCTFWeb, documentação de admissão e o **checklist do mês** (NF e certidões incluídas). Regras propostas R21 a R29 (`docs/03`, seção 3). Esses documentos têm salário e dados bancários: valem as mesmas regras de dados pessoais do ponto | João Gabriel, 07/12 |
| D32 | **Ajustes do piloto de novembro (08/12):** entram agora, como etapa **3c**, as ideias do teste e os pedidos da autora do Conferidor (`docs/03`, seções 8 e 9; `docs/02` v0.8): atestados com contexto (quadradinhos do mês e cartão ao lado), ausências e coberturas **por dia com o resultado de glosa**, cadastro do colaborador a partir da linha da planilha, R12 ampliada (6 h contínuas), R30, e **natureza** de cada pendência (comprovada, indício, depende de esclarecimento) com **evidências**. Princípio mantido: o sistema aponta e sugere; **nada vira glosa ou irregularidade sem a decisão da fiscalização**. Ficam para depois: leitura de e-mails, INSS/FGTS e análise documental (etapa 3b); responsável, providência, reincidência e histórico (etapa 4, T07); relatório consolidado (etapa 5) | João Gabriel e autora do Conferidor, 08/12 |
| D31 | **Produção externa hoje (08/12, substitui o "só localhost" da D30):** 4 usuários testam novembro do próprio computador. **Front na Vercel** (repositório privado do GitHub). **API na Railway** em contêiner Docker (a Vercel não roda .NET), com **volume persistente** para os arquivos até o Supabase Storage existir. **Banco: projeto Supabase novo de produção** (São Paulo, Data API desligada), nunca o de dev. **O Neon continua só para os testes automáticos.** Os usuários são do sistema (tabela própria), criados pelo seed de produção, sem os `@teste.local`. Mínimo de segurança antes de pôr dado real: CORS só para o domínio da Vercel, `ForwardedHeaders`, chaves próprias de produção, previews da Vercel protegidos, travas produção × dev. Coberto pela D23 | João Gabriel, 08/12 |
| D30 | **Piloto (08/12):** o teste real é com o **faturamento de novembro/2026**, que chega esta semana, e a VM da TI não fica pronta a tempo. A API e o front rodam **na máquina do serviço** (só `localhost`) e o banco fica num **projeto Supabase novo, só do piloto** (`medicao-sollo-piloto`, região São Paulo, Data API desligada), **nunca** o de dev; o Neon continua só para testes. Dados reais nesse banco estão cobertos pela D23 (a TI está formalizando a liberação). Os arquivos (PDFs, planilha, atestados) ficam só na pasta local. Travas nos dois sentidos (perfil `Piloto` × banco de dev, marcador "ambiente" no banco). O seed do piloto cria só os usuários de quem vai usar. **Ensaio antes com agosto.** Depois do piloto: Docker para uma **VM Linux da TI** (como a do sistema de dotação), primeiro só na rede interna e depois exposta; o backup é da TI | João Gabriel e TI, 08/12 |
| D33 | **Ambientes (10/12).** Vercel + Railway + Supabase de produção passam a ser o **ambiente de homologação**: o usuário acompanha e os chefes (não são de TI) veem as novidades. Tudo o que for aprovado sobe para lá. **Produção de verdade = servidores da TI** (VM, rede interna), quando a **Fase 2** estiver pronta (até ela só há usuários internos: fiscalização e preposta, D20). A exposição externa vem com a **Fase 3**. **Previews por branch** para os chefes: o link fixo do branch (`medicao-sollo-web-git-<branch>-...vercel.app`) entra no CORS da API e `VITE_API_URL` vale também em Preview. **Regra:** a API sobe antes e é sempre compatível com o front anterior; um preview do front só usa rotas que a API publicada já tem | João Gabriel, 10/12 |
| D34 | **Ordem do trabalho (10/12).** (1) Ajustes do piloto de novembro (bloco **3c-C**). (2) Terminar as telas "Em construção" da Fase 1 (pendências e decisão, etapa 4; ofício e relatório, etapa 5; cadastros; auditoria). (3) Coisas novas: sub-abas da competência **Faturamento · VA/VT · INSS e FGTS** (etapa 3b, ampliada), comprovantes anexados viram acompanhamento, tela de **Painéis** (a tela Início continua). (4) **Fase 2** (preposta). (5) Servidor da TI. Ajustes pequenos entram junto com a construção | João Gabriel, 10/12 |
| D35 | **Mudança de rumo (10/12, provisória, a detalhar).** O fluxo principal passa a ser o da **preposta (RH)**: o funcionário homologa o atestado na empresa terceirizada e o entrega à preposta, que trabalha no prédio; ela o escaneia e **registra no sistema durante o mês** (colaborador, data ou período, tipo do documento, arquivo, e a cobertura: teve ou não, quem cobriu, ou o **e-mail da chefia** negando a cobertura). No fim do mês ela sobe o **Excel do ponto** (o Tirvu exporta em Excel), e o sistema cruza as faltas do ponto com o que ela registrou. A **fiscalização só confirma** os atestados e as regras, anota recorrências (vão ao ofício) e, se faltar documento, a preposta anexa pelo sistema. Todo **dia 28** o sistema gera para o DP da Sollo o **PDF com os atestados do mês** e o **relatório em Excel** (modelo: planilha de ausências), que o DP usa para descontar VA e VT. **Perfis:** fiscalização, preposta e admin; a Sollo fora por enquanto. **Única fase futura:** API do Tirvu no lugar do Excel. Isso **substitui** a divisão em Fase 1 e Fase 2 (seção 1.1) e a importação do PDF único como entrada principal (o PDF único vira a rotina de validação de novembro). Pausadas as novidades sobre o PDF único (B5, busca por nome). Tudo sobe no ambiente atual (D33) enquanto é construído; a VM da TI é pedida quando quase tudo estiver pronto e vira a produção real. Detalhes em `docs/04-fluxo-preposta.md` | João Gabriel, 10/12 |
| D23 | **Hospedagem:** a TI permite hospedagem externa (Vercel, Railway, Supabase) **neste primeiro momento**, para facilitar atualizações e validar a ideia, **inclusive com dados reais** (Q10). Os **repositórios de código** continuam sem nenhum dado real (D8 vale para código, testes e mocks). No futuro, a TI pode oferecer um **banco de dados ou uma VM** do órgão. O código deve continuar **portátil**: API em contêiner Docker, PostgreSQL padrão (sem recursos exclusivos do Supabase) e armazenamento de arquivos atrás de uma interface (Supabase Storage hoje, disco ou outro serviço amanhã) | João Gabriel e TI, 30/11 |

---

## 3. Perfis de usuário

| Perfil | Quem (hoje) | Pode |
|---|---|---|
| **Sollo – Faturamento/Preposto** | Faturamento, preposta. **Sem usuários ativos na Fase 1**; ativo a partir da Fase 2 | Enviar a competência, ver a pré-checagem, responder pendências, anexar documentos |
| **COSEG – Operador** | Equipe que opera a medição | Conferir, abrir, editar e sanear pendências, ajustar a medição, gerar o ofício |
| **COSEG – Fiscal** (técnico/administrativo) | Fiscais titulares e substitutos | O mesmo que o Operador, e validar o IMR |
| **COSEG – Gestor** | Gestor do contrato e substituta | Fechar a medição, autorizar a NF |
| **Leitura/Avaliação** | Base histórica e relatórios | Só consulta e exportação |

No protótipo, o login é simples (e-mail e senha, JWT). O gov.br e o AD ficam para depois.

---

## 4. Ciclo de vida da competência (estados)

```
Rascunho (Sollo) ──enviar──▶ Enviada ──▶ Em conferência ──▶ Em saneamento ◀──┐
                                                  │              │ Sollo responde
                                                  │              ▼            │
                                                  │          Respondida ──────┘ (nova rodada, se preciso)
                                                  ▼
                                               Fechada ──▶ NF autorizada ──▶ NF recebida ──▶ Encaminhada ao SEI
```

- **Rascunho:** a Sollo sobe os arquivos e vê a **pré-checagem**, ou seja, as pendências que o sistema já detecta. Ela pode corrigir antes de enviar. **Na Fase 1** quem sobe os arquivos é a fiscalização, e a competência pode passar direto de `Rascunho` para `Em conferência` pela ação da fiscalização. Os estados são os mesmos; só muda quem executa a transição.
- **Em saneamento:** cada pendência tem seu próprio status (aberta, respondida, sanada, mantida/glosada). A competência só fecha quando não há pendência aberta.
- Fica reservado para depois, fora do MVP, o status de pendência **"Aguardando competência seguinte"**. Ele serve para FGTS e INSS, que só podem ser conferidos no mês seguinte.

---

## 5. Entradas

### 5.1 Planilha de medição atual da Sollo (xlsx, layout A–AD) — D18

A Sollo continua mandando a planilha **no layout que já usa** (`Medição Agosto MCID_FINAL_Sollo_backup.xlsx`): uma linha por colaborador, colunas A–AD, com fórmulas e uma coluna de observação em texto livre.

**Colunas, por frequência de mudança:**

| Grupo | Exemplos | Quando muda |
|---|---|---|
| **Lançamentos do mês** | `FALTA (DIA)` (L), `FALTA (HORA)` (M), `FALTA (MINUTO)` (N), `COBERTURA` (O), observação | **Todo mês** |
| **Cadastro** | CPF, matrícula, nome, cargo, admissão, demissão, optante e valor de VT | **Em outros momentos** (admissão, demissão, troca de cargo, mudança de VT) |
| **Calculadas** | Valor do posto (E), dias (K), total (P), glosa, VA (T), salário proporcional (Y), provisões (até AD) | Fórmulas da planilha |

**O que o sistema faz com ela:**
1. Lê o **cadastro** e os **lançamentos** de cada linha. **A planilha não tem CPF**: a linha é ligada ao colaborador pelo nome normalizado e pela matrícula, com confirmação da fiscalização quando houver dúvida (D10).
2. **Ignora os valores das colunas calculadas como fonte** e **recalcula tudo** com C01–C06.
3. Compara o recalculado com o que a Sollo calculou. Diferença vira aviso (R19). Em agosto, isso teria pegado Y155, Y176 e T121 (seção 7).
4. Compara os lançamentos L, M, N e O com o que o **ponto** mostra para o mesmo colaborador (R09).
5. Guarda o texto da observação. Ele é exibido ao fiscal e pode ser usado como **sugestão** (por exemplo, a palavra "dispensa"), nunca como fonte única.

**O mapeamento exato coluna → campo** (letra, título e tipo) é levantado pela sessão do backend na etapa 2, a partir de uma **cópia anonimizada** da planilha em `dados-locais/`. O importador deve localizar as colunas **pelo título do cabeçalho**, não só pela letra, porque a Sollo pode inserir colunas.

**De onde vem o "tratamento" de cada ausência**, já que a planilha atual não tem a aba `Ocorrências`:
- **Cobertura:** do ponto (`Cob.:` no titular e `Sub.:` no substituto) e da coluna O.
- **Dispensa:** do anexo de e-mail da chefia, vinculado à ausência. Na Fase 1, quem vincula é a fiscalização; a partir da Fase 2, a preposta.
- **Compensação:** do anexo de acordo, vinculado da mesma forma.
- **Sem cobertura:** ausência de dia inteiro no ponto sem nenhum dos três acima.

### 5.1-A Modelo fixo de duas abas (adiado; referência para a grade da Fase 3)

O modelo abaixo **não é usado no MVP** (D18). Ele fica registrado porque descreve bem os campos que a **grade da Fase 3** vai pedir à Sollo.

**Aba `Postos`:** uma linha por colaborador alocado na competência.

| Coluna | Tipo | Observação |
|---|---|---|
| CPF | texto `999.999.999-99` | Chave |
| Matrícula | texto | Só para referência |
| Nome | texto | |
| Cargo | lista fechada | Os 8 cargos da tabela vigente |
| Data de admissão | data | |
| Data de demissão | data, opcional | |
| Optante de VT | Sim/Não | |
| Valor VT/dia | número, opcional | |

O VA/dia **não** é informado pela Sollo: vem do cadastro de valores do cargo (seção 9).

**Aba `Ocorrências`:** uma linha por ocorrência, que substitui o texto livre da antiga coluna "OBSERVAÇÃO".

| Coluna | Tipo | Observação |
|---|---|---|
| CPF do titular | texto | |
| Data início | data | |
| Data fim | data | Igual à data de início se for um dia só |
| Tipo | **lista fechada**, veja abaixo | |
| Fração do dia | 1 ou 0,5 | 0,5 = meio período |
| Horas e minutos de falta | opcional | Para faltas parciais |
| Tratamento | `Cobertura` / `Dispensa` / `Compensação` / `Sem cobertura` / `Cobertura recusada` | **Cobertura e dispensa ficam separadas**, ao contrário de hoje. `Cobertura recusada` (Fase 3) é só registro e não altera a glosa (D22) |
| CPF do substituto | texto, se o tratamento for Cobertura | |
| Arquivo de evidência | nome do arquivo anexado | Atestado, e-mail de dispensa, acordo de compensação, TRCT |

**Tipos de ocorrência**, tirados dos valores reais do ponto de agosto: Atestado médico, Atestado de comparecimento, Atestado de acompanhamento, Declaração de comparecimento, Atestado de óbito, Falta justificada, Falta injustificada, Afastamento INSS, Licença-maternidade, Licença-casamento, Férias, Suspensão, Abono, Abono sem compensação, Compensação, Trabalho externo, Desligamento, Ressalva judicial.

### 5.2 PDF de ponto (original assinado)

- O PDF é lido com PdfPig, ancorando as colunas pela coordenada x do cabeçalho da grade.
- Há **dois layouts**:
  - **simples:** feristas e reservas, colunas Data | Dia | Posto | Horários | Observações;
  - **estendido:** postos do MCID, com as colunas Carga, (-), (+), H.E., B.H. e B.Saldo.
- Em cada cartão o sistema extrai:
  - o cabeçalho: nome, matrícula, cargo, jornada, admissão, lotação e CPF;
  - os dias: posto do dia, até 4 batidas (com a flag `*` de ajuste), saldos e observação;
  - o rodapé: dias trabalhados, saldo do mês e faltas (I/J).
- As coberturas aparecem nas duas pontas:
  - no titular, `<motivo> >> Cob.: NOME` (o nome vem **truncado**);
  - no ferista, `Sub.: NOME` (nome completo, e o posto do dia passa a ser o do titular).
- **Integridade (D1):**
  - o sistema guarda o arquivo original sem alteração, com o **hash SHA-256**;
  - verifica em cada cartão a linha "Arquivo assinado digitalmente por …". Em agosto, 6 cartões não tinham essa linha.
  - A **validação criptográfica** da assinatura fica fora do MVP (seção 12).
- O parser não deve falhar com:
  - matrículas malformadas (zeros à esquerda, CPF no campo matrícula);
  - nomes de posto truncados em cerca de 15 caracteres;
  - valores do rodapé numa linha y ligeiramente deslocada.

### 5.3 Anexos

- São atestados, e-mails de dispensa, acordos de compensação, TRCTs e outros.
- **Fase 1:** os atestados chegam **no mesmo PDF do ponto**, protocolado no SEI ou enviado por e-mail (Q9). Em agosto, os 273 cartões vêm primeiro e as 200 páginas de documentos depois, **sem relação de posição** com o dono. O importador separa essas páginas e **sugere** a qual colaborador cada uma pertence **pelo CPF ou pelo nome encontrado no texto** (175 das 200 têm texto). As páginas escaneadas sem texto ficam sem sugestão, e a fiscalização escolhe. Assim, ao abrir um colaborador, a equipe vê os atestados prováveis dele, como pediu a fiscalização (D25). A fiscalização confirma o vínculo e liga o atestado à ausência. E-mails de dispensa e de compensação são anexados à parte.
- **Fase 2 em diante:** a preposta anexa **direto no colaborador e na ausência**, um arquivo por documento. O nome padronizado `CPF-sem-pontos_AAAAMMDD_TIPO.pdf` deixa de ser necessário, porque o vínculo é feito na tela.
- Os atestados são fotos e scans e **não serão lidos por OCR**. Os dados deles (tipo, datas) vêm do ponto ou de quem vincula, e o fiscal confere a imagem.
- Ficam guardados no Supabase Storage, num **bucket privado**, com acesso por URL assinada de curta duração.

---

## 6. Motor de regras

Cada regra gera uma **pendência** com tipo, colaborador, datas, texto padrão e, quando se aplica, pontos de IMR e glosa sugerida. As regras são **parametrizáveis por contrato**, porque outros contratos virão depois.

Legenda de severidade: **P** = pendência (bloqueia o fechamento até ser sanada); **A** = aviso (não bloqueia).

| ID | Regra | Sev. | Gera | Fonte |
|---|---|---|---|---|
| R01 | Ausência de dia inteiro com tratamento "Sem cobertura" (com a planilha atual, D18: ausência de dia inteiro no ponto sem `Cob.:` e sem dispensa ou compensação vinculada) | P | Pendência "ausência de cobertura", IMR 5 pts/dia (D29), glosa do dia | Ofício 33 item 3; Anexo IV; TR 5.1.20 |
| R02 | Tratamento "Dispensa" sem anexo de e-mail da chefia imediata. **09/12 (provisório, Q33):** só vale para dia que **conta como ausência** (dia inteiro ou meio período sem trabalho). Abono de horas num dia com batidas não gera R02 | P | Pendência "dispensa sem comprovação" | Ofício 33 itens 2.2–2.4 e 2.11; D13 |
| R03 | Tratamento "Dispensa" com comprovação | — | **Glosa do dia** (D5), sem IMR. O fiscal registra "ciente" (D13) | D5; D13; TR 5.1.18 |
| R04 | Compensação sem anexo do **e-mail da chefia autorizando a compensação** das horas (D25). **08/12:** um e-mail pode autorizar vários períodos. Basta **um anexo confirmado** de autorização de compensação do colaborador na competência, e sai **uma pendência por colaborador** com a lista de datas, não uma por período | P | Pendência "compensação sem comprovação" | Ofício 33 item 2.5; TR 6.21–6.33 |
| R05 | Cobertura declarada na planilha sem `Sub.:` correspondente no ponto do substituto | P | Pendência "cobertura sem registro no ponto" | Ofício 33 item 2.1 |
| R06 | Cobertura `Cob.:` no titular divergente do `Sub.:` no ferista (pessoa diferente no mesmo dia) | P | Pendência "divergência de cobertura" | Achado em agosto/2026 (20–21/08) |
| R07 | Substituto não cumpre os requisitos do cargo coberto (escolaridade, registro, experiência). **Escolaridade do substituto precisa ser compatível com a do cargo coberto, nunca inferior** (D25). **08/12:** sem escolaridade cadastrada, presume-se a **exigida pelo cargo do próprio substituto** (ele foi contratado cumprindo esse requisito). A R07 dispara quando o cargo coberto exige **mais** que isso | P | Pendência "requisito do substituto" | Ofício 33 itens 1.1 e 2.6; Anexo I; TR 5.1.20 |
| R08 | Ocorrência de atestado (no ponto ou na planilha) sem arquivo anexado. **08/12:** só comprova o anexo ou a página **confirmada** pela fiscalização (T03). Página apenas sugerida não conta, mas a pendência avisa que há sugestão esperando confirmação | P | Pendência "atestado não localizado" | Ofício 33 itens 2.9 e 2.10; TR 5.1.19 |
| R09 | Divergência planilha × ponto. Com a planilha atual (D18): os lançamentos L, M, N ou O do colaborador diferem do que o ponto mostra no mês. Com a grade da Fase 3: ocorrência só numa das fontes, ou com datas diferentes. **07/12:** a diferença precisa ser de **1 dia ou mais** (como no Conferidor). Se a Sollo faturou **a mais** que o ponto sustenta → pendência (P). Se faturou **a menos** → só aviso (A) "faturado abaixo do ponto", que não entra no ofício e serve para pegar erro de leitura no piloto. Colaborador **sem cartão** no PDF não gera R09 (não há o que comparar): os dias ficam como a planilha lançou e sai a R14 | P ou A | Pendência "divergência planilha × ponto" ou aviso "faturado abaixo do ponto" | Ofício 33 item 2.7; D27 |
| R10 | Meio período abonado por atestado (fração 0,5): **não exige cobertura e não gera glosa** (D4, D14). Exige o anexo do atestado (R08). Se as ocorrências do mesmo dia somarem 1 (por exemplo, atestado de manhã e atestado à tarde), o dia é tratado como **dia inteiro**, e R01, R02 e R03 se aplicam. **Confirmado pela fiscalização (Q13):** dois atestados de comparecimento de meio período no mesmo dia caracterizam falta do dia e exigem cobertura ou dispensa | A/P | Nada, se for só meio período; pendência se o dia somar inteiro e não houver tratamento | D4; D14; Ofício 33 item 2.8 |
| R11 | Saldo de banco de horas (B.Saldo do mês) **diferente de zero**, sem tolerância (D12), sem compensação formalizada | P | Pendência "saldo de horas". IMR 5 pts por colaborador (D29) **só quando a fiscalização mantém a pendência** depois da resposta da Sollo (Q30, Mayra 08/12) | D12; Ofício 33 item 4; TR 5.1.14 (banco de horas proibido); Anexo IV |
| R12 | **v0.8 (08/12, pedido da autora do Conferidor):** dia com um **trecho de trabalho contínuo acima de 6 horas** (parâmetro `limiteJornadaContinuaMinutos` = 360) entre duas batidas consecutivas de entrada e saída, **em qualquer jornada**. Inclui o caso antigo (carga 08:00 com só 2 batidas). A pendência cita a data e os horários das batidas. **A partir da 3ª ocorrência** do mesmo colaborador, a pendência passa a ser marcada como **advertência**. A contagem é **dentro do mês** e não gera pontos no IMR (Q15) | P | Pendência "ausência de intervalo"; "advertência" a partir da 3ª | Ofício 33 item 4; Contrato 9.41 |
| R13 | Cartão sem a linha de assinatura digital | P | Pendência "ponto sem assinatura", IMR 5 pts por funcionário (D29) | D1; Anexo IV (controle de ponto) |
| R14 | Colaborador da aba `Postos` sem cartão de ponto, ou cartão MCID sem colaborador na aba. **v0.8 (08/12):** quem foi **demitido na competência sem nenhum dia útil trabalhado** no mês (demissão no 1º dia útil ou antes) **não** gera R14; quem trabalhou ao menos um dia continua precisando do cartão desses dias. A linha sem cartão entra no cálculo depois de ligada a um colaborador (`cadastrar-colaborador`, `docs/02` 3.5-A) | P | Pendência "ponto ausente" ou "colaborador não medido", IMR 5 pts (D29) | Anexo IV (controle de ponto) |
| R15 | Data de demissão na competência sem TRCT anexado | P | Pendência "documentação demissional" | E-mails de 09/09 a 16/09; TR 6.37.1.16–20 |
| R16 | Divergência cadastral planilha × ponto (nome, admissão, cargo, matrícula) | A | Aviso | Análise dos dados (33 nomes, 10 admissões, 1 cargo) |
| R17 | Férias nos cargos Assistente Administrativo I e II e Assistente Técnico Especializado: **não exigem cobertura**. Nos demais cargos, R01 se aplica | — | Isenta R01 | TR 5.1.21.1 |
| R18 | ~~Cobertura cuja primeira batida do substituto ocorre mais de 1h após o início da jornada~~ **Removida (Mayra, 07/12): chegar mais de 1h depois não gera efeito.** O número fica reservado para não renumerar as demais | — | — | Q18 |
| R20 | **Possível desvio de função:** o ponto mostra o colaborador trabalhando, fora de uma cobertura registrada, num posto de **cargo diferente** do contratado para ele. O critério exato ainda será definido com a fiscalização (Q16) | A | Aviso "possível desvio de função". **A equipe valida**; o sistema só aponta | Mayra, 01/12; Ofício 33 item 1 |
| R30 | **Registro de ponto inconsistente** (v0.8, pedido da autora do Conferidor): número ímpar de batidas num dia trabalhado, batida fora de ordem (saída antes da entrada) ou batidas repetidas no mesmo minuto | A | Aviso "registro de ponto inconsistente", com a data e as batidas. Não entra no ofício, salvo se promovido a pendência manual | Pedido de 08/12 (`docs/03`, seção 8) |
| R21 | **Cobertura em dobro:** o substituto aparece cobrindo outro posto (`Sub.:` no cartão dele ou `Cob.:` no titular) num dia útil em que **também trabalhou no próprio posto** (tem batidas e não está ausente nem coberto) | P | Pendência "cobertura em dobro" | Conferidor (D27), verificação 4 |
| R19 | Duas conferências da planilha, ambas com tolerância `toleranciaValoresReais`. **(a) Cálculo:** valor calculado pela Sollo (P, glosa, VA, Y, provisões) **diferente** do recalculado com C01–C06 **a partir dos números da própria linha**. **(b) Valores do cargo (07/12):** valor do posto, remuneração ou VA/dia da linha **diferentes** do `ValorCargo` vigente na competência (Conferidor, verificações 9 a 11). A diferença de **dias** (faltas e coberturas lançadas pela Sollo × ponto) **não** é R19: sai como R01/R09, para não contar o mesmo problema duas vezes | A | Aviso "cálculo da planilha divergente" ou "valor fora da tabela do cargo", com os dois valores lado a lado. Prevalece o valor do sistema, salvo ajuste manual (6.1), e o sistema **nunca aumenta** o faturado | D18; erros de agosto em Y155, Y176 e T121 (seção 7); D27 |

### 6.1 Ajuste manual justificado

O sistema **sugere**; quem decide é a fiscalização. Os perfis Operador, Fiscal e Gestor podem:
- **dispensar uma pendência**, mudando o status para "aceita pela fiscalização";
- **sobrescrever um valor calculado** (por exemplo, abonar uma falta por motivo humanitário do RH).

Em ambos os casos, a **justificativa em texto é obrigatória**. O registro guarda o valor calculado, o valor ajustado, o autor e a data, e o ajuste aparece destacado na medição e no relatório. É assim que entram os "casos à parte" sem esconder a regra.

**Pontos por indicador do IMR** (D29: modelo oficial do IMR do CA 22/2025, o mesmo usado em outubro/2026). Cada ocorrência vale o **peso** do indicador: **leve = 2, média = 5, grave = 12**. São os valores padrão de `imrPontos`:

| Indicador | Peso (pontos por ocorrência) | Como conta | No sistema |
|---|---|---|---|
| Cobertura (disponibilização de cobertura) | 5 | Por dia sem cobertura | Automático (R01). Dispensa **não** gera pontos; férias isentas pela R17 também não |
| Cracha (crachá e uniforme) | 2 | Por ocorrência | Manual |
| GestaoJornada (excesso de horas negativas ou positivas) | 5 | Por colaborador e ocorrência | Automático (R11), mas **só conta com a pendência `Mantida`** (Q30) |
| DocumentacaoTrabalhista (certidões CRF, CNDT etc.) | 5 | Por documento não entregue | Automático (R29, D28) |
| AtrasoVerbas (salário, benefícios, FGTS, INSS, férias) | 12 | Por funcionário e situação | Automático (R24, R25, R26, R28, D28) |
| ExposicaoInformacao | 12 | Por ocorrência | Manual |
| DocumentacaoNaoApresentada (pedida pela fiscalização) | 5 | Por ocorrência | Manual (candidata a automático: pendência sem resposta no saneamento) |
| ControlePonto | 5 | Por funcionário | Automático (R13, R14) |
| PoliticaAssedio | 12 | Por caso | Manual |
| ReservaVagas (PCD, aprendizes, vítimas de violência doméstica) | 12 | Por caso | Manual |
| QualificacaoTecnica | 2 | Por funcionário sem comprovação | Automático (R07) |
| Lgpd (vazamento ou uso indevido de dados pessoais) | 12 | Por funcionário | Manual |

**Pontuação do IMR:** soma de ocorrências × peso. **Exemplo real (outubro/2026):** 2 dias sem cobertura × 5 + 1 controle de ponto × 5 = **15 pontos**, faixa de tolerância, 100% da fatura. A apuração é **mensal e não cumulativa**. O IMR é **separado da glosa**: a glosa paga só o serviço prestado (C01, C02) e o IMR desconta um percentual da fatura (C06), conforme a observação 3 do modelo.

---

## 7. Cálculos (replicam a planilha atual, D3)

Notação: E = valor do posto vigente; d = número de dias do mês; K = dias faturados (proporcional a admissão e demissão); L = faltas em dias; M = faltas em horas; N = faltas em minutos; O = dias de cobertura **efetiva**; V = VT.

**Repactuação no meio do mês (Q29, Mayra 08/12: vale "a partir do dia"):** quando o cargo tem duas vigências na competência, E e F viram a **média ponderada pelos dias corridos** de cada vigência, `E = (E₁ × d₁ + E₂ × d₂) / d`, e as fórmulas abaixo não mudam. O VA usa o valor/dia vigente em **cada dia** de VA. O aviso `CARGO_VIGENCIA_NO_MES` só informa que o cálculo foi proporcional. Na R19 (b), a linha é aceita se bater com **qualquer** dos valores vigentes no mês ou com a média ponderada.

| ID | Cálculo | Fórmula |
|---|---|---|
| C01 | **Total do posto** | `P = (K − L + O) × E/d − M × E/(d × 8,8) − N × E/(d × 8,8 × 60) + V` |
| C02 | **Glosa** | `E − P` (por linha e no total) |
| C03 | **VA** | `VA/dia × dias de VA` |
| C04 | **Salário bruto proporcional** | `Y = F/K × (K − L)`, em que F = remuneração do cargo |
| C05 | **Provisões** | 13º = Y × 8,33%; férias = Y × 12,10%; FGTS rescisão = Y × 5,00%; Grupo A = Y × 7,39%; total = soma, 32,82% (D16) |
| C06 | **Faixa do IMR** (D29) | 0–25 pts: 0% (tolerância) · 26–35: 1% · 36–44: 2% · 45–54: 4% · 55–65: 6% · **66–74: 8%** (D11) · 75–90: 10% · 91–100: 12% · acima de 100: 15%. O percentual incide sobre o valor da fatura. **Alerta:** faixa "acima de 100" em 3 meses seguidos ou 4 intercalados pode abrir processo de rescisão |

**Como o sistema obtém L, M, N e O:**
- L, M e N vêm das ocorrências. Uma ocorrência de meio período abonada por atestado **não soma em L** (D14). Duas ocorrências de meio período no mesmo dia somam 1 dia (R10).
- O conta **só as coberturas efetivas**. Pela D5, dispensa **não** soma em O.

**Regras de qualidade embutidas, que corrigem os erros encontrados em agosto:**
- O sistema calcula todas as linhas com a mesma fórmula. Em agosto, Y155 e Y176 usavam a remuneração cheia, e T121 dava VA igual a zero.
- Matrícula, nome e cargo são normalizados: sem espaços extras e com tipo único.

---

## 8. Saídas

1. **Tela de pendências** por competência, com filtro por regra, colaborador e status.
2. **Minuta do ofício de saneamento** (docx), na estrutura do Ofício 33:
   1. Desvio de função ou requisito na cobertura;
   2. Complementação de documentação comprobatória;
   3. Ausência de cobertura;
   4. Saldo de horas e intervalo.

   O formato de lista por colaborador segue a "Relação SOLLO" de setembro.
3. **Planilha de medição calculada** (xlsx) **no layout atual**, colunas A–AD, para manter a compatibilidade com o processo SEI.
4. **IMR preenchido** (xlsx ou PDF), no layout do Anexo IV.
5. **Resumo de fechamento:** valor cheio, total faturável, glosa, IMR e desconto. É o valor para a autorização da NF.

---

## 9. Cadastros

- **Cargos e valores vigentes**, com início e fim de vigência por causa da repactuação (D6, D15). Valores vigentes a partir da competência 08/2026:

| Cargo | Valor do posto (R$) | Remuneração (R$) | VA/dia (R$) | Fonte |
|---|---|---|---|---|
| Assistente Administrativo I | 7.147,92 | 3.320,02 | 46,38 | Print da planilha |
| Assistente Administrativo II | 11.274,72 | 5.602,24 | 46,38 | Print da planilha |
| Assistente Técnico Especializado | 16.056,97 | 8.224,95 | 46,38 | Print da planilha |
| Técnico em Secretariado | 7.167,08 | 3.280,70 | **47,00** | Print da planilha |
| Secretário Executivo I | 12.638,04 | 6.256,66 | **47,00** | Planilha de agosto (FINAL) |
| Secretário Executivo II – Bilíngue | 14.176,89 | 7.088,07 | **47,00** | Planilha de agosto (FINAL) |
| Recepcionista | 6.282,49 | 2.749,17 | 46,38 | Planilha de agosto (FINAL) |
| Encarregado Geral | 9.116,60 | 4.418,68 | 46,38 | Planilha de agosto (FINAL) |

O VA/dia depende do cargo (D17). Na planilha de agosto, a linha 216 tem VA de R$ 47,00 num cargo que não é de secretariado. Na importação do histórico, divergências desse tipo serão apontadas como aviso.

- **Aliases de cargo** (nomes que aparecem nas fontes), confirmados pelos dados de agosto:

| Alias | Cargo canônico | Evidência |
|---|---|---|
| ASSISTENTE ADMINISTRATIVO I / II | Assistente Administrativo I / II | Planilha |
| ASS. ADMINISTRATIVO | Assistente Administrativo I | Ponto. É o único cargo divergente entre ponto e planilha, e a planilha diz "ASSISTENTE ADMINISTRATIVO I" |
| ASSISTENTE TECNICO ESPECIALIZADO | Assistente Técnico Especializado | Planilha |
| TEC SECRETARIADO | Técnico em Secretariado | Planilha |
| SECRETARIA EXECUTIVA | Secretário Executivo I | Planilha. São 38 linhas, que batem com os 38 postos de Secretário Executivo I do contrato |
| SECRETARIA EXECUTIVA BILINGUE | Secretário Executivo II – Bilíngue | Planilha |
| RECEPCIONISTA | Recepcionista | Planilha |
| ENCARREGADA GERAL / ENCARREGADO GERAL | Encarregado Geral | Planilha |

- **Requisitos por cargo (Anexo I do TR).** Todos os cargos têm 40h semanais. A regra R07 usa esse cadastro:

| Cargo | Escolaridade | Registro / idioma | Experiência total | Experiência na Adm. Pública | Cursos exigidos |
|---|---|---|---|---|---|
| Assistente Administrativo I | Médio | — | 12 meses | — | Dir. Administrativo ou Gestão Pública ≥16h; informática intermediária; Office básico; português |
| Assistente Administrativo II | Superior (preferência: Administração, Gestão Pública, Direito) | — | 24 meses | 6 meses | Dir. Administrativo ≥40h; novas tecnologias (IA, BI etc.) ≥20h; Office intermediário; português |
| Assistente Técnico Especializado | **Pós-graduação** em área correlata | — | 60 meses | 6 meses | Dir. Administrativo ≥40h; área de domínio ≥120h (pode somar cursos); novas tecnologias ≥60h; Office intermediário; português |
| Técnico em Secretariado | Técnico em Secretariado (com ensino médio) | **Registro no MTE** | 12 meses | — | Dir. Administrativo ≥16h; Office básico; português |
| Secretário Executivo I | Superior em Secretariado Executivo (ou Bilíngue) | — | 12 meses | 6 meses | Dir. Administrativo ≥40h; Office intermediário; português |
| Secretário Executivo II – Bilíngue | Superior em Secretariado (Lei 7.377/85) ou equivalente (Lei 9.261/96) | **Idioma avançado** | 12 meses | 6 meses | Igual ao Secretário Executivo I |
| Recepcionista | Médio | — | 6 meses | — | Curso de recepção ou atendimento; Office básico |
| Encarregado Geral | Superior (qualquer área) | — | 12 meses | 6 meses | Gestão de pessoas ≥20h; direito trabalhista ≥20h; Office intermediário |

Fonte: Anexo I do TR, págs. 2 a 17. No MVP, a R07 compara **escolaridade, registro e idioma** de forma automática. Experiência e cursos são cadastrados e exibidos ao fiscal, mas não geram pendência automática, porque dependem de análise documental.

- **Vigência do contrato:** 12 meses a partir da assinatura, prorrogável por até 10 anos (Contrato, cláusula 2.1). A última assinatura é de 31/12/2025, então a vigência vai de **31/12/2025 a 30/12/2026**. *Inferido da data da assinatura; confirmar se houve termo aditivo.*
- **Colaboradores:** CPF, nome, matrícula (com histórico de matrículas alternativas), cargo, admissão, demissão e **qualificações comprovadas** (escolaridade, registro e documentos).

---

## 10. Modelo de dados (entidades)

| Entidade | Campos principais |
|---|---|
| Contrato | número, contratada, vigência, parâmetros das regras |
| Cargo | nome canônico, nomes alternativos (ex.: "ASS. ADMINISTRATIVO"), requisitos |
| ValorCargo | cargo, valor do posto, remuneração, VA/dia, vigência início/fim |
| Colaborador | CPF, nome, nome normalizado, nomes alternativos, matrículas, admissão (pode ficar vazia se o cartão não a trouxer legível; nunca se inventa data), demissão, qualificações. Criado e atualizado (nome, cargo, matrícula) pelo cartão de ponto a cada processamento; a demissão da planilha **não** altera o cadastro. Nada é apagado: quem sai continua no cadastro |
| Competencia | contrato, mês, dias do mês, status, datas de cada transição, nº do ofício, nº da NF |
| ArquivoImportado | competência, tipo (planilha/ponto/anexo), nome, SHA-256, tamanho, enviado por, data |
| LinhaMedicao | competência, colaborador, cargo, K, L, M, N, O, P, VA, Y…AD (calculados) |
| Ocorrencia | competência, colaborador, data início/fim, tipo, fração, tratamento, substituto, anexo, **origem** (planilha / ponto / fiscalização / Sollo) e **autor**. A origem e o autor permitem trocar quem registra em cada fase sem mudar o modelo (seção 1.1) |
| LancamentoPlanilha | competência, linha do Excel, nome como veio, colaborador vinculado (e status do vínculo), valores **como vieram** na planilha da Sollo (L, M, N, O, cadastro, colunas calculadas por ela) e o texto da observação. Serve à R09 e à R19 (D18). Vínculo descrito no `docs/02`, seção 3.5-A |
| PaginaAnexa | competência, arquivo (PDF único), página inicial e final, colaborador sugerido e **origem da sugestão** (CPF, nome ou posição), colaborador confirmado, tipo de anexo, status (Sugerido, SemSugestao, Confirmado, Descartado). A confirmação fica guardada pela chave SHA-256 do PDF + página (Q9, D25). Se o agrupamento mudar num reprocessamento, o item é partido para que cada item só tenha páginas com a mesma decisão |
| Processamento | competência, arquivos usados (planilha e PDF), quem executou, quando, duração, sucesso, erros, avisos e contagens. **Todas** as execuções ficam guardadas (histórico); o `ultimoProcessamento` do detalhe da competência é a mais recente. Um processamento com erro bloqueante grava só este registro e **não altera** os dados do anterior |
| CartaoPonto | competência, colaborador, layout, lotação, assinado (sim/não), rodapé (saldos, faltas I/J) |
| DiaPonto | cartão, data, posto do dia, carga, batidas (1–4, flag de ajuste), saldos, observação bruta, tipo interpretado, cobertura (Cob./Sub. + nome) |
| Cobertura | data, titular, substituto, motivo, posto, origem, status da conciliação entre as duas pontas |
| Pendencia | competência, regra, colaborador, datas, texto, status, pontos IMR, glosa sugerida, ciente do fiscal (D13) |
| AjusteManual | competência, entidade e campo (linha da medição ou pendência), valor calculado, valor ajustado, justificativa (obrigatória), autor, data |
| PendenciaInteracao | pendência, autor, perfil, texto, anexos, data. É a "conversa" de cada item |
| ItemIMR | competência, indicador, ocorrências, pontos (automático ou manual) |
| LogAcesso | usuário, data e hora, ação, entidade, id, finalidade. **Exigido pelo Contrato, cláusula 11.10** |

O schema fica no **repositório do backend**, via EF Core migrations. Não há sessão separada de banco.

---

## 11. Arquitetura

| Camada | Tecnologia | Hospedagem |
|---|---|---|
| Front | React + TypeScript (Vite), React Router, TanStack Query | Vercel |
| API | .NET 10 (LTS) Web API, EF Core (Npgsql), PdfPig, ClosedXML (xlsx), DocX ou OpenXML SDK (ofício) | Railway (Docker) |
| Banco | PostgreSQL | Supabase |
| Arquivos | Bucket privado | Supabase Storage |

Princípios:
- **Portabilidade (D23):** a API roda em contêiner, o banco é PostgreSQL padrão e o armazenamento de arquivos fica atrás de uma interface. Assim, trocar a hospedagem externa por um banco ou VM da TI é mudança de configuração, não de código.
- As regras rodam **no backend**. O front só exibe o resultado.
- Uma importação é **idempotente**: reenviar o mesmo arquivo (mesmo hash) não duplica dados.
- Cada regra é uma classe testável. Há testes unitários com os casos reais de agosto, anonimizados: os itens do Ofício 33 servem de "gabarito".
- Todo acesso a dados pessoais gera um `LogAcesso`.

---

## 12. Fora do MVP

- Validação criptográfica da assinatura ICP-Brasil do PDF (no MVP: hash e verificação textual).
- Integração direta com o SEI (no MVP: o sistema gera os arquivos e alguém anexa à mão).
- ~~Conferência documental de FGTS, INSS, folha e certidões.~~ **Entrou no escopo (D28).**
- Montagem do processo de pagamento (TRP, TRD, Atesto, Checklist). Depende da árvore do processo 80000.010859/2026-11.
- Interface para vários contratos (o modelo já suporta).
- Importação da base histórica de janeiro a setembro.
- Login gov.br ou AD.
- **Hospedagem de produção com dados reais.** A TI permite hospedagem externa para o protótipo (D23). Usar **dados reais** nela ainda precisa ser confirmado, por causa da LGPD e da cláusula 11.10 (Q10). O protótipo usa **só dados anonimizados** (D8).
- **Fases 2, 3 e 4** (seção 1.1): perfil Sollo ativo, anexo pela preposta, grade de ocorrências e integração com o Tirvu. O modelo de dados já as comporta.

---

## 13. A confirmar com o gestor ou a fiscalização

| # | Questão | Situação |
|---|---|---|
| Q1 | IMR, faixa de 66 a 74 pontos | ✅ Resolvida: 8% (D11) |
| Q2 | Valores e remuneração repactuados | ✅ Resolvida: valores da seção 9 (D15). Não há data de vigência formal |
| Q3 | Meio período gera glosa? | ✅ Resolvida: não gera glosa nem exige cobertura (D14) |
| Q4 | Provisões: 33,03% × 32,82% | ✅ Aceito: itens da planilha, com percentuais parametrizáveis (D16) |
| Q5 | Tolerância de saldo de horas | ✅ Resolvida: nenhuma (D12) |
| Q6 | VA/dia por cargo | ✅ Resolvida: R$ 47,00 para o secretariado e R$ 46,38 para os demais (D17) |
| Q7 | Evidência de dispensa | ✅ Resolvida: e-mail da chefia, mais ciente do fiscal (D13) |
| Q8 | Efeito da cobertura recusada na glosa | ✅ Resolvida: nenhum (D22) |
| Q9 | Na Fase 1, os atestados vêm no mesmo PDF do ponto ou em arquivos separados? | ✅ Resolvida: a Sollo manda **tudo num PDF só**, junto com o ponto, **protocolado no SEI ou por e-mail**. O importador separa as páginas de cartão das páginas de documento e **sugere** o dono **pelo CPF ou pelo nome no texto da página**. A hipótese inicial (sugerir pela posição) foi descartada em 03/12: em agosto, os documentos vêm todos depois dos cartões |
| Q10 | A hospedagem externa pode receber **dados reais**? | ✅ Resolvida: pode (D23) |
| Q13 | Dois meios períodos no mesmo dia contam como falta de dia inteiro? | ✅ Resolvida: sim (R10) |
| Q14 | A Sollo vê glosa e medição **também antes do fechamento**? | ✅ Resolvida: sim (D24) |
| Q15 | Na R12 (intervalo), a advertência a partir da 3ª ocorrência conta por colaborador **no mês** ou **acumulado**? E qual é o efeito da advertência (registro, ofício, IMR)? | ✅ Resolvida (Mayra, 07/12): **3 faltas de intervalo no mesmo mês = advertência**. A contagem recomeça a cada mês. Interpretação da coordenação: a pendência é marcada como "advertência" e entra no ofício; **não gera pontos no IMR** (não há indicador de intervalo no modelo, D29). A aplicação da advertência é um ato da fiscalização, fora do sistema |
| Q16 | Qual critério o sistema usa para apontar **possível desvio de função** (R20)? | ⏳ Definir com a fiscalização antes da etapa 3 |
| Q17 | **Pontos do IMR** | ✅ Resolvida (D29): vale o modelo oficial do IMR (pesos 2, 5 e 12 por indicador; seção 6). O "6 pontos" era leitura errada nossa. Dispensa **não** gera pontos (Mayra, 07/12) |
| Q18-bis | **Base do desconto do IMR:** o percentual incide sobre a fatura **depois** da glosa? A "fatura" é só o total dos postos ou postos + VA? | ⏳ Com a autora do Conferidor. Padrão provisório (parâmetro): depois da glosa, sobre postos + VA |
| Q28 | **Férias dos cargos isentos (R17) sem cobertura geram glosa?** O TR 5.1.21.1 dispensa a substituição; o Conferidor glosa esses dias | ⏳ Com a autora do Conferidor e a Mayra. Padrão provisório (parâmetro `feriasIsentasGeramGlosa`): **não** glosa, seguindo a R17 |
| Q29 | **Repactuação que começa no meio do mês:** o novo valor do cargo vale a partir do dia exato (proporcional) ou só da competência seguinte? | ✅ Mayra, 08/12: **a partir do dia**. Cálculo proporcional por dias corridos (seção 7) |
| Q33 | **Abono de horas num dia trabalhado** (com batidas) precisa do e-mail da chefia? Em novembro, 218 R02, mas só 6 dias de abono eram ausência de fato | ⏳ Com a Mayra e a autora do Conferidor. Provisório (09/12): **não**. A R02 vale só para dia de ausência |
| Q34 | **O intervalo de almoço é pré-assinalado no cartão** (CLT, art. 74, §2º)? Com a R12 nova (trecho acima de 6 h), novembro passou de 151 para 851 dias e 552 advertências | ⏳ Com a Mayra e a autora do Conferidor. Se for pré-assinalado, dia com 2 batidas não é falta de intervalo. O Ofício 33 (item 4) apontou "ausência de intervalo", o que sugere que **não** é. **Divisão de novembro (09/12):** só 16 dos 851 dias têm 2 batidas; os outros 835 têm o intervalo batido, mas um trecho acima de 6 h. Excesso: até 15 min, 286; de 16 a 30, 189; de 31 a 60, 183; mais de 60, 193. A pré-assinalação, portanto, quase não muda nada; **o que pesa é a tolerância**. Provisório: parâmetro `toleranciaJornadaContinuaMinutos` = **10 min** (analogia com a CLT, art. 58, §1º), a confirmar com a Mayra e a autora do Conferidor |
| Q32 | **Jornada que atravessa a meia-noite** (por exemplo, 22:00 → 06:00): hoje aparece como "batida fora de ordem" (R30) e nunca como R12 | ⏳ Registrado em 09/12. O contrato não tem jornada noturna conhecida. Se aparecer num mês real, ganha regra própria |
| Q31 | **Novembro chegou em vários arquivos:** mais de um PDF de ponto (efetivo e coberturas) e documentos avulsos por tipo. O sistema hoje espera um PDF único de ponto (com as páginas anexas) e a planilha | ⏳ Provisório (08/12, piloto): **juntar num PDF só** o ponto do efetivo, o das coberturas e os atestados e declarações, e enviar como hoje. Folha, guias e demais documentos do pacote ficam de fora até a etapa 3b (D28). Depois do piloto: aceitar vários PDFs de ponto por competência e o envio por tipo |
| Q30 | **Saldo de horas (R11) e o IMR:** em agosto, 226 de 229 colaboradores têm saldo do mês diferente de zero (140 acima de 1h). Se cada um valer 5 pontos de GestaoJornada, todo mês cai na faixa de 15% com alerta de rescisão, e o IMR real de outubro teve só 15 pontos. A pontuação deve ter limite (tolerância, só acima de X horas) ou só valer quando a fiscalização mantiver a pendência? | ✅ Mayra, 08/12: **só conta quando a pendência é mantida depois da resposta da Sollo.** A R11 continua gerando pendência sem tolerância (D12); a prévia do IMR mostra os pontos ainda não decididos à parte, como "possíveis" |
| Q18 | Aviso de cobertura com chegada do substituto **mais de 1h** após o início da jornada (R18) | ✅ Resolvida (Mayra, 07/12): não acontece nada. R18 removida |
| Q19 | Férias de Assistente Administrativo I e II e de Assistente Técnico Especializado **não exigem cobertura** (R17) | ✅ Resolvida (Mayra, 07/12): TR 46/2025, item 5.1.21.1. Não é descumprimento e **não gera pontos no IMR** |
| Q20 | **Fórmula do valor do posto e da glosa** (C01, C02) | ✅ Confirmada: o Conferidor (D27) usa a mesma fórmula (`docs/03`, seção 4.1) |
| Q27 | **Divergências com o Conferidor** (`docs/03`, seção 4.2): dias de VA descontando ausências; meio período sem nenhuma batida conta como ausência?; licença de 10+ dias isenta folha e VA | ⏳ Com a autora do Conferidor, antes da etapa 3 |
| Q22 | **Cartões sem assinatura em agosto:** uma primeira leitura achou 5 (contando o rodapé `ICP-BRASIL`), mas o carimbo de assinatura (texto girado na margem direita, com `ASSINADO DIGITALMENTE` e `CPF`) falta em **6** cartões (págs. 1-3, 18, 42 e 119), o que **bate com o ofício**. O teste local confere 6. Cinco deles têm o rodapé com letras dobradas (gerados de outro jeito); a pág. 1 tem rodapé normal, mas sem carimbo | ✅ Fechada: 6 |
| Q23 | **Valor do VT na planilha:** a coluna `VALOR DO VT GO` (V) vem vazia. A coluna `OPTANTE DE VT` (Q) tem só dois formatos: 240 × "NÃO OPTANTE" e 23 × um número no formato "99,99" (o **valor do VT**, escrito na própria coluna). **Decidido para a importação (03/12):** número pt-BR = optante, com o valor; "NÃO OPTANTE" = não optante; outra coisa = aviso `PLAN_VALOR_INVALIDO`. **Falta saber** se o valor é por dia ou por mês: vem da fórmula da coluna P (TOTAL DO POSTO) | ✅ Importação · ⏳ Etapa 3 (cálculo) |
| Q24 | **Dois atestados de comparecimento (meio período) em turnos diferentes no mesmo dia** somam dia inteiro e passam a exigir cobertura? (D4, D14 só tratam meio período isolado.) Liga-se à regra 6 do texto enviado à chefia | ⏳ Mayra |
| Q25 | **Negação da cobertura pela chefia** (coordenador ou chefe de setor nega a cobertura num e-mail): é "dispensa" (D5, gera glosa) ou é a "cobertura recusada" do D22 (sem efeito na glosa)? Quem recusa é o substituto ou a chefia? | ⏳ Mayra |
| Q26 | **Declarações de comparecimento** não são ligadas ao colaborador (ficam sem sugestão), embora o nome esteja legível. Pode ser texto em imagem ou o nome em outra forma. Pedir páginas de exemplo (só os números) | ⏳ Usuário passa as páginas ao backend |
| Q21 | Sem comentário da Mayra (tratados como aceitos até ela dizer o contrário): valores repactuados de agosto (D15); indicadores de IMR automáticos × manuais; ajuste manual com justificativa (6.1); registro de todo acesso (LGPD) | ⏳ Silêncio ≠ confirmação: perguntar de novo, de forma rápida |
| Q11 | A Sollo aceita a grade da Fase 3 no lugar da planilha? | ⏳ Só na Fase 3 |
| Q12 | O Tirvu oferece API e a Sollo autoriza o acesso? | ⏳ Só na Fase 4 |

---

## 14. Próximos passos

1. Validar este documento e responder a seção 13.
2. Escrever o contrato da API (endpoints e DTOs) e a lista de telas com wireframe textual.
3. Gerar o **prompt inicial da sessão backend** (estrutura da solução, entidades, importador do PDF de ponto, regras R01–R18 com testes).
4. Gerar o **prompt inicial da sessão frontend** (telas, consumo da API, perfis).
5. Gerar o **dataset anonimizado** de agosto/2026, a partir dos arquivos originais e só localmente. Os originais nunca vão para o repositório.
6. ✅ **(feito no `docs/02` v0.7)** Ajustar o `docs/02` às fases e à D18: o upload da planilha atual, a tela T03 usada pela fiscalização na Fase 1, os vínculos da planilha e das páginas anexas, e a R19.
