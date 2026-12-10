# Passeio manual do front, etapa 3 (T04, T05, T06 com mocks)

> **Para quê:** os testes automáticos conferem o código, mas não conferem se a tela faz sentido para quem fiscaliza. O passeio leva uns 20 minutos.
>
> **Como:** cole o prompt abaixo na sessão do **frontend** (Sonnet 5.5, esforço **baixo**). Ela sobe o servidor e diz como entrar com cada perfil. Depois, siga a lista marcando `[x]`. No fim, devolva à sessão do front só os itens que falharam, com um print, se der.

---

## Prompt para colar na sessão do frontend

> Vou fazer o passeio manual da etapa 3. Não altere código agora.
> 1. Confirme que o `.env.local` não existe (os mocks precisam estar ligados) e suba o `npm.cmd run dev` em segundo plano.
> 2. Me diga a URL e **como entrar como Gestor e como Sollo** no mock (usuário e senha, ou como trocar de perfil).
> 3. Me diga qual competência do mock tem os 30 colaboradores, e quais colaboradores mostram melhor cada caso: vermelho, com glosa, com cobertura recebida, com cobertura realizada, com ajuste, com feriado no calendário, com anexo em imagem (o 13) e com pontos possíveis no IMR (o 8).
> 4. Depois espere: eu volto com os itens que falharam, e aí você corrige **um commit por item**.

---

## Lista de conferência

### A. Como Gestor

**T04, painel da competência**
- [ ] O card de IMR mostra o total, a faixa e "+ 5 pontos possíveis (aguardando decisão)", e os possíveis **não** mudam a faixa.
- [ ] O link para a Conferência (T05) funciona.

**T05, Conferência**
- [ ] Sem mexer em nada, os **vermelhos aparecem primeiro**, depois amarelos e verdes, cada grupo em ordem alfabética.
- [ ] As cores do semáforo dão para distinguir de relance, sem precisar ler.
- [ ] Os filtros funcionam (semáforo, cargo, com glosa…), e limpar os filtros volta à lista inteira.
- [ ] Clicar no título de uma coluna reordena, e o segundo clique inverte a ordem.
- [ ] Os valores em R$ estão no formato `R$ 1.234,56` e os totais batem com a soma visível (confira um ou dois de cabeça).
- [ ] Clicar num colaborador abre a T06 dele, e o botão "voltar" do navegador devolve a T05 **com os mesmos filtros**.

**T06, Colaborador no mês**
- [ ] **Calendário:** cada tipo de dia tem uma cor, e o **feriado** tem cor própria.
- [ ] Passar o mouse num dia mostra as batidas, os saldos e a observação como veio do PDF.
- [ ] Os dias com pendência têm **borda vermelha**.
- [ ] **Dados:** a linha da medição, as ocorrências e as coberturas (recebidas e realizadas) estão legíveis e coerentes com o calendário.
- [ ] **Documentos:** o visualizador abre o PDF; no **colaborador 13**, abre a **imagem**.
- [ ] Os botões **Ajustar**, **Criar pendência** e **Decidir** aparecem **desabilitados**, e passar o mouse mostra "Disponível na próxima etapa".
- [ ] Com a janela estreita (metade da tela), as três colunas empilham sem cortar nada.

**T03, Envio (correção do passo 4)**
- [ ] Trocar de aba e voltar **não** perde o que estava preenchido ou selecionado.

### B. Como Sollo (o mock vem com `restringirValoresSollo = true`)

- [ ] **T04:** o card de IMR **não aparece**.
- [ ] **T05:** **nenhum valor em R$** aparece: nem glosa, nem total do posto, nem totais no rodapé.
- [ ] **T06:** **nenhum valor em R$** aparece na linha da medição.
- [ ] Nenhum botão de ação aparece habilitado.
- [ ] Copiando para a barra de endereços uma URL que só o Gestor usa (por exemplo, a de parâmetros ou de cargos), a tela **bloqueia** ou mostra "sem permissão", e **não** mostra dados.

### C. Impressão geral (anote em uma ou duas frases)

- [ ] Um fiscal conseguiria trabalhar de cima para baixo na T05 e parar quando os vermelhos acabassem?
- [ ] Algo pareceu lento, confuso ou fora do lugar?

---

**Ao terminar:** cole na **coordenação** o resultado em uma linha por seção (A, B, C), com os itens que falharam. Os detalhes de cada falha vão para a sessão do front.
