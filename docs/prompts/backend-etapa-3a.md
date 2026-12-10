# Prompt: sessão BACKEND, etapa 3a (núcleo da conferência: ocorrências, coberturas, cálculos, regras e IMR)

> Cole todo o texto abaixo da linha numa sessão **nova** do Claude Code aberta em `C:\dev\medicao-sollo-api`.
>
> **Modelo: Opus 5.5. Esforço: alto.**
> **Por quê:** é a etapa que decide dinheiro (glosa e IMR). Um erro de regra aqui vira glosa errada no ofício. Nos passos mecânicos (endpoints de leitura, DTOs, migrations) você pode trocar para o Sonnet 5.5, esforço médio, e voltar ao Opus nos passos 2 a 6.
>
> **Antes de colar:**
> 1. Rode o `sincronizar-docs.ps1`.
> 2. Confira que `referencias/Conferidor_Faturamento.html` está no repositório (commit `2f85256`).
> 3. Tenha o `TESTS_DB` (Neon, senha nova) definido na janela.
>
> **Sessão longa:** são 9 passos. Ao terminar o passo 5, peça à sessão um **texto de continuação** e abra uma sessão nova com ele para os passos 6 a 9.

---

Este projeto é o sistema **Medição Sollo**. A etapa 2 está fechada (leitor do PDF, planilha, vínculos, `processar` passos 1 a 3, `enviar`). Agora vamos fazer a **etapa 3a: o núcleo da conferência**, que transforma os dados lidos em **ocorrências, coberturas, linhas da medição, pendências e IMR**.

Leia, antes de qualquer coisa:
- `docs/00-contexto-projeto.md` (seção 6, estado atual);
- `docs/01-escopo-mvp.md`: D3 a D5, D10 a D17, D22, **D25, D27, D28 e D29**; seções **5.2, 6 (regras e IMR), 6.1, 7 (cálculos)**; Q15, Q24, Q25 e **Q27**;
- `docs/02-api-e-telas.md`: seções 2 (enums), **3.6 (passos 4 a 8), 3.7, 3.8, 3.10**, 5 e 7;
- **`docs/03-conferidor-referencia.md` inteiro.** O Conferidor de Faturamento foi feito por uma colega da COSEG que participa do projeto. O código dele está em `referencias/Conferidor_Faturamento.html` (a lógica fica na função `confere`, a partir da linha ~554, e nas tabelas `CODIGOS_PADRAO` e `HEUR`). **Ele é a especificação de partida desta etapa.** Onde o `docs/01` e o Conferidor divergirem, vale o `docs/01`, e você me aponta a divergência.

Os arquivos em `docs/` são **somente leitura**: se o contrato precisar mudar, pare e me diga o que e por quê.

Estou aprendendo: trabalhe em passos pequenos, explique brevemente cada decisão e faça **um commit por tema** (Conventional Commits). **Pare ao fim de cada passo** e me mostre o resultado.

## Como trabalhamos (regras desta máquina)

- **Sem terminal?** Me diga cada comando; eu rodo e colo a saída. PowerShell 5: sem `&&`.
- **Senhas:** nunca me peça. Use `[SENHA]`.
- `dotnet build` e `dotnet test` (com `TESTS_DB`) antes de cada commit. O esperado é 0 falhas e 0 ignorados, fora os testes de dados locais quando a pasta não existir.
- **Dinheiro sempre `decimal`.** Arredondamento: me proponha a regra (onde arredondar e com quantas casas) antes do passo 4, comparando com o que a planilha da Sollo faz.
- **Dados pessoais:** as regras da etapa 2 continuam. Arquivos reais só em `dados-locais/`; testes com eles afirmam **só contagens**; mensagens e logs citam página, linha e data, nunca nome, CPF ou texto livre do PDF.

## Fora do escopo desta etapa

- **Etapa 3b (D28):** folha, pagamentos, VA/VT, FGTS, INSS, admissão e checklist (R22 a R29). Não implemente.
- **Etapa 4:** interações, decisões, ciente, reabrir, ajustes manuais e as transições depois de `EmConferencia`. Nesta etapa as pendências são **geradas e lidas**, não respondidas.
- **Etapa 5:** saídas (ofício, xlsx, IMR em arquivo).
- **R18:** removida (a Mayra disse que chegar 1h depois não gera efeito).
- **R20 (desvio de função):** o critério ainda não foi definido (Q16). Não implemente; deixe um ponto de extensão.

