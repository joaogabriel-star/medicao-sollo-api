# Medição Sollo: o Conferidor de Faturamento como referência

**Versão:** 0.1 · **Data:** 07/12/2026
**Fonte:** `Conferidor_Faturamento.html` (versão "(4)"), ferramenta feita por uma integrante da equipe da COSEG, que liberou o código para o projeto e participa dele (D27). O arquivo **não contém dados pessoais**: só código, bibliotecas e parâmetros padrão.
**Para que serve este documento:** é a especificação de partida da **etapa 3** (regras e cálculos) e da **ampliação de escopo** (D28). O backend traduz para C# o que está aqui; as divergências com o `docs/01` são resolvidas com a autora antes de codar.

---

## 1. O que o Conferidor é

Uma página HTML única que roda no navegador, **sem servidor**. A fiscalização solta os arquivos do mês (PDFs, planilhas ou o .zip da empresa) e a ferramenta:

1. **reconhece cada documento pelo conteúdo** (não pelo nome do arquivo);
2. usa a **planilha de medição como base** e cruza cada linha com ponto, folha, pagamentos, VA/VT, FGTS, INSS, atestados e admissões/demissões;
3. mostra **só erros** (tem certeza e já sugere a correção) e **dúvidas** (precisa de decisão). O que está consistente fica de fora;
4. em cada item, a fiscalização escolhe **corrigir na medição**, **pedir à empresa (ofício)** ou **está correto – desconsiderar**, sempre com um motivo (há frases prontas);
5. no **Fechamento**, gera a **planilha de medição corrigida** (.xlsx), o **relatório de conferência** (.docx) e o **texto do ofício** editável, com "Copiar para o SEI".

**Limites (por que é Fase 1 imediata, e não o sistema final):** tudo fica no navegador de uma máquina (IndexedDB). Não há histórico compartilhado, vários fiscais na mesma competência, auditoria de acesso (cláusula 11.10), nem participação da Sollo (Fases 2 e 3). Dá para salvar e abrir a conferência em .json, e esse arquivo **tem dados pessoais**: tratar como os arquivos originais.

## 2. Documentos que ele reconhece

| Tipo | Uso na conferência | No nosso sistema hoje |
|---|---|---|
| Medição (base) | Base de tudo | ✅ planilha atual (D18) |
| Cartões-ponto | Dias, ausências, coberturas | ✅ PDF único |
| Atestados/declarações | Comprovação de ausências | ✅ páginas anexas |
| E-mails | Dispensa, autorização, abono | ⚠️ "Outros documentos", sem leitura |
| Relação nominal VA/VT | CPF de quem não tem cartão; optantes | ❌ novo (D28) |
| Folha de pagamento | Presença na folha, salário-base, líquido, demissão | ❌ novo (D28) |
| Comprovante de salários | Valor depositado × líquido | ❌ novo (D28) |
| Comprovante de VA | Crédito × faturado | ❌ novo (D28) |
| Comprovante de VT | Crédito para optantes | ❌ novo (D28) |
| FGTS – relação de trabalhadores e guia | Recolhimento da competência anterior | ❌ novo (D28) |
| INSS/DCTFWeb | Checklist | ❌ novo (D28) |
| Documentação de admissão | Admitidos no mês | ❌ novo (D28) |
| NF, certidões (RFB/PGFN, CRF, CNDT, GDF) | Checklist, por palavras-chave | ❌ novo (D28) |

## 3. Verificações e correspondência com as nossas regras

"Erro" e "Dúvida" são os nomes do Conferidor. Na nossa linguagem, os dois viram **pendência** (P) ou **aviso** (A) do `docs/01`, seção 6. As regras **R21 em diante são propostas** e só ganham número definitivo no `docs/01` quando a etapa 3 for detalhada.

