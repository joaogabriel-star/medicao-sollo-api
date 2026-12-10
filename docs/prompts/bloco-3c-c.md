# Bloco 3c-C: ajustes do piloto de novembro (10/12)

Pedidos do usuário depois de usar a Conferência do dia com novembro real. Branch `feat/3c-c` nos dois repositórios, a partir do `main`. **A API sobe antes** e fica compatível com o front atual (D33). Sem dados reais em código, testes ou mocks (D8). Nas conversas, nada de nome ou CPF: use "página 290", "linha 45".

Cada item tem um número. Os briefings citam os números.

## Backend

**B1. ✅ Medido em 10/12: a hipótese do nome cortado foi descartada.** Em novembro, 88 de 96 `Cob.:` e 85 de 85 `Sub.:` já ligam ao colaborador, todos com cartão; os 8 que não ligam são nomes abreviados com inicial (5) ou fora do contrato (3) e já viram R05. **Não há correção de prefixo.** O que falta é conferir, num dia real que tenha `Cob.:`, se `AusenciaDiaDto.cobertura.cartao` vem preenchido; se vier, o defeito é do front. O texto abaixo é o enunciado original, mantido como registro.

**B1 (original). Cobertura que não aparece.** Em novembro, nenhum atestado médico mostrou o "Ponto de quem cobriu". No cartão do titular, a cobertura vem na observação como `ATESTADO MÉDICO >> Cob.: NOME` ou `FOLGA TSE >> Cob.: NOME`, e o **nome vem cortado** pela largura da coluna. Hipótese: o corte impede ligar o nome ao colaborador, e então `cobertura.substituto.id` e `cobertura.cartao` ficam `null`. Os cartões de quem cobriu estão no mesmo PDF (o arquivo "Folha de ponto – Coberturas" foi juntado).
- **Primeiro, meça em novembro** (só contagens): quantos dias têm `Cob.:` ou `Sub.:`, quantos ligam a um colaborador, quantos têm cartão e quantos nomes parecem cortados.
- **Correção:** ligar por **prefixo único** (o nome cortado é o começo de exatamente um colaborador do contrato). Se houver mais de um, fica sem ligação e vira aviso. Testes com nomes fictícios.

**B2. Avisos resolvidos somem.** Os avisos `PLAN_NOME_SEM_VINCULO` (e os parecidos de página) continuam na lista depois que a linha ou a página foi confirmada. Na leitura, **filtre os avisos cujo alvo já foi resolvido**, sem reprocessar. A contagem de avisos acompanha.

**B3. Título e tipo da página.** `PaginaAnexaDto` ganha:
- `tituloDetectado: string | null`, o título lido no topo da página (ex.: "Declaração de comparecimento", "Atestado médico");
- `tipoDetectado: TipoAnexo | null`, deduzido do título e das palavras da página.

Os dois ficam `null` em página que é imagem (sem OCR por enquanto). São gravados no processamento, como as `datasLidas`. Grava-se só o título curto, **nunca o texto da página**. Ordem de preferência na ligação automática: se o tipo detectado bate com o tipo da ocorrência do dia, ele vale como desempate.

**B4. Filtro por tipo.** `GET /documentos-por-colaborador` e `GET /paginas-anexas` aceitam `?tipo=` (médico, comparecimento, acompanhamento...). Os `dias` de `DocumentosColaboradorDto` passam a trazer o tipo da ocorrência do ponto, para a faixa do mês.

**B5. Busca entre as páginas sem dono.** `GET /paginas-anexas?status=SemSugestao&q=` procura por número da página, data lida, tipo detectado e **nome**. Para o nome, **proponha a solução antes de implementar**, com a restrição: o texto das páginas (atestados têm dados de saúde) **não vai para o banco**. Uma ideia: no processamento, guardar só os ids dos colaboradores do contrato cujo nome aparece na página, mesmo com similaridade baixa.

**B6. "Não é deste colaborador".** Novo caminho no `PUT` da página (ou um campo `devolver: true`): a página volta para `SemSugestao`, sem dono, e aparece de novo na busca. **Desfazer descarte**: uma página `Descartado` pode voltar para `SemSugestao`. Auditado. Hoje o contrato diz que o descarte não se desfaz; isso muda.

**B7. Dispensa no lugar da cobertura.** `AusenciaDiaDto` ganha `dispensa: { anexoId: string } | null`, o e-mail da chefia ligado ao dia, quando o tratamento é dispensa ou compensação.

## Frontend

**F1. Zoom.** Botão de ampliar e reduzir (e "tela cheia") nos três painéis da Conferência do dia.

**F2. Tipo na faixa do mês.** O preenchimento continua sendo a situação do documento (verde, amarelo, vermelho, roxo do abono). O **tipo** aparece como uma **faixa colorida na base do quadradinho** (uma cor para médico, outra para comparecimento, outra para acompanhamento), com legenda.

**F3. Filtro por tipo** na aba Atestados: médico, comparecimento, acompanhamento, todos.

**F4. Título no lugar do número da página.** Nas páginas sem sugestão (e nas demais), mostrar `tituloDetectado` em destaque e a página em segundo plano. Sem título: "Página 290".

**F5. Busca no dia sem documento.** No painel Documento, um campo "Procurar documento" (usa o `?q=` do B5), além da navegação ‹ ›.

**F6. Escolher o colaborador nos painéis.** Em vez do botão "Trocar colaborador" no rodapé, o cabeçalho do painel **Ponto do titular** tem "Trocar" (busca de colaborador) e mostra o cartão do escolhido na hora. O painel **Ponto de quem cobriu** mostra o cartão do substituto; se não houve cobertura, mostra o **e-mail de dispensa** (B7). Se nenhum dos dois existir: "Sem cobertura e sem e-mail de dispensa".

**F7. "Não é deste colaborador" e "Desfazer descarte"** (B6). O diálogo de descarte passa a dizer que dá para desfazer em "Ver confirmadas e descartadas".

**F8. Depois de processar, ir para a Conferência.** O botão Processar, ao terminar, leva direto para a aba de Conferência. O bloco "Avisos" sai do topo: fica recolhido em "Detalhes do processamento", só com os avisos em aberto (B2).

**F9. Avisos somem ao resolver** (B2): a lista e a contagem acompanham.

## Ordem

1. Backend: B1 (medir antes), B2, B3, B4, B6, B7. **B5 só depois de a coordenação aprovar a proposta.** Testes, push do branch, briefing.
2. Coordenação libera; o backend faz o merge no `main` (a Railway publica).
3. Front: F1 a F9 com mocks no `feat/3c-c`; o preview do branch serve para os chefes verem.
4. Coordenação libera o merge do front.