## Decisões em aberto: como tratar nesta etapa

Implemente cada uma como **parâmetro do contrato**, com o padrão abaixo, e registre no README. Assim, quando a resposta chegar, muda o parâmetro e não o código.

| Questão | Padrão nesta etapa |
|---|---|
| Q27.1: dias de VA devidos | Só dias úteis dentro do vínculo, menos falta, licença, férias e desligamento (como o Conferidor, `descontoVAFalta = true`) |
| Q27.2: meio período sem nenhuma batida no dia | Conta como **ausência** (como o Conferidor). Com batida, vale a D14 |
| Q27.3: licença de 10+ dias no mês | Só registra; não muda nada nesta etapa (o efeito é sobre folha e VA da 3b) |
| Q18-bis: IMR sobre a fatura | Desconto do IMR sobre o **total faturável depois da glosa** |
| Q24: dois meios períodos em turnos diferentes | Somam dia inteiro (R10, já confirmado) e então **exigem cobertura** como qualquer dia inteiro (R01) |
| Q25: negação de cobertura pela chefia | Não diferenciar ainda: e-mail de dispensa da chefia = dispensa (D5) |

## Passo 0. Diagnóstico e desenho (sem código)

1. `git status` e `git log --oneline -5`.
2. Leia o `confere` do Conferidor e me entregue uma **tabela de tradução**: para cada verificação do Conferidor que entra nesta etapa (`docs/03`, seção 3: itens 1 a 13 e 4), qual regra nossa ela vira, qual dado do nosso modelo ela usa e qual diferença você vê entre o código dela e o `docs/01`.
3. Proponha o **modelo de dados** das entidades novas ou alteradas: `Ocorrencia`, `Cobertura` (com status de conciliação), `LinhaMedicao`, `Pendencia` (com a identidade da seção 3.8), `ItemImr`. Diga o que é recalculado a cada processamento e o que precisa sobreviver a ele.
4. Proponha a **regra de arredondamento** (ver acima).
5. Liste qualquer ambiguidade que você encontrar.

**Espere minha aprovação** antes do passo 1.

## Passo 1. Entidades, migration e parâmetros

As entidades aprovadas, a migration, e os parâmetros novos do contrato (as decisões em aberto acima, `imrPontos` com os 12 indicadores da D29 e as faixas do C06). Testes de persistência. Commit.

## Passo 2. Ocorrências a partir do ponto (seção 3.6, passo 4)

1. Cada dia do cartão vira, quando cabe, uma `Ocorrencia`: tipo (`TipoOcorrencia`, incluindo `ComparecimentoDp`), fração (1 ou 0,5), horas e minutos, tratamento e documento exigido. Use a tabela de códigos do Conferidor (`CODIGOS_PADRAO` e `HEUR`) como base e me mostre a tabela final antes de commitar.
2. **Feriados:** adote a detecção do Conferidor (dia útil em que metade ou mais dos cartões marca feriado) mais uma lista de feriados extras no parâmetro do contrato.
3. **Ligar os anexos às ausências:** uma página anexa confirmada (ou sugerida) do colaborador é ligada à ocorrência que exige documento. Use a **data na página** como desempate (técnica do Conferidor, `docs/03`, seção 6), só em memória.
4. `PONTO_OCORRENCIA_DESCONHECIDA` continua como aviso; nesta etapa a ocorrência desconhecida **conta como ausência** (como o Conferidor) e gera dúvida para a fiscalização.

Testes unitários com cenários fictícios. Commit.

## Passo 3. Coberturas (seção 3.6, passo 5)

Conciliar `Cob.:` (no titular) com `Sub.:` (no substituto), com o status de conciliação. Regras desta parte: **R05, R06 e R21 (cobertura em dobro)**. Cobertura do substituto **sem o cartão dele** no PDF vira dúvida, como no Conferidor. Testes. Commit.

## Passo 4. Linhas da medição: C01 a C05 e R19 (seção 3.6, passo 6)