| # | Verificação do Conferidor | Tipo | Regra nossa |
|---|---|---|---|
| 1 | Cartão-ponto não apresentado | Erro | R14 |
| 2 | **Dias faturados sem respaldo no ponto** (conta da medição × conta do ponto, com proposta de correção: primeiro retira a cobertura não comprovada, depois aumenta a falta) | Erro | R01 + R09 + C01. **É o coração da conferência** |
| 3 | Cartão de quem cobriu não apresentado / cobertura sem marcação de quem cobriu | Dúvida | R05 / R06 |
| 4 | **Cobertura em dobro** (quem cobre estava no próprio posto no mesmo dia) | Erro | **R21 (nova)** |
| 5 | Ocorrência do ponto sem significado claro | Dúvida | `PONTO_OCORRENCIA_DESCONHECIDA` vira pendência |
| 6 | Atestado/declaração não localizado (inclusive e-mail de dispensa citado na medição) | Dúvida | R08 e R02 |
| 7 | Cargo diferente no cartão-ponto | Dúvida | R16 |
| 8 | Data de admissão divergente (medição × ponto) | Dúvida | R16 |
| 9 | Valor do posto fora do contrato | Erro ou dúvida* | R19 (ampliada) |
| 10 | Remuneração diferente do cargo | Dúvida | R19 (ampliada) |
| 11 | Valor diário do VA diferente do cargo | Dúvida | R19 / C03 |
| 12 | **VA faturado a maior** (dias de VA além dos dias úteis no vínculo, menos falta, licença, férias e desligamento) | Erro | C03 + R19. Ver divergência 4.2 |
| 13 | Rescisão sem TRCT | Erro | R15 |
| 14 | Fora da folha de pagamento | Erro | **R22 (nova)** |
| 15 | Salário abaixo do piso do cargo / salário da folha diferente da medição | Erro / Dúvida | **R23 (nova)** |
| 16 | Demissão divergente (medição × folha) | Erro | R16 (ampliada com a folha) |
| 17 | Salário sem comprovante / valor pago diferente do líquido / pagamento não confirmado | Erro / Erro / Dúvida | **R24 (nova)** |
| 18 | VA sem comprovante de crédito / VA creditado menor que o faturado | Erro / Dúvida | **R25 (nova)** |
| 19 | Optante de VT sem crédito localizado | Dúvida | **R26 (nova)** |
| 20 | Admissão sem documentação | Erro | **R27 (nova)** |
| 21 | FGTS da competência anterior não localizado | Erro | **R28 (nova)** |
| 22 | Documento obrigatório ausente (checklist de 17 itens, seção 5) | Erro | **R29 (nova)** |

\* Erro quando o valor do cargo foi cadastrado a partir da CCT ou do contrato; dúvida enquanto foi só "extraído da medição" (a moda dos colegas do mesmo cargo).

**Regras nossas que o Conferidor não tem** (continuam na etapa 3): R04 (compensação sem e-mail), R07 (requisito do substituto), R10 (dois meios períodos), R11 (saldo de horas), R12 (intervalo), R13 (assinatura), R17 (férias isentas), R20 (desvio de função), o IMR (C06) e as seções do ofício.

## 4. O que confirma e o que diverge do `docs/01`

### 4.1 Confirma
- **Fórmula do total do posto (C01):** `(dias faturados − falta em dias + cobertura) × E/d − horas × E/(d × 8,8) − minutos × E/(d × 8,8 × 60) + VT`. É a mesma do `docs/01`. Q20 fechada.
- **Declaração/atestado de comparecimento = meio período** (D14).
- **Dispensa citada na medição exige o e-mail** (D5, R02).
- **Compensação de banco de horas:** dia pago, sem glosa.

### 4.2 Diverge ou acrescenta (resolver com a autora antes de codar)
1. **"COMPARECIMENTO DP":** no Conferidor é **meio período sem documento exigido**. Nós mapeamos provisoriamente para "Declaração de comparecimento" (que pede documento). **Seguir o Conferidor.**
2. **Dias de VA (C03):** o Conferidor considera devidos só os **dias úteis dentro do vínculo, menos** falta, licença, férias e desligamento (parâmetro `descontoVAFalta`). O `docs/01` só diz "VA/dia × dias de VA". Adotar a regra do Conferidor, confirmando com a autora.
3. **Meio período sem batida:** o Conferidor trata ocorrência "parcial" **sem nenhuma batida no dia** como ausência (entra na conta de dias sem respaldo). Confirmar se isso é compatível com D14.
4. **Licença no mês:** com 10 ou mais dias de licença, a ausência na folha e a falta de crédito de VA não são cobradas. Regra nova; confirmar.
5. **Ligação planilha → ponto:** o Conferidor liga **pela matrícula** e, se falhar, pelo nome (semelhança ≥ 0,9). Nós ligamos pelo nome e sugerimos pela matrícula. Os dois funcionam; manter o nosso, que guarda a confirmação.

## 5. Parâmetros que ele mantém (viram cadastros)

- **Por cargo:** valor do posto (contrato), salário-base e VA/dia (CCT), CCT/sindicato, vigência e **fonte** (CCT ou "extraído da medição"). Equivale à nossa seção 9, com o campo **fonte** a mais.
- **Tabela de códigos do ponto** (código → categoria → documento exigido). Categorias: folga, feriado, desligamento, trabalhado, ausência, parcial, falta, compensação, licença, férias, desconhecido. Inclui um reconhecimento por palavras-chave para códigos novos (doação de sangue, TSE, júri, curso, home office, luto, gala…).
- **Checklist do mês (17 itens):** NF; comprovante de VA; comprovante de VT; folha; comprovante de salários; relação e guia do FGTS (competência anterior); INSS/DCTFWeb (competência anterior); cartões-ponto; atestados; e-mails; planilha de medição; relação nominal VA/VT; certidões da RFB/PGFN, CRF, CNDT e GDF. Cada item é "obrigatório" ou não, e é reconhecido pelo tipo ou por palavras-chave.
- **Regras liga/desliga:** desconto de VA por falta, exigir TRCT, exigir documentação de admissão, tolerância de R$ 0,05.
- **Contrato e ofício:** número, empresa, CNPJ, órgão, prazo de resposta, quem assina e a função.

