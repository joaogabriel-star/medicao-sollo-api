# Prompt: sessão FRONTEND, etapa 2 (teste com o backend real e T03 Envio de arquivos)

> Cole todo o texto abaixo da linha numa sessão **nova** do Claude Code aberta em `C:\dev\medicao-sollo-web`.
>
> **Modelo: Sonnet 5.5. Esforço: médio.**
> **Por quê:** a tela T03 está especificada no `docs/02` v0.7 e não há regra de negócio no front. É trabalho de implementação. Se a sessão errar a mesma coisa duas vezes (por exemplo, no upload ou no visualizador de PDF), suba o esforço para **alto**.
>
> **Antes de colar:**
> 1. Rode o `sincronizar-docs.ps1` (o `docs/02` agora é v0.7).
> 2. Confirme que a janela do PowerShell desta sessão está em `C:\dev\medicao-sollo-web`.
> 3. Para o passo 1, você vai precisar da API rodando numa **segunda** janela, em `C:\dev\medicao-sollo-api`.

---

Este projeto é o sistema **Medição Sollo**. Leia, antes de qualquer coisa, `docs/00-contexto-projeto.md`, `docs/01-escopo-mvp.md` (v0.7) e `docs/02-api-e-telas.md` (**v0.7**). Atenção especial às "Mudanças da v0.7" no topo do `docs/02` e às seções 2 (enums), 3.4, 3.5, **3.5-A** (vínculos), 3.6, 5, 6 e à tela **T03**. Os arquivos em `docs/` são **somente leitura**: se o contrato precisar mudar, pare e me diga o que e por quê.

A etapa 1 está fechada. Nesta etapa: **testar o site contra o backend real** e construir a **T03 Envio de arquivos** com mocks. Na Fase 1 do projeto, quem usa a T03 é a **fiscalização** (Operador, Fiscal, Gestor), não a Sollo.

Estou aprendendo: trabalhe em passos pequenos, explique brevemente cada decisão e faça **um commit por tema** (Conventional Commits). **Pare ao fim de cada passo** e me mostre o resultado.

## Como trabalhamos (regras desta máquina)

- **Sem terminal?** Se você não tiver ferramenta de shell, me diga cada comando; eu rodo na janela do PowerShell desta pasta e colo a saída. PowerShell 5: sem `&&`. Use `npm.cmd` se o `npm` der erro de política de execução.
- Antes de cada commit: `npm test`, `npm run lint` e `npm run build`.
- Nunca dados reais em mocks, testes ou commits. Nomes e CPFs fictícios no padrão D8 (`123.456.789-XX`, "Maria Souza L.").

## Passo 0. Diagnóstico

`git status` e `git log --oneline -5`. Esperado: árvore limpa, último commit `4321aca`. Diga o estado.

## Passo 1. Teste contra o backend real (sem mudar código, se possível)

Este é o primeiro teste do site com a API de verdade. Me guie, comando por comando:

1. **Na janela da API** (`C:\dev\medicao-sollo-api`): liberar o CORS para o Vite com `dotnet user-secrets set "Cors:Origins" "http://localhost:5173" --project src/MedicaoSollo.Api`, definir `$env:ASPNETCORE_ENVIRONMENT="Development"` e subir a API (`dotnet run --project src/MedicaoSollo.Api`). Confira no `README.md` do backend se esses nomes estão certos.
2. **Nesta pasta:** um `.env.local` (não versionado; confira o `.gitignore`) com `VITE_USE_MOCKS=false` e `VITE_API_URL=http://localhost:5080/api/v1`. Depois `npm run dev`.
3. Eu testo no navegador e te conto o resultado:
   - login com `gestor@teste.local` (a senha é a do seed; **não me peça**, eu digito);
   - a lista de competências e o rótulo "Contrato nº 22/2025";
   - login com `sollo@teste.local`: com o padrão `restringirValoresSollo = false`, a Sollo **vê** os valores;
   - logout.
4. Se algo falhar: se for problema do front, corrija com teste e commit. Se for problema do backend ou do contrato, **pare** e me diga exatamente o quê (eu levo para a sessão do backend).
5. No fim, apague o `.env.local` para voltar aos mocks.

## Passo 2. Tipos da v0.7

Atualize `src/api/types.ts`: `RegraId` com `R19` e `R20`, o enum `StatusVinculo`, `ColaboradorRefDto`, `VinculoLinhaPlanilhaDto`, `PaginaAnexaDto`, as contagens novas do `ResultadoProcessamentoDto` e o `local` do `ErroImportacaoDto`. Transcrição fiel. Atualize a versão do contrato no `CLAUDE.md`. Commit.

## Passo 3. "Nova competência" para a fiscalização (T02)

O botão "Nova competência" passa a aparecer para **S, O, F e G**. Clicar numa competência em `Rascunho` abre a T03 para esses perfis. Ajuste os mocks (`acoes.ts`) para as permissões da v0.7: `enviar` vale para S, O, F e G. Testes. Commit.

## Passo 4. T03 Envio de arquivos

Siga a especificação da T03 no `docs/02`, com estes blocos:

1. **Arquivos:** três áreas de arrastar e soltar (Planilha, PDF de ponto e atestados, Outros documentos), cada uma com a lista dos arquivos (nome, tamanho, versão, hash abreviado). Em "Outros documentos", ao soltar o arquivo, um modal pede o **tipo** (obrigatório), o **colaborador** (busca em `GET /contratos/{id}/colaboradores?q=`) e a **data**. Pode usar o `@mantine/dropzone`; justifique a dependência.
2. **Processar:** mostra o `ResultadoProcessamentoDto`: erros bloqueantes com o local, avisos e contagens.
3. **Nomes da planilha:** tabela dos vínculos `Sugerido` e `SemSugestao`, com as sugestões e o percentual de semelhança. Ações: confirmar a sugestão ou escolher outro colaborador. Contador de pendentes.
4. **Atestados encontrados no PDF:** lista das páginas anexas, agrupável pelo colaborador sugerido. Ao selecionar, um **visualizador** abre o PDF na página certa (URL de download + `#page=N`, num `iframe` ou `object`). Ações: confirmar (com o tipo de anexo), trocar o colaborador ou descartar.
5. **Seguir:** botões de `acoesPermitidas` (via `BotoesAcoes`). Antes de `enviar`, um diálogo mostra quantos nomes e páginas continuam sem confirmação; isso **não bloqueia**.

**Mocks (MSW):** todos os endpoints novos, com dados fictícios: uns 10 vínculos em estados variados e umas 5 páginas anexas. Para o visualizador, crie um **PDF fictício pequeno** (2 ou 3 páginas com texto genérico) em `public/` e devolva a URL dele no download simulado.

**Testes:** upload (com o modal de anexo), processar com erro bloqueante e sem erro, confirmar e trocar vínculo, confirmar e descartar página, o diálogo de envio.

Commit por bloco.

## Passo 5. Fechamento

1. `npm test`, `npm run lint`, `npm run build` e `npm run dev`.
2. `git push`.
3. Escreva um **briefing para a sessão de coordenação**: o resultado do teste com o backend real, os commits, as dependências novas, o que ficou pendente e qualquer divergência com o contrato.

## Regras permanentes

- Os tipos espelham o `docs/02`; não renomeie campos.
- Permissões vêm de `acoesPermitidas`. O front não reimplementa a máquina de estados.
- `docs/` é somente leitura.
- Formatação sempre pt-BR.
- Nada de dados reais, nem nos mocks nem no PDF fictício.