1. Monte a `LinhaMedicao` de cada linha **confirmada** da planilha (linhas sem vínculo confirmado ficam de fora e entram no aviso).
2. Calcule C01 a C05 com os valores do cadastro de cargos (seção 9) e o VA pela decisão Q27.1.
3. **Conta do ponto × conta da medição** (o coração do Conferidor, verificação 2): dias pagos pelo ponto (ocupados ou cobertos) × dias faturados pela Sollo. Diferença ≥ 1 dia gera a pendência correspondente (R01/R09), **com a correção proposta**: primeiro retira a cobertura não comprovada, depois aumenta a falta.
4. **R19:** compare cada coluna que a Sollo calculou com o nosso cálculo e gere o aviso com os dois valores.
5. Testes com os casos de agosto da seção 7 do `docs/01` (Y155, Y176, T121), reproduzidos com dados fictícios.

Commit.

## Passo 5. Regras R01 a R17 e a identidade das pendências (seção 3.6, passo 7)

1. Implemente R01 a R17 (sem a R18) e a R21, cada uma como uma classe pequena e testável. Siga a coluna "Severidade" do `docs/01` (P = pendência, A = aviso).
2. **R12:** a partir da 3ª falta de intervalo **no mesmo mês**, a pendência é marcada como advertência. Sem pontos no IMR (Q15).
3. **R17:** férias dos cargos isentos não geram R01 nem pontos no IMR.
4. **Identidade** e reprocessamento como na seção 3.8: a mesma chave preserva a pendência; chave que sumiu vira `ResolvidaPorReprocessamento`; manuais nunca mudam.
5. Texto padrão de cada pendência pronto para o ofício, e a seção do ofício (mapa da seção 3.8).
6. Preencha `pendencias` do `ResultadoProcessamentoDto`.

Testes por regra com cenários fictícios. Commit por grupo de regras.

**Ao terminar este passo, escreva o texto de continuação.**

## Passo 6. IMR (seção 3.6, passo 8, e seção 3.10)

1. Indicadores automáticos: Cobertura (R01, 5 por dia), GestaoJornada (R11, 5 por colaborador), ControlePonto (R13 e R14, 5 por funcionário), QualificacaoTecnica (R07, 2 por funcionário). Os demais ficam manuais (o `PUT` manual é da etapa 4; aqui só o `GET`).
2. Faixa e desconto pelo C06 da D29, sobre o total faturável depois da glosa.
3. **Teste de referência:** o IMR de outubro/2026 deu 2 dias sem cobertura + 1 controle de ponto = **15 pontos**, faixa de tolerância, 0%.

Commit.

## Passo 7. Endpoints de leitura

`GET /competencias/{id}/medicao`, `/medicao/totais` (com `porRegra`), `/colaboradores/{colaboradorId}` (seção 3.7), `GET /competencias/{id}/pendencias` e `GET /pendencias/{id}` (seção 3.8, só leitura), `GET /competencias/{id}/imr`. Respeite `restringirValoresSollo` e a auditoria de leitura de dados pessoais. Testes de integração. Commit.

## Passo 8. Comparação com os gabaritos (local, só contagens)

1. **Agosto real** (`dados-locais/`): processe em memória e imprima **só contagens**: pendências por regra, dias sem cobertura, colaboradores com divergência de dias, total de glosa e pontos do IMR.
2. **Conferidor:** o usuário roda o mesmo mês no Conferidor e salva a conferência em .json em `dados-locais/`. Crie em `tools/` um comparador que lê esse .json e imprime **só contagens por tema e por regra** dos dois lados, e quantas linhas da medição têm item num lado e não no outro (por número de linha, sem nome).
3. **Ofício 33:** compare as contagens por seção do ofício com o que o usuário te passar (ele conta os itens do ofício à mão).

Explique cada diferença: regra nossa errada, regra do Conferidor diferente, ou decisão em aberto. **Não ajuste regra para bater número** sem me perguntar.

## Passo 9. Fechamento

1. README e CLAUDE.md: parâmetros novos, como rodar o comparador, o que ficou para a 3b.
2. `git push`.
3. **Briefing para a coordenação:** commits, tabela de tradução final do Conferidor, contagens de agosto, resultado da comparação, tempo do processamento completo, divergências com o contrato e com o Conferidor, e as decisões em aberto que os números ajudaram a responder.

## Regras permanentes

- Nenhum dado pessoal real no repositório, em logs, em mensagens de erro ou nesta conversa.
- `docs/` é somente leitura.
- Dinheiro sempre `decimal`.
- Segredos só em user-secrets ou variáveis de ambiente.
- `dotnet build` e `dotnet test` antes de cada commit.
- Toda regra tem teste. Todo número que vai para o ofício tem teste.
