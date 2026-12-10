# Prompt: sessão FRONTEND, fechamento da etapa 1 na máquina do serviço

> Cole todo o texto abaixo da linha numa sessão do Claude Code aberta em `C:\dev\medicao-sollo-web`.
>
> **Modelo: Sonnet 5.5. Esforço: médio.**
> **Por quê:** são ajustes já especificados no `docs/02` (v0.4 e v0.5) e a conferência do ambiente. Não há decisão de desenho. Se os testes quebrarem de forma confusa depois das mudanças de tipo, suba o esforço para **alto**.
>
> **Antes de colar:** rode o `sincronizar-docs.ps1` na pasta de coordenação.

---

Este projeto é o sistema **Medição Sollo**. Leia `docs/00-contexto-projeto.md`, `docs/01-escopo-mvp.md` e `docs/02-api-e-telas.md` antes de qualquer coisa. Os arquivos em `docs/` são **somente leitura** para você: se o contrato precisar mudar, pare e me diga.

Estamos numa **máquina nova**. O objetivo desta sessão é **fechar a etapa 1** (T01 Login e T02 Competências) com o contrato atualizado. **Não comece a etapa 2** (T03). O `docs/01` v0.5 organizou o projeto em fases: na Fase 1 só a fiscalização usa o sistema. Isso não muda nada nesta sessão, mas leve em conta ao fazer perguntas.

Estou aprendendo: trabalhe em passos pequenos, explique brevemente cada decisão, rode você mesmo os comandos e faça **um commit por tema** (Conventional Commits). O terminal é PowerShell 5: não use `&&`.

## Passo 1. Diagnóstico (não altere nada ainda)

1. `git status` e `git log --oneline`. Esperado: cerca de 11 commits. Diga se há algo fora do controle de versão.
2. Confira o `.gitignore`: `node_modules/`, `dist/` e `.env` não podem ser versionados.
3. `node --version` e `npm install`.
4. Crie o `.env` local com `VITE_USE_MOCKS=true` (se não existir).
5. `npm test`, `npm run lint` e `npm run build`. Esperado: 52 testes passando.
6. Me mostre um resumo e o que você propõe para o passo 2. **Espere minha confirmação.**

## Passo 2. Aplicar o `docs/02` v0.4 e v0.5

Leia as seções "Mudanças da v0.4" e "Mudanças da v0.5" no topo do `docs/02` e aplique **só** o que afeta T01, T02 e os tipos compartilhados. No mínimo:

1. `valoresRestritos` em `CompetenciaResumoDto`, com os textos **exatamente como na seção 3.7 do `docs/02`** ("Restrito" e "Não processada"). O front decide **só** pelo `valoresRestritos`, sem olhar perfil nem status. Pela v0.6, o padrão é a Sollo ver tudo, mas o front não precisa saber disso. **Nunca** calcule o valor no front.
2. O rótulo **"Contrato nº"** no lugar de "Contrato CA".
3. O tipo `TotaisMedicaoDto`, exatamente como no `docs/02`.
4. Atualize os handlers do **MSW** para devolver os novos campos, incluindo um caso com `valoresRestritos: true`.
5. Testes para os três itens acima. `npm test`, `npm run lint`, `npm run build`. Commit por tema.

Se encontrar algo no `docs/02` ambíguo ou contraditório, **pare e me diga**. Não invente o contrato.

## Passo 3. Fechamento

1. `npm run dev` e me diga a URL para eu abrir no navegador com os mocks.
2. Mostre `git log --oneline` e um resumo de três linhas: o que funciona, o que foi testado, o que ficou pendente.
3. O teste contra o backend real fica para quando a sessão do backend terminar o fechamento dela. Diga o que eu vou precisar configurar (`VITE_USE_MOCKS=false`, URL da API, CORS).
4. Pergunte se eu quero configurar um **repositório remoto privado** (GitHub) para backup. Não crie nem faça push sem minha confirmação.

## Regras permanentes

- Nunca coloque dados pessoais reais no repositório, nem nos mocks. Use nomes e CPFs fictícios no padrão anonimizado (`054.841.861-XX`).
- Segurança fica no backend: as permissões vêm de `acoesPermitidas`. O front só cuida da aparência.
- Dinheiro: formate com `Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' })`; nunca faça conta de glosa ou IMR no front.