## 6. Técnicas que vamos reaproveitar

| Técnica | Onde ajuda |
|---|---|
| **Busca de nome na página** tolerante: palavra igual; uma letra errada em palavras de 5+ letras; nome com espaços colados; aceita a página quando o 1º nome bate e ≥ 60% das palavras batem | **Q26** (declarações sem dono) e os 107 atestados sem sugestão |
| **Data na página:** procura a data da ausência escrita na página (corrigindo O→0 e l/I→1) e prefere a página com a data certa | Desempate entre páginas do mesmo dono |
| **Ordem alfabética:** se as páginas de documentos estão em ordem alfabética de dono, sugere para a pessoa as páginas sem dono que ficam entre os vizinhos dela | Atestados escaneados (sem texto) |
| **Semelhança de nome** com prefixo: nome truncado com 10+ letras que começa igual vale 0,95 | Vínculo da planilha |
| **Feriado automático:** dia útil em que metade ou mais dos cartões marca feriado vira feriado | Dias úteis do VA e da glosa |
| **Classificação do documento pelo conteúdo** | Upload único do pacote (D28) |

## 7. Ideias de tela

- Mostrar **só erros e dúvidas**; o que está certo fica de fora, com um contador de "consistentes".
- Para cada item: texto explicando a conta, **os documentos para conferir** (abre o PDF na página, com miniaturas), as **3 ações** com motivo e frases prontas, e o campo de correção proposta.
- No visualizador: "✔ Achei o documento nesta página" e "✖ Não está no pacote".
- Fechamento: valores antes e depois, correções lançadas (empresa → fiscalização) e o ofício editável.

## 8. Pedidos da autora do Conferidor (08/12) e onde cada um entra

| # | Pedido | Onde já está / onde entra |
|---|---|---|
| 1 | Jornada: **mais de 6 h seguidas sem intervalo**, com nome, data e horários; inconsistências de batidas | **R12 ampliada** (hoje só "carga 08:00 com 2 batidas"): qualquer trecho contínuo > 6 h entre batidas. Aviso novo para batidas inconsistentes (número ímpar, saída antes da entrada, sobreposição) |
| 2 | Dispensas: varrer e-mails e documentos, conferir formalização, cruzar com a planilha | R02 e R03 existem; **ler os e-mails** é novo (hoje "Outros documentos" sem leitura). Etapa 3b |
| 3 | Ausências sem cobertura preenchida; cruzar ponto, atestados e planilha; dias contados certo | R01, R05, R09 (já existem) |
| 4 | Glosa: ausência sem cobertura tem de gerar glosa; cobertura zerada e ausência registrada | C01, C02, R09 e R19 (já existem). Falta **mostrar por dia** se gera glosa (seção 9, item 4) |
| 5 | Escolaridade do substituto e **documento que a comprove** | R07 existe; o comprovante (cadastro + anexo de escolaridade) é novo |
| 6 | INSS e FGTS | D28, etapa 3b (R28) |
| 7 | Análise documental: validade, vencimento, competência, coerência | D28, etapa 3b (R29 e checklist) |
| 8 | Apontamentos por colaborador, data e tipo, com evidência | Pendência (já existe). Falta a **evidência** apontar a página do PDF |
| 9 | Registro mensal de ocorrências (responsável, providência, status, histórico, reincidência, relatório) | Pendência + T07 (etapa 4). Novos: **responsável**, **providência**, **reincidência entre meses** e relatório consolidado (etapa 5) |
| 10 | Relatório final da conferência | Etapa 5 (ofício e relatório) |
| — | **Diretriz:** diferenciar irregularidade comprovada, indício e caso que depende de esclarecimento; nada é glosado sem a fiscalização | Já é o princípio do `docs/01` 6.1 (o sistema sugere, a fiscalização decide). Novo: classificar cada pendência por **natureza** |

## 9. Ideias do piloto de novembro (08/12)

1. **Visualizador do PDF maior:** ao clicar em "Ver no PDF", abrir numa janela grande (quase a tela toda), com página anterior e próxima e as ações (confirmar, trocar, descartar) dentro dela. Hoje ele aparece ao lado e some ao rolar a lista.
2. **Atestados com contexto:** em cada colaborador, a descrição do problema e o **mês em quadradinhos coloridos** (dias com atestado no ponto, já comprovados, sem documento), e o **cartão de ponto ao lado do atestado**.
3. **Colaborador sem cartão de ponto** (por exemplo, demitido no início do mês): poder **cadastrar a partir da linha da planilha**, para todos os nomes existirem no sistema e a linha entrar no cálculo.
4. **Coberturas e glosa por dia:** para cada ausência, mostrar quem cobriu, se a cobertura está comprovada no ponto de quem cobriu, se houve dispensa, e o **resultado: gera glosa ou não** (e quanto).
5. **Visual da tela de envio** no estilo da referência: passos no topo, dicas ao lado de cada área, tabela "Arquivos enviados" com status. Os passos continuam os do nosso fluxo.
