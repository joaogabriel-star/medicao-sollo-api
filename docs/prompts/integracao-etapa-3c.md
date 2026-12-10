# Integração da etapa 3c (local, antes do deploy)

**Objetivo:** rodar a API e o front dos branches `feat/etapa-3c` juntos **no computador do usuário**, com o **banco de dev** e **dados fictícios**, e conferir as telas novas contra a API de verdade (sem mocks). Só depois disso: merge e deploy.

**Regras:**
- nada de dados reais (novembro fica em produção);
- nada de merge nem deploy nesta fase;
- erro encontrado: a sessão responsável corrige no próprio branch, com teste.

## Ordem

1. **Backend:** tolerância da R12 (Q34) e o bloco **3c-B** (`cobertura.cartao` e `datasLidas`) implementados e testados no `feat/etapa-3c`. **Front:** bloco 3c-B (Conferência do dia, T03 passo 4-bis do `docs/02`) com mocks.
2. **Backend:** aplica as 3 migrations no **banco de dev**, sobe a API local e processa a competência fictícia (setembro/2026 do seed). Passa ao usuário o endereço local da API.
3. **Front:** roda o `feat/etapa-3c` **sem mocks**, apontando para a API local. A API local precisa liberar a origem do front local no CORS.
4. **Usuário:** faz o passeio abaixo, como Gestor e como Sollo.
5. **Sessões:** corrigem o que aparecer. Repete o passeio no que mudou.
6. **Coordenação:** libera o merge e escreve o roteiro de deploy.

## Passeio (marque cada item)

**Como Gestor**
- [ ] T03, aba Atestados: cartões por colaborador com os quadradinhos coloridos; o filtro "Só com dia sem documento" funciona.
- [ ] Abrir uma página sugerida: o atestado aparece com o cartão ao lado; vêm marcados só os dias já ligados à página.
- [ ] Confirmar **sem** marcar dias: o dia vira verde na hora, sem reprocessar.
- [ ] Confirmar marcando um dia: só esse dia vira verde.
- [ ] Descartar uma página: ela some das sugeridas.
- [ ] T03, linha sem cartão: "Cadastrar a partir da planilha" com um CPF fictício válido → 201 e linha confirmada, com o aviso "processe de novo".
- [ ] O mesmo CPF de novo → "Ligar a {nome}" aparece e liga.
- [ ] CPF com todos os dígitos iguais → recusado.
- [ ] Processar de novo: a linha cadastrada entra no cálculo.
- [ ] Conferência do dia: a faixa do mês fica no topo, com abono numa cor própria; o clique num dia troca o documento e destaca a linha nos dois cartões; o painel de quem cobriu aparece; o veredito bate com a aba Ausências.
- [ ] Página com data escrita diferente do dia sugerido: a tela mostra "Data no documento" e oferece ir para esse dia.
- [ ] T05, aba Ausências e coberturas: os três contadores, a nota da soma, os filtros; o clique abre a T06 no dia.
- [ ] T06: nome do colaborador no topo; bloco "Ausências do mês"; clicar num dia destaca a ausência e vice-versa.
- [ ] T06: pendências com o selo de natureza; evidência abre o visualizador na página certa.
- [ ] Pendências: aparece R30 (aviso, fora do ofício); a R12 respeita a tolerância.

**Como Sollo (com valores restritos)**
- [ ] T05, aba Ausências: vê resultados e explicações, com "Restrito" no lugar dos valores.
- [ ] T06: não vê valores de glosa.

## Deploy (depois do passeio aprovado; roteiro detalhado à parte)

Migrations no banco de produção → API na Railway → front na Vercel → **reprocessar novembro**, avisando os 4 usuários antes, porque o reprocessamento cria as R12 novas e resolve as R02 de abono de horas.
