# CLAUDE.md: medicao-sollo-api

Backend do sistema Medição Sollo (conferência da medição mensal do contrato CA nº 22/2025, MCID × Sollo; no cadastro, número "22/2025").
O dono do projeto está aprendendo: trabalhe em passos pequenos, explique brevemente cada decisão importante e
faça um commit por passo, no padrão Conventional Commits (`feat:`, `fix:`, `test:`, `docs:`, `chore:`, `refactor:`).

## Fontes da verdade

- `docs/01-escopo-mvp.md`: escopo, decisões (D), regras (R01–R18), cálculos (C01–C06) e entidades (seção 10).
- `docs/02-api-e-telas.md`: **contrato da API** com o frontend (convenções, enums, DTOs, matriz de permissões).
- **`docs/` é somente leitura.** É cópia de uma fonte mantida em outro lugar. Se o contrato precisar mudar,
  **pare e proponha a mudança ao usuário** (o quê e por quê). Nunca altere DTOs por conta própria.

## Como rodar

```powershell
dotnet tool restore                                    # dotnet-ef fixado em .config/dotnet-tools.json
dotnet run --project src/MedicaoSollo.Api -- seed      # aplica migrations + seed idempotente no banco de DEV, e sai
dotnet run --project src/MedicaoSollo.Api              # http://localhost:5080 · Scalar em /scalar
dotnet test                                            # domínio sempre; integração só com $env:TESTS_DB definido
```

Bancos (ambos PostgreSQL, connection string chave=valor do Npgsql com `SSL Mode=Require`; URL `postgresql://` não serve):

- **Desenvolvimento:** Supabase `medicao-sollo-dev`, Session pooler, porta 5432, em user-secrets `ConnectionStrings:Default`.
- **Testes:** banco dedicado no Neon (`medicao-sollo-testes`, conexão direta), na variável de ambiente `TESTS_DB`.
  A fixture **apaga e recria o schema `public`** a cada execução, aplica migrations e seed, e **se recusa a rodar** se
  `TESTS_DB` for igual à connection string de desenvolvimento (compara Host, Port, Database e Username).
  Sem `TESTS_DB`, os testes de integração são ignorados com mensagem (`[FactSkipSemBanco]` / `[TheorySkipSemBanco]`).
- `docker-compose.yml` (Postgres 17 local) continua como **alternativa** para quem prefere banco local; não é o fluxo padrão.
- Pare a API (Ctrl+C) antes de `dotnet build`/`dotnet test`, senão as DLLs ficam travadas.

Nova migration:

```powershell
dotnet ef migrations add NomeDaMigration --project src/MedicaoSollo.Infrastructure --startup-project src/MedicaoSollo.Api --output-dir Persistencia/Migrations
```

Segredos via `dotnet user-secrets --project src/MedicaoSollo.Api` (ou variáveis de ambiente):
`ConnectionStrings:Default`, `Jwt:Chave` (≥ 32 bytes), `SEED_DEFAULT_PASSWORD`, `Armazenamento:Pasta` (pasta local
dos arquivos, fora do repositório) e `Armazenamento:ChaveUrl` (≥ 32 bytes, assina as URLs temporárias de download).
Sem os dois últimos a API não sobe (o modo `seed` não precisa deles). Opcional: `Cors:Origins` (vírgulas).

Arquivos (docs/02 seção 3.5): `IArmazenamentoArquivos` (Infrastructure/Armazenamento) com a implementação de pasta local;
o bucket entra na etapa 6. Caminho `{contratoId}/{competenciaId}/{arquivoId}.{ext}`: o nome original nunca vai para o caminho.
Download: `GET /arquivos/{id}/download` (autenticado, auditado) devolve uma URL `/arquivos/conteudo?t=` com token HMAC de 5 min,
anônima de propósito (o navegador abre sem `Authorization`), com `Cache-Control: no-store` e `Referrer-Policy: no-referrer`.
Tamanhos (docs/02 3.5, 08/12): PDF único **300 MB**, planilha 20 MB, anexo do fluxo antigo 10 MB (`RegrasUpload`; o
`[RequestSizeLimit]` e o `[RequestFormLimits]` de cada rota usam limite + `FolgaMultipart`). Registro de ausência (17/12,
branch `fix/limite-anexos`): cada arquivo até **100 MB** (`LimiteAnexoRegistro`), requisição até 500 MB
(`LimiteRequisicaoRegistro`; acima, o Kestrel dá 413 antes da validação; o servidor de testes não aplica esse teto).
O `FluxoRepasse` (PDF final) espera o repasse num temporário, não na memória; imagem JPG/PNG no PDF vem inteira para a
memória (o PdfPig pede `byte[]`), uma de cada vez, com uma cópia só; PNG ainda é descomprimido pelo PdfPig. O PDF NUNCA é copiado para a memória: o
`LeitorArquivosArmazenados` entrega ao PdfPig o próprio arquivo (fluxo não posicionável vira temporário com `DeleteOnClose`).
Railway: o corpo do upload precisa terminar em 5 minutos (300 MB pedem ~8 Mbit/s de subida); volume de 0,5 GB nos planos
Free/Trial e 5 GB no Hobby (as versões antigas do ponto ficam guardadas).

## Produção (D31, substitui o piloto da D30)

- API na Railway (imagem do `Dockerfile`: Debian 12 slim, usuário `app`, porta 8080, ICU, `TZ=America/Sao_Paulo`; o
  `docker/entrypoint.sh` entrega o volume ao `app` e baixa de root), banco num Supabase de produção, front na Vercel,
  4 usuários nomeados. O `docker-compose` da VM da TI fica para depois. Upload para fora (bucket) continua desligado.
- Perfil `Producao` (`ASPNETCORE_ENVIRONMENT=Producao`). Servindo, lê só variáveis de ambiente (e o appsettings.json,
  sem segredo). O `-- seed` de produção roda da máquina do responsável e lê também o cofre `--id medicao-sollo-api-producao`.
- Travas (`Infrastructure/Ambientes/`, testes em `tests/.../Ambientes/`, `ProducaoIntegracaoTests` e `SegurancaApiTests`):
  1. `TravasBanco`: Producao lê **só** `ConnectionStrings:Producao` (nunca a `Default`), exige `Supabase:RefDev` e recusa
     o projeto de dev e o `neon.tech`. O ref vem do usuário do pooler (`postgres.<ref>`) ou do servidor direto (`db.<ref>.supabase.co`).
     `Supabase:RefProducao` é opcional: em Producao precisa bater; fora dela (cofre de dev), a `Default` e o `TESTS_DB` o recusam.
  2. `TravasMarcador`: tabela `marcador_ambiente` (linha única, `producao` ou `dev`; testes contam como dev). O seed confere antes
     de migrar e grava se faltar; a API confere ao subir. Producao exige `producao`; os outros recusam `producao`. A fixture dos
     testes também se recusa a apagar um banco marcado `producao`.
  3. `TravasProducao`: nenhum `@teste.local` no banco (ao subir); `Cors__Origins` obrigatória, só https, sem `*` e sem caminho;
     `Jwt__Chave` e `Armazenamento__ChaveUrl` obrigatórias e diferentes; `Armazenamento__Pasta` absoluta, fora de git e OneDrive
     (na Railway, o volume em `/data/arquivos`).
  4. Seed de produção: contrato, cargos e parâmetros, sem `SEED_DEFAULT_PASSWORD`, e os usuários de `Producao:ArquivoUsuarios`
     (arquivo local fora do Git e do OneDrive; formato em `usuarios-producao.example.json`). O arquivo é validado inteiro antes;
     a senha de cada usuário novo é digitada sem eco, duas vezes, mínimo 12. Usuário existente não é tocado. A tela e o log
     mostram só posição e perfil. A API na Railway não cria usuários.
  5. Troca de senha sem tela: `-- redefinir-senha <email>` (mesmo cofre do seed; `Producao/ComandoRedefinirSenha.cs` +
     `Seed/RedefinicaoSenha.cs`). Confere o marcador, acha só usuário ativo, senha sem eco duas vezes (mínimo 12, diferente
     da atual) e grava `LogAcesso` (Ip `comando-local`, operador do SO em `Detalhes`). Tokens já emitidos continuam válidos
     até expirar: para derrubá-los, troque `Jwt__Chave` na Railway (todos precisam entrar de novo).
  6. Cópia de segurança sem pg_dump (10/12: a máquina do responsável não roda os executáveis do PostgreSQL nem Docker):
     `-- exportar-dados <pasta>` e `-- importar-dados <pasta-da-copia>` (perfil Producao, mesmo cofre; `Producao/ComandoCopiaDados.cs`
     + `Infrastructure/Copia/CopiaDados.cs`). Exporta um CSV por tabela (COPY do Postgres, numa transação REPEATABLE READ
     só de leitura) e o `resumo.json` (marcador, última migration, linhas e SHA-256 de cada arquivo) numa subpasta nova
     `producao-<data-hora>Z`, fora do Git e do OneDrive. A importação só grava num banco NOVO (sem marcador, sem migration
     mais nova que a da cópia), pede `IMPORTAR`, migra até a versão da cópia, confere os SHA-256, carrega na ordem das chaves
     estrangeiras e confere as contagens, tudo numa transação. Tela só com nomes de tabelas e contagens.
     Testes: `CopiaDadosTests` (puros) e `CopiaDadosApiTests` (ida e volta num schema novo; o `public` não é tocado).
  7. **A Railway NÃO aplica migrations**: quem migra é o `-- seed` de produção, da máquina do responsável. Antes de publicar
     código com migration nova: cópia (`exportar-dados`), `-- seed` de produção, e só então o push para o `main`.
     `TravaMigrations` (incidente de 11/12: o merge da M1 subiu antes do seed e o login deu 500): em Producao, a API servindo
     se recusa a subir com migration do código ainda não aplicada no banco. Banco à frente do código sobe (Redeploy da
     versão anterior). Os comandos locais não passam por ela (a cópia roda justamente com migration pendente).
  8. **Migration aplicada em produção nunca é removida nem refeita** (incidente de 15/12: a `20261215161612_AdicionaMedicaoGerada`
     foi removida e gerada de novo como `164953`; o `migrations remove` só olha o banco de DEV). Mudança depois de publicar =
     migration NOVA e incremental. `MigrationsPublicadasTests` guarda a lista do `__EFMigrationsHistory` de produção (só
     cresce): acrescente o id no mesmo passo do seed de produção. Antes de qualquer `migrations remove`, confira a
     "Migration" do `resumo.json` da última cópia (`exportar-dados`): se for a que você vai remover, NÃO remova.
- Segurança para a internet (`Api/Seguranca/`): `ForwardedHeaders` em Producao (X-Forwarded-For e Proto, `ForwardLimit` 1,
  listas de proxies limpas; nos testes, `ForwardedHeaders:Habilitar`); CORS = `Cors__Origins` + o preview de branch do
  front (D33, `Ambientes/OrigemPreviewVercel`: `https://medicao-sollo-web-git-<branch>-joaogabriel-stars-projects.vercel.app`,
  padrão exato, branch em minúsculas/dígitos/hífens simples); `GET /health` anônimo (banco + escrita na pasta;
  só "Healthy"/"Unhealthy"); limite de login por IP (política `login-por-ip`) e por e-mail (`LimitadorLoginPorEmail`),
  ambos 429, configuráveis em `LimiteLogin` (a fixture sobe os limites).

## Estrutura

```
src/MedicaoSollo.Domain/          entidades, enums, máquina de estados. NÃO referencia EF Core nem ASP.NET.
  Enums/                          enums do docs/02 seção 2 (+ auxiliares em EnumsAuxiliares.cs)
  Competencias/MaquinaEstadosCompetencia.cs   tabela única de transições → validação e acoesPermitidas
src/MedicaoSollo.Infrastructure/  DbContext, Persistencia/Configuracoes (Fluent API), Persistencia/Migrations, Seed/
src/MedicaoSollo.Api/
  Controllers/                    Controllers com rotas explícitas (sem minimal APIs). Base: Comum/ApiControllerBase
  Dtos/                           records que espelham EXATAMENTE os DTOs do docs/02 + Mapeamentos.cs
  Autenticacao/                   JWT (sub, perfil, contratoIds), Politicas.cs (matriz da seção 6)
  Auditoria/                      FiltroAuditoria (LogAcesso) + atributo [Auditar(...)]
  Erros/                          ExcecaoDominio → 422, TransicaoInvalidaException → 409 (ProblemDetails)
tests/MedicaoSollo.Tests/
  Dominio/                        testes puros
  Integracao/                     ApiFixture: banco dedicado (TESTS_DB) + WebApplicationFactory; BancoDeTestes.cs tem a trava
```

## Regras do repositório

1. **Dinheiro sempre `decimal`, nunca `double` ou `float`.** Banco: `decimal(18,2)` para R$ (aplicado por `ConvencoesModelo`
   a todo `decimal` sem precisão explícita) e `HasPrecision(18, 6)` para valores intermediários (dias K, L, O; frações; ajustes).
2. **Nunca dados pessoais reais no repositório.** Só dados anonimizados (D8: CPF terminando em `XX`, último sobrenome
   só com a inicial). Arquivos locais em `dados-locais/` (no `.gitignore`).
3. **Segredos nunca no `appsettings.json` versionado.** Só user-secrets ou variáveis de ambiente.
4. **`docs/` é somente leitura** (ver acima).
5. **DTOs seguem o `docs/02` à risca**: nomes, tipos e nulabilidade. JSON em camelCase, enums como string em PascalCase,
   IDs UUID, datas ISO 8601, paginação `{ items, page, pageSize, total }`, erros em ProblemDetails.
6. **O front não reimplementa a máquina de estados**: o backend devolve `acoesPermitidas`. Os códigos são os segmentos
   das rotas (`processar`, `enviar`, `iniciar-conferencia`, `enviar-saneamento`, `responder`, `reabrir-saneamento`,
   `fechar`, `autorizar-nf`, `nota-fiscal`, `encaminhar-sei`).
7. **Autorização no backend**: toda rota usa uma policy de `Politicas.cs` e confere `contratoIds` do token.
   Recurso de outro contrato → 404 (não revela existência).
8. **Auditoria (cláusula 11.10)**: toda escrita gera `LogAcesso` automaticamente. Todo GET que devolve dados de
   colaborador precisa de `[Auditar("Colaborador", RegistrarLeitura = true)]`. (O atributo não se chama
   `[Auditoria]` para não colidir com o namespace `MedicaoSollo.Api.Auditoria`.)
9. **Visibilidade da Sollo (docs/02 seção 3.7)**: a restrição é **opcional por contrato**, no parâmetro
   `ParametrosContrato.RestringirValoresSollo` (`restringirValoresSollo` no `ParametrosDto`, D24). **Padrão `false`**: a Sollo vê tudo.
   Parâmetros antigos gravados sem o campo são lidos como `false`. Com o parâmetro **ligado**, antes de `Fechada` o **backend** envia `null` para a Sollo em
   `CompetenciaResumoDto.totais`, `CompetenciaDetalheDto.imr`, `LinhaMedicaoDto.totalPosto` e `glosa`,
   `PendenciaDto.pontosImr` e `glosaSugerida`; e `GET /competencias/{id}/medicao/totais` responde **403**.
   `CompetenciaResumoDto.valoresRestritos` é `true` exatamente nesse caso (Sollo e status anterior a `Fechada`), para o
   front mostrar "Restrito" sem adivinhar. Use `Competencia.ValoresVisiveisPara(perfil, restringirValoresSollo)` (e `valoresRestritos = !isso`);
   o flag vem de `db.RestringeValoresSolloAsync(contratoId, ct)` (`Comum/ConsultasContrato.cs`). Todo DTO novo com valor de conferência
   precisa passar por essa checagem e ganhar teste em `RestricaoValoresSolloTests`, **cobrindo o parâmetro ligado e desligado**.
10. **Quem opera o envio (docs/02 v0.7, revisão de 03/12)**: parâmetro `ParametrosContrato.SolloOperaEnvio` (`solloOperaEnvio`),
   **padrão `false`**; liga na Fase 3 (D26). Desligado, só O F G criam competência, enviam e excluem arquivos, processam
   (em qualquer status) e enviam; a Sollo também não vê vínculos e páginas anexas. Regra única em `Domain/Contratos/OperacaoEnvio.cs`,
   usada pela máquina de estados (`acoesPermitidas` recebe o flag; vem no `CompetenciaResumoDto` e o Detalhe herda),
   por `ContratoDto.acoesPermitidas` (`"criar-competencia"`) e pelos controllers: rota com
   `[Authorize(Policy = Politicas.OperarEnvio)]` + `ExigirOperacaoEnvioAsync` (403 para a Sollo, depois do 404 de contrato).
   O flag vem de `db.SolloOperaEnvioAsync` ou `db.ParametrosDeFaseAsync`. Testes em `SolloOperaEnvioTests`, **ligado e desligado**
   (`fixture.LigarSolloOperaEnvioAsync()` com `await using`). Em testes de integração, crie competências como Fiscal/Operador/Gestor.

## Importação e processamento (etapa 2)

- **Arquivos reais só em `dados-locais/`** (no `.gitignore`). Nunca os abra com ferramentas de leitura; use código que imprime só
  estrutura (contagens, títulos de colunas, números de página). Testes com arquivo real: `[FactSkipSemDadosLocais]`, só contagens.
  Fixtures e testes de banco usam dados fictícios (nomes inventados, CPF terminando em `XX`). **Nada de dados reais no banco de dev (D8).**
- **Mensagens de erro, avisos e logs nunca trazem nome, CPF, matrícula nem texto do arquivo**: só página, linha e coluna.
- `ProcessadorCompetencia` (Infrastructure/Importacao/Processador): lê tudo em memória; erro de layout grava só o `Processamento`
  com `Sucesso = false` e **não mexe nos dados anteriores** (D9); senão, uma transação com `SELECT ... FOR UPDATE` na competência
  (trava o clique duplo). A leitura passa por `ILeitorArquivosProcessamento`, que os testes trocam por `LeitorFixo`.
- O CPF do cartão cria ou atualiza o colaborador (D3, com `LogAcesso` de cada mudança de nome, cargo ou matrícula). Admissão ilegível
  fica `null` (D2: nunca inventar) com o aviso `PONTO_ADMISSAO_AUSENTE`; `Colaborador.Admissao` é `DateOnly?`.
- Reprocessar mantém: confirmação manual de linha (pelo nome alternativo, com autor e data originais, D6) e decisões de página, guardadas
  por (contrato, SHA-256 do PDF, página). Um item de página é partido quando as decisões das suas páginas divergem (`DecisoesPaginas`).
- Dono sugerido das páginas anexas (`VinculadorPaginas`, docs/02 seção 3.5-A), parando no primeiro nível com resultado único:
  Cpf → Nome → NomeParcial → `NomeAproximado` (busca tolerante do Conferidor; empate = sem sugestão) → `OrdemAlfabetica`
  (escaneada entre duas páginas do mesmo dono, arquivo com ≥ 80% dos pares em ordem) → Posicao. A ordem do enum `OrigemSugestao`
  é a da confiança (o item agrupado usa a menor). Data na página fica para a etapa 3.
- Q31 (novembro): entram a planilha (A–AD) e um PDF ÚNICO com o ponto do efetivo, o das coberturas e os atestados e
  declarações; VA-VT e demais documentos ficam para a 3b. Para juntar: `dotnet run --project src/MedicaoSollo.Api --
  juntar-pdf <saida.pdf> <entradas...>` (`Api/ComandosLocais/ComandoJuntarPdf.cs` + `Importacao/JuntadorPdf.cs`, PdfMerger
  do PdfPig). Use caminhos ABSOLUTOS (ex.: `"$PWD\dados-locais\..."`): o `dotnet run` de um projeto Web roda na pasta
  do projeto, e um caminho relativo cairia em `src/MedicaoSollo.Api/` (a trava recusa). Roda antes de montar a API (sem banco); mantém a ordem dada; só conta páginas; tela só com posições e
  contagens; saída `.pdf`, fora do OneDrive e, dentro de repositório Git, só em `dados-locais/`.
- `COMPARECIMENTO DP` → `TipoOcorrencia.ComparecimentoDp` (meio período, sem documento exigido).
- `PONTO_CPF_SEM_POSTO` só para o cartão cujo colaborador não está confirmado nem sugerido em nenhuma linha da planilha.
- `PONTO_PERIODO_DIVERGENTE` é **um único erro por arquivo** (contagem + até 3 páginas de exemplo), com `Local = "Ponto"`.
- `confirmar-lote` (`SelecaoLote`): confirma a linha `Sugerido` só com **um único candidato** de similaridade ≥ mínimo, sem outra linha
  sugerida disputando o colaborador e sem ele já confirmado noutra linha; mínimo de 0,70 a 1,00 (senão 400). Um LogAcesso por linha.
- `cadastrar-colaborador` (v0.8, linha sem cartão): body `{ cpf }`; nome, matrícula, cargo, admissão e demissão vêm da linha.
  Ordem: 404 → 400 (`Cpf.Validar`: tamanho, todos iguais, dígito) → 409 `codigo: "STATUS_INVALIDO"` → 422 (linha já
  confirmada, cargo não reconhecido) → 409 `codigo: "CPF_EXISTENTE"` + `colaborador: ColaboradorRefDto` (helper
  `Conflito(detalhe, codigo, extras)` da base; corrida pelo índice `IndicesUnicos.CpfNoContrato`). 201 com o vínculo `Confirmado`.
  CPF gravado como `000.000.000-00` (formato do cartão); nunca volta na resposta nem vai para o log. A linha só entra no
  cálculo no próximo processamento: lá, os candidatos do vínculo são os donos dos cartões **e** quem foi confirmado à mão
  numa linha desta competência (`ColaboradoresConhecidosAsync`), senão a linha voltaria a `SemSugestao`.
  Testes: CPF de `CpfFicticio.Gerar("9 dígitos")` (calcula os verificadores; nunca CPF de documentação), meses 2071.
- `enviar`: 422 sem processamento, com o último processamento em erro de layout, ou com arquivos vigentes diferentes dos do último
  processamento. Vínculos sem confirmação **não** bloqueiam. `iniciar-conferencia`: só O F G.
- Violação de índice único vira 422/409 via `IndicesUnicos.Violou(...)`, nunca 500.
- Testes de integração usam meses e CPFs próprios por classe (2070 vínculos, 2080 persistência, 2090 processador, 2091 processar,
  2092 enviar; CPFs 100.*, 9nn.*), porque o banco é compartilhado pela coleção.

## Conferência (etapa 3a)

- Código puro em `Infrastructure/Conferencia/`, testado em `tests/.../Conferencia/` com `CenarioPonto` (novembro/2026 fictício).
- Tabela de códigos do ponto em `OcorrenciasPonto.Classificar`: motivo exato → código da tabela pelo começo (o mais longo vence)
  → palavras-chave (HEUR do Conferidor) → `Desconhecido`. Devolve `CategoriaMotivo` (decide ausência e VA), `TipoOcorrencia?`
  e documento exigido. Feriado/ponto facultativo vira `TipoDiaPonto.Feriado`. Licença sem tipo próprio gera o aviso de desconhecido.
- `CalendarioCompetencia`: feriado = `feriadosExtras` ou dia de semana em que ≥ 50% dos cartões (dos colaboradores da planilha)
  marcam feriado. `AvaliadorDias`: ausência, sem VA e compensado por dia útil (o vínculo da planilha entra no passo 4).
- `GeradorOcorrencias`: uma `Ocorrencia` (origem Ponto) por dia útil com tipo; recriadas a cada processamento.
  `VinculadorAnexos`: e-mail de dispensa CONFIRMADO com a data → `Tratamento.Dispensa` (Q5); documento exigido por período contínuo
  (até 3 dias de folga), página com a data primeiro, sem reaproveitar página. Datas da página (`PaginaNaoCartao.Datas`) só em memória.
- `ANEXO_SEM_OCORRENCIA` só para página confirmada como documento de ausência e não ligada.
- `ConciliadorCoberturas` (só dias úteis): o nome do "Cob.:"/"Sub.:" acha o cartão por `SemelhancaNome` (nameSim do Conferidor,
  ≥ 0,88, empate = ninguém). Cob sem cartão → SoTitular efetiva + R05; Sub aponta o titular → Conciliada (sem batida: R05);
  Sub aponta outro → Divergente + R06 (uma vez por titular e dia); sem Sub → SoTitular + R05; Sub sem Cob → SoSubstituto.
  R21 = quem cobriu bateu ponto, tem linha na planilha e não foi coberto. Achados ficam em memória (viram pendência no passo 5).
  Coberturas com origem Ponto são recriadas a cada processamento; `DiaPonto.CoberturaColaboradorId` = quem o nome daquele dia aponta.
- Planilha de agosto (fórmulas conferidas): nada é arredondado; P = C01 com d = dias do mês e V somado uma vez; T = R × S;
  Y = F/K × (K − L); provisões = Y × % e AD = soma. K e S são digitados. `CalculadoraMedicao` arredonda cada valor a 2 casas
  (AwayFromZero) no fim da conta; provisões partem do Y sem arredondar; total (AD) = soma das provisões SEM arredondar, arredondada só no fim
  (decisão de 16/12, como a Sollo; vale também para a R19 e o Excel gerado).
- `VinculoMes` (K, com o dia da admissão e o da demissão) e `ContadorDiasPonto` (L = ausências úteis do vínculo, cobertas ou
  não, menos isentas; O = cobertas + cobertas fora do vínculo; K − L + O = `pagosPonto` do Conferidor; VA pela Q27.1).
- R19 (`ConferenciaFormulasPlanilha`) refaz cada coluna com as colunas da PRÓPRIA linha (provisões sobre o Y da Sollo), para
  cada erro aparecer só na coluna em que nasceu. Diferença de lançamento (L, O, K) é da conta do ponto (R01/R09).
  R19 (b) (`MontadorLinhaMedicao.ValoresForaDaTabela`): E, F e VA/dia da linha × tabela do cargo; aceita QUALQUER valor
  vigente no mês ou a média ponderada (Q29); o aviso mostra a média.
- Q29 (resolvida 08/12, "a partir do dia"): `ValoresCargoNoMes.NoMes` devolve `TabelaCargoMes` (valor dia a dia). E e F =
  média ponderada pelos dias corridos; VA/dia = média dos valores nos dias de VA (`ContaPonto.DiasComVa`), então
  VA/dia × dias = soma dia a dia; sem cartão, pelos dias corridos. CARGO_VIGENCIA_NO_MES só informa (um por cargo).
- `MontadorLinhaMedicao`: uma `LinhaMedicao` por linha CONFIRMADA da planilha (as outras ficam fora, com o aviso
  PLAN_NOME_SEM_VINCULO; cargo desconhecido, PLAN_CARGO_DESCONHECIDO; cargo sem valor vigente no dia 1, CARGO_SEM_VALOR_VIGENTE,
  também fora da R19 b).
  Prevalece o ponto, mas o sistema **nunca aumenta o faturado**: dias do ponto só se pagarem até o que a Sollo lançou;
  E e VA/dia = o menor entre tabela e planilha; dias de VA = o menor; F = tabela; V, M e N da planilha. Sem cartão, os dias
  ficam como a planilha lançou, sem R09 (só R14). Não viram falta: férias da R17 (Q28 desligado) e dispensa antes de
  `vigenciaGlosaDispensa` (D5). `DivergenciaDias` (R09, corte de 1 dia nos dois sentidos): faturado a mais = pendência com a
  proposta do Conferidor (tira a cobertura não comprovada, depois sobe a falta); faturado abaixo do ponto = aviso, sem proposta.
  A linha é atualizada no lugar por (competência, colaborador), o id fica estável.

## Atestados com contexto (etapa 3c, passo 4)

- `GET /documentos-por-colaborador` (`Api/Comum/ConsultasDocumentos.cs`) é **calculado na leitura** por
  `Infrastructure/Conferencia/SituacaoDocumentos.cs` (puro): parte do vínculo do último processamento
  (`Ocorrencia.PaginaAnexaId`) e aplica o estado ATUAL das páginas. Comprovado = página confirmada do colaborador com
  `datas` que incluem o dia, ou a página ligada ainda dele e confirmada, ou (compensação) qualquer acordo confirmado dele,
  ou anexo avulso (`TipoArquivo.Anexo`) com a data e tipo compatível (`AnexoAvulso.Comprova`: vazio ou igual ao exigido);
  Sugerido = a página ligada só sugerida; senão SemDocumento.
  Dia entra se `SituacaoDocumentos.ExigeDocumento` (abono só sem cobertura ou com dispensa). Resumo sem nome.
- Anexo avulso na R08 (coordenação 09/12): o processamento passa os avulsos em `EntradaRegras.Avulsos`; o dia comprovado
  assim sai das datas da R08 (sem dia restante, sem R08). Não vale para a R02 (abono depende da dispensa) nem para a R04.
- PUT sem `datas` (coordenação 09/12): `SituacaoDocumentos.LigarAoConfirmar` liga a página aos dias do dono sem documento
  válido, com o `VinculadorAnexos.Ligar(..., aplicarDispensa: false)` (a dispensa muda a glosa: só no processamento).
  As datas escritas nas páginas do item vêm de `ILeitorArquivosProcessamento.LerDatasPaginasAsync` (lê só essas páginas,
  em memória); PDF ausente ou ilegível = sem datas. Página já ligada a um dia do dono não é reaproveitada.
  `LogAcesso.Detalhes` leva `diasLigados`. `descartar` com `datas` = 400 (confirmado pela coordenação).
- `PaginaAnexa.Datas` e `DecisaoPaginaAnexa.Datas` (jsonb, vazio = automático): o PUT com `datas` grava as duas;
  `DecisoesPaginas` parte o item quando as datas divergem; `VinculadorAnexos` liga exatamente esses dias (qualquer tipo)
  e tira a página do automático. PUT: `datas` com `descartar` → 400; data sem ocorrência do colaborador que exija
  documento → 422 (só as datas no texto). `PaginaAnexaDto.datas` = `SituacaoDocumentos.DatasComprovadas`.
- Testes: meses 2072, CPFs `CpfFicticio.Gerar("720nn000x")`.

## Ausências e coberturas por dia (etapa 3c, passo 5)

- `GET /competencias/{id}/ausencias` (auditado; `?resultado`, `?q`, `?cargoId`, `?data`; lista simples) e
  `ColaboradorCompetenciaDto.ausencias`, mesma montagem em `Api/Comum/ConsultasAusencias.cs`. Ordem: Pendente, Glosa,
  SemGlosa; depois data, nome.
- Fatos gravados no processamento: tabela `ausencia_dia` (`AusenciaDia`), recriada a cada processamento por
  `MontadorAusencias` (puro): dias ÚTEIS no vínculo da conta do ponto (`ContaPonto.Vinculo`), ausentes (origem
  Ocorrencia, NaoReconhecido, SemMarcacao ou SemRegistro; isenção FeriasR17 ou DispensaAntesVigencia pela conta),
  compensação sem batida e meio período com batida (fração 0,5, isenção MeioPeriodo).
- Resultado na LEITURA (`ResultadoAusencias.AvaliarDias` → `Avaliar`, puros; a API e a contagem com arquivo real usam
  o mesmo `AvaliarDias`), com o estado atual de documentos (`SituacaoDocumentos`) e pendências (Aberta, Respondida ou Mantida). Conciliada com R05, R06 ou R21 ativa → Pendente (coordenação 09/12).
  Explicação pronta, sem nome. `motivo`: o TipoOcorrencia, `"NaoReconhecido"` ou `"SemRegistro"` (sem marcação também).
- `valorGlosa` = E ÷ dias do mês × fração (2 casas), null em SemGlosa, sem linha ou com `valoresRestritos`. É só o valor
  do dia: a soma não fecha com a glosa da linha quando há M, N, VT, K < d ou a planilha prevalece (contrato, 09/12).
- `ColaboradorCompetenciaDto.colaborador` `{ id, nome, cpfMascarado, cargo }`, sempre presente (cargo da linha; sem
  linha, o `CargoAtualId`).
- Testes: `AusenciasDiaTests` (puros, uma linha da tabela por teste, soma limpa e com M/N/VT), `AusenciasApiTests`
  (meses 2073, CPFs `CpfFicticio.Gerar("730nn000x")`), restrição em `RestricaoValoresSolloTests` (2030).

## Bloco 3c-B (09/12)

- `AusenciaDiaDto.cobertura.cartao` (`ConsultasAusencias.CartaoDoDia`): página do cartão de QUEM COBRIU que tem o dia;
  sem nenhum com o dia, o primeiro dele (mesma regra do `IndiceCartoes.Pagina`); null sem substituto ou sem cartão.
- `PaginaAnexa.DatasLidas` (jsonb `datas_lidas`, migration `AdicionaDatasLidasPaginaAnexa`) = `PaginaAnexaDto.datasLidas`:
  datas dd/mm/aaaa (também `.` e `-`, ano com 4 dígitos, só datas que existem) do texto das páginas do item
  (`InterpretadorPonto.DatasCompletasNoTexto`), filtradas para o mês da competência (`DatasLidasPaginas`). Gravadas no
  processamento (o item é recriado); só datas, nunca texto. Página imagem = vazio.
- `VinculadorAnexos`, passo 3, em três rodadas: (a) página com data lida do período; (b) data "dd/mm" solta (critério do
  Conferidor); (c) qualquer página livre. Data lida sem ocorrência e página sem texto seguem a regra antiga. O PUT sem
  `datas` (`LigarAoConfirmar`) usa as mesmas datas lidas.
  Limitação aceita (coordenação 09/12): só funciona com PDF de texto; o dia errado se corrige à mão na Conferência do dia.
  Novembro real: 7 de 181 páginas com data completa do mês, 0 sugestões mudaram de dia (a regra "dd/mm" já as acertava).
- Observação para o ofício (`PUT .../planilha/vinculos/{vinculoId}/observacao`, `Domain/Pendencias/ObservacaoOficio.cs`):
  pendência `Manual`, `Esclarecimento`, seção 2, "Linha {n} da planilha", presa ao NÚMERO da linha (`Pendencia.LinhaPlanilha`;
  o vínculo muda de id a cada processamento), sem chave (o reprocessamento não a toca). `colaboradorId` só se a linha está
  `Confirmado`. Ordem: 404 → 400 (vazio ou > 2.000 depois do trim) → 409 (status da competência) → 409 (pendência fora de
  `Aberta`: não edita nem remove). `null` apaga a pendência. Log com linha, ação e tamanho, nunca o texto.
  "Nomes pendentes" (`linhasPlanilhaPendentes`) = Sugerido + SemSugestao SEM observação: no processamento e recalculado no
  último processamento (se teve sucesso) a cada PUT.
- Testes: `ObservacaoOficioApiTests` (meses 2074, CPFs 974.*), `ObservacaoOficioTests`, `VinculadorAnexosTests` (3c-B),
  `TabelaCodigosPontoTests` (datas completas), `AusenciasApiTests` (cartão de quem cobriu).

## Fluxo da preposta (D35, `docs/04`): M1 no branch `feat/m1-preposta`

- O bloco 3c-C e tudo do PDF único estão pausados (branch `feat/3c-c`, sem merge).
- Papéis (`Domain/Enums/Papel.cs`, `Papeis.De`): G → Admin, F e O → Fiscalizacao, Preposta (perfil novo, texto, sem
  migration) → Preposta, L → Leitura, S → Sollo. `UsuarioDto.papel` no login e no `/auth/me`, ao lado do `perfil`.
- Rotas novas usam as políticas `PapelAdmin` (A), `PapelAdminOuPreposta` (A P) e `PapelAdminFiscalizacaoOuPreposta`
  (A F P), montadas a partir dos papéis. L e S ficam fora delas.
- Trava da preposta (`Autenticacao/AcessoPreposta.cs`): a política padrão (o `[Authorize]` da base) barra a preposta
  com 403 em toda rota antiga, menos as das políticas D35 e as marcadas com `[AcessoPreposta]` (`/auth/*`, `GET /contratos`
  e `GET /contratos/{id}`). Download de arquivo: só no item do registro de ausência, e só arquivos de registro.
- Usuário de teste: `preposta@teste.local`. Testes: `PapeisTests`, `AuthTests` (papel e trava).
- Colaboradores ativos (`ColaboradoresAtivosController`; as rotas antigas do docs/02 3.3 continuam): `GET /colaboradores`
  (A F P, lista simples por nome; `?q=` nome, nomes alternativos, matrícula ou dígitos do CPF a partir de 3; `?ativo=`;
  busca pura em `Api/Comum/BuscaColaboradores.cs`), `GET /cargos` (A F P, `{ id, nome }[]` por nome sem acento; na M2 ganhou os valores),
  `POST /colaboradores` (A P; 400 → 422 cargo fora do contrato → 409 `CPF_EXISTENTE`; contrato = o do cargo) e
  `PUT /colaboradores/{id}` (A P; substitui nome, cargo, admissão e desligamento, `null` reativa; matrícula informada vira
  a atual, sem apagar o histórico; CPF não muda). DTO em C# `ColaboradorAtivoDto` (no JSON, o `ColaboradorDto` do docs/04).
  Log com só os nomes dos campos alterados. Testes: `BuscaColaboradoresTests`, `ColaboradoresAtivosApiTests` (CPFs 811nn000k).
- `POST /colaboradores/importar-planilha` (A P, multipart `arquivo`, .xlsx até 20 MB, lido em memória e descartado; usa o
  `LeitorPlanilha`): regra pura em `Infrastructure/Importacao/Cadastro/ImportacaoCadastro.cs`. Acha pela matrícula
  (atual ou antiga), depois pelo nome (`TemNome`); mais de um candidato = ninguém; linha repetida no mesmo colaborador
  vai para o `semCpf`. Atualiza cargo (`Cargo.Corresponde`), matrícula, admissão e demissão; célula vazia não apaga;
  nome não muda; nunca cria nem desliga. `atualizados` = colaboradores com algum campo alterado; `ausentesDaPlanilha` =
  ativos hoje sem linha. 400 (arquivo) → 413 → 422 (layout ou usuário com mais de um contrato). Um LogAcesso por
  colaborador alterado (linha e nomes dos campos). Testes: `ImportacaoCadastroTests`, `ImportacaoColaboradoresApiTests` (CPFs 81401000k).
- Usuários (`UsuariosController`, só `PapelAdmin`): `GET /usuarios` (papéis Admin, Fiscalizacao e Preposta dos contratos
  do admin; Leitura e Sollo ficam fora, inclusive no PUT = 404), `POST /usuarios` (400 → 409 `EMAIL_EXISTENTE`; recebe
  os contratos do admin; perfil por `Papeis.PerfilPadrao`: Admin → Gestor, Fiscalizacao → Fiscal), `PUT /usuarios/{id}`
  (só o que vier muda; mesmo papel não troca o perfil, um Operador continua Operador; 409 `ULTIMO_ADMIN` ao desativar
  ou rebaixar o último admin ativo, `RegraUltimoAdmin`) e `POST /usuarios/{id}/redefinir-senha`. DTO em C#
  `UsuarioAdminDto`; POST e redefinir devolvem os campos do usuário com `senhaTemporaria` no mesmo nível (item 8, 11/12),
  com `Cache-Control: no-store`.
  Senha temporária (`Comum/Senhas.cs`): 14 caracteres sem 0/O/1/l/I, só o hash no banco, nunca no log; liga
  `Usuario.DeveTrocarSenha` (coluna `deve_trocar_senha`, migration `AdicionaDeveTrocarSenhaUsuario`).
  `POST /auth/trocar-senha` (todos os papéis): conta no limite por e-mail do login (429), 400 com a senha atual errada,
  nova com 10 a 128 (sem contar espaços nas pontas) e diferente da atual; 204 e desliga o `deveTrocarSenha`.
  O comando `redefinir-senha` e o seed não ligam o flag. Usuário desativado: o token já emitido vale até expirar.
  `UsuarioDto.deveTrocarSenha` no login e no `/auth/me`. Com ele ligado, `TravaTrocaSenha` (middleware depois da
  autorização, lê o flag do BANCO a cada requisição autenticada) responde 403 `codigo: "TROCA_SENHA_OBRIGATORIA"` em toda
  rota, menos as com `[LiberadaNaTrocaDeSenha]` (`/auth/me`, `/auth/trocar-senha`) e as anônimas. Logout é só do front.
  Testes: `SenhasTests`, `UsuariosApiTests` (e-mails `@usuarios-m1.invalid`, fora do `@teste.local` que o `SeedTests` conta;
  nunca trocar a senha dos usuários do seed).
- Registro de ausência (`Domain/Ausencias/RegistroAusencia.cs`, entidade própria, tabela `registro_ausencia`, migration
  `AdicionaRegistroAusencia`; `RegistrosAusenciaController`): `GET /registros-ausencia` (A F P; `?mes` pela data de início,
  `?colaboradorId`, `?tipo`, `?status`; lista simples), `POST` (A P, multipart: `colaboradorId`, `dataInicio`/`dataFim`
  AAAA-MM-DD, `fracao` "1"/"0.5" lido à mão (o binder usa a cultura do servidor), `tipoDocumento`, `houveCobertura`,
  `substitutoId`, `observacao` (até 1.000; a coluna tem 2.000, `TamanhoColunaObservacao`, para baixar o limite sem
  migration), `arquivos` (até 5) e `arquivoDispensa`; PDF/JPG/PNG até 100 MB (17/12; era 10), assinatura conferida; outro campo de arquivo,
  ou mais de um `arquivoDispensa`, dá 400 em vez de ser ignorado), `PUT /{id}` (mesmos campos + `removerArquivoIds`,
  que tira documentos E o e-mail de dispensa (item 12, 11/12); `arquivos` acrescenta, `arquivoDispensa` substitui,
  cobertura tira a dispensa; o colaborador não muda) e `DELETE /{id}` (lógica, com os arquivos).
  `colaborador.cargo` no DTO é só o nome (string).
  Ordem: 404 → 409 `STATUS_INVALIDO` (PUT só Registrado/Devolvido, DELETE só Registrado) → 400
  (`RegrasRegistroAusencia.Validar`) → 413 → 422 (colaborador ou substituto inexistente, de outro contrato ou desligado
  antes do fim do período) → 409 `SOBREPOSICAO` (+ `registroId`) só se a soma das frações de algum dia passar de 1
  (`RegrasRegistroAusencia.Excede`, item 15: dois meios períodos no mesmo dia passam; `SELECT ... FOR UPDATE` no
  colaborador contra clique duplo). `acoesPermitidas` = `RegrasRegistroAusencia.AcoesPermitidas`
  (A P; F só lê). Na M1 o status fica Registrado (confirmar e devolver chegam depois).
  Arquivos = `ArquivoImportado` sem competência, com `RegistroAusenciaId` (FK do lado do arquivo, sem ciclo para a
  `CopiaDados`), caminho `{contratoId}/registros-ausencia/{registroId}/{arquivoId}.{ext}`; a dispensa é o de
  `TipoAnexo.EmailDispensa` (nenhum tipo de documento usa esse). `cobertura` com `ConversorCoberturaRegistro`
  (`{houve:true,substituto}` ou `{houve:false,dispensa}`). Download: arquivo de registro só para A F P (L e S = 403);
  a preposta baixa só esses (arquivo de competência = 403; inexistente = 404 para todos). Log só com contagens.
  Testes: `RegistroAusenciaTests`, `RegistrosAusenciaApiTests` (datas em 2075, competência 2075-09, CPFs 815nn000k).

## M2 (docs/04 seção 4-B): branch `feat/m2-pacote`

- Valores por cargo (`CargosContratoController`): `Cargo.ValorPostoContrato` e `RemuneracaoContrato` (colunas
  `valor_posto_contrato` e `remuneracao_contrato`, anuláveis, migration `AdicionaValoresContratoCargo`), sem vigência e
  independentes do histórico `ValorCargo` (fluxo antigo). `GET /cargos` (A F P) devolve `{ id, nome, valorPosto, remuneracao }`
  (C# `CargoValoresDto`), valores só para Admin e Fiscalização (`VeValores`), null para a Preposta. `PUT /cargos/{id}/valores`
  (só A): 404 → 400 (faltando, zero ou negativo); log com anterior e novo. Nenhum valor em seed nem teste (só fictícios).
  Testes: `CadastrosTests`, `ValoresCargoApiTests` (usa o último cargo da lista).
- Importação ATIVOS (`POST /colaboradores/importar-ativos`, A P, mesma validação de upload da `importar-planilha`):
  `LeitorAtivos` acha a aba `ATIVOS` (sem maiúsculas) e o cabeçalho (nas 20 primeiras linhas) pelos títulos `MAT`, `NOME`,
  `CARGO`, `ADMISSÃO`, `CPF` (sem acento, maiúsculas e espaços), em qualquer ordem. **A coluna `SALARIO` nunca é lida**:
  `LinhaAtivos` não tem campo para ela. CPF numérico volta com os zeros. Regra pura em `ImportacaoAtivos`, ordem por linha:
  `CPF_INVALIDO` (vazio ou inválido) → `LINHA_REPETIDA` (vale a primeira) → `CARGO_DESCONHECIDO` (`Cargo.Corresponde`) →
  `ADMISSAO_INVALIDA` (ilegível; ou vazia num novo) → `NOME_INVALIDO` (novo sem nome ou > 200). Existente (pelos dígitos
  do CPF): matrícula, cargo, admissão (vazio não apaga; admissão depois do desligamento fica como estava); nunca nome nem
  status. Ausentes = ativos hoje sem linha com CPF válido (`{ id, nome, matricula }`, 14/12). Resposta sem CPF; as
  rejeitadas sem nome. Códigos fixados em 14/12: não crie outros sem avisar. 422 (aba, colunas, mais de um
  contrato); 409 se o índice do CPF barrar (nada gravado). Log por colaborador (`linhaPlanilha`, `operacao`, campos).
  Testes: `LeitorAtivosTests`, `ImportacaoAtivosTests` (puros), `ImportacaoAtivosApiTests` (CPFs 817nn000k; o teste do
  salário varre as linhas inteiras de `colaborador`, `log_acesso`, `cargo` e `valor_cargo`).
- Pacote do dia 28 (`PacoteDia28Controller`, A F P, `?mes=AAAA-MM` obrigatório, senão 400): `GET /pacote-dia-28` (prévia;
  `colaboradorNome` e `substitutoNome` desde 14/12), `/relatorio.xlsx` e `/atestados.pdf` (arquivo direto na resposta,
  `Content-Disposition` com `filename` e `filename*=UTF-8''` `pacote-dia-28-AAAA-MM-*.{xlsx,pdf}`, `Cache-Control: no-store`;
  o CORS expõe `Content-Disposition`). Cada chamada válida loga só `{ mes, totalRegistros }`, nunca nomes.
  Regra pura em `Infrastructure/Pacote/PacoteDia28.cs`: entram os não excluídos que cruzam o mês, `Registrado` ou
  `Confirmado`; ordem nome sem acento, início. `Dias` = dias ÚTEIS (seg a sex) do período dentro do mês × fração
  (14/12; `Contagem = Uteis`, `Corridos` continua na função; feriados ainda não). Datas de lançamento = as do registro
  inteiro. Matrícula e cargo = os atuais. `GET /registros-ausencia?semDocumento=true` (atalho do alerta): sem documento
  (a dispensa não conta) e, com `mes`, a regra do pacote em vez da data de início, para bater com o `semDocumento` da prévia.
  Railway: requisição sem bytes por 5 min é fechada (até 15 min com dados fluindo); o PDF só começa a sair depois de
  gerado, e o cancelamento (`RequestAborted`) apaga o temporário.
  `RelatorioPacoteExcel` (ClosedXML, Q36): cabeçalho na linha 4, datas como data do Excel, matrícula como texto,
  cobertura = período do registro, `Diferença salarial` vazia. `PdfAtestadosPacote` (PdfPig `PdfDocumentBuilder`
  gravando num temporário `DeleteOnClose` por um fluxo só de escrita, sem posicionamento, que conta os bytes): rosto por
  registro (aviso "sem documento anexado"), PDFs copiados página a página (um aberto por vez; não posicionável vai para
  temporário), JPG/PNG numa página A4; documento ausente ou ilegível = página de aviso. A dispensa (`EmailDispensa`) nunca
  entra. **Nunca chame `PdfDocumentBuilder.Build()`**: recusa saída sem posicionamento e, com ela, leria o PDF inteiro de
  volta para a memória; o `Dispose` termina o documento (em erro, a saída passa a descartar, para a exceção original
  não ser trocada). Teto 300 MB (`LimitePdf`): 413 antes (soma dos documentos) ou durante (`PacoteGrandeDemaisException`). Fonte
  padrão do PDF: linha que não codifica sai sem acento.
  Testes: `PacoteDia28Tests` (puros, com `ArquivosFicticios`: PDF, PNG válido e cabeçalho de JPG gerados no teste),
  `PacoteDia28ApiTests` (maio de 2076, CPFs 818nn000k).

## M2b (docs/04 seção 4-C): branch `feat/m2b-cobertura`

- Cobertura por quem não está na lista: `substitutoNome` (até 120) e `substitutoFuncao` (até 80, só com o nome) no POST e
  no PUT de `/registros-ausencia`, exclusivos com `substitutoId` (`RegrasRegistroAusencia.Validar`: cobertura sem nenhum
  dos dois → 400 em `substitutoId`; os dois juntos → 400 em `substitutoNome`). Colunas `substituto_nome` (200) e
  `substituto_funcao` (120), anuláveis (migration `AdicionaSubstitutoExternoRegistroAusencia`); o registro só guarda o
  externo com cobertura e sem `substitutoId`. Quem cobriu de fora não passa pelo 422 do cadastro.
  `cobertura.substitutoExterno` `{ nome, funcao }` só no JSON do `houve: true` (o do `houve: false` não mudou).
  Pacote do dia 28: `NomeSubstituto` = colaborador ou o nome digitado, sem id nem matrícula. O nome nunca vai para log
  (o log leva só `substitutoExterno: true/false`). Testes: `RegistroAusenciaTests`, `RegistrosAusenciaApiTests`
  (dezembro de 2075, colaboradores 9-x), `PacoteDia28Tests`.
- Ponto da cobertura (`arquivoPontoCobertura`, passo 2): `ArquivoImportado` do registro com `PontoCobertura = true`
  (coluna `ponto_cobertura`, migration `AdicionaPontoCoberturaArquivo`; `TipoAnexo` = `Outro`, porque o enum é da docs/02).
  Um por registro, só com cobertura (senão 400), mesmas extensões, 100 MB (17/12) e assinatura dos anexos; no PUT, o novo
  substitui o anterior, `removerArquivoIds` o aceita e tirar a cobertura o remove (como a dispensa com cobertura).
  Fica FORA de `arquivos`, do limite de 5 documentos, do `semDocumento` (lista e prévia) e do PDF do dia 28.
  `cobertura.arquivoPonto` (`ArquivoRegistroDto`) só no `houve: true`. Prévia: `pontoCoberturaPendente` = cobertura sem
  ponto. Download e acesso iguais aos demais arquivos do registro. Teste: `Ponto_da_cobertura` (colaboradores 10-x).

## M3-a (docs/04 seção 4-D): branch `feat/m3a-ponto`

- Excel do ponto de todos os colaboradores do mês (Q37). Entidades em `Domain/PontoExcel/`: `ImportacaoPonto`
  (mês = 1º dia, `dataCorte`, SHA-256, contagens; o arquivo NÃO é guardado) e `DiaPontoExcel` (não confundir com o
  `DiaPonto` do PDF): batidas e durações em minutos, `CargaTexto` e `Observacao` brutos (só sem espaços nas pontas;
  colunas `text`, sem limite), `ImportacaoId` de quem gravou. Índice único (colaborador, data) =
  `IndicesUnicos.DiaPontoExcel` (corrida = 409). Migration `AdicionaPontoExcel`.
- `LeitorPontoExcel` (puro): primeira aba, cabeçalho nas 20 primeiras linhas pelos títulos normalizados
  (`LeitorAtivos.NormalizarTitulo`); faltando `Colaborador`, `Matrícula`, `Competência` ou `Carga` → 400. Pula linha em
  branco e cabeçalho repetido. Data: texto dd/mm/aaaa ou do Excel. Hora: `hh:mm` com sinal, fração do dia, célula de
  hora. `Carga` que não é hora vira `CargaTexto`; outra coluna de hora ilegível marca a linha.
- `ImportacaoPontoExcel` (puro): vínculo pela matrícula (`ChaveMatricula`: só dígitos sem zeros à esquerda) e depois
  pelo nome (`TemNome`); ambíguo = não vinculado; `naoVinculados` sem repetição; rejeições `DATA_INVALIDA` →
  `DATA_FORA_DO_MES` → `HORA_INVALIDA` → `DIA_REPETIDO` (as duas primeiras do meio são do contrato; `DATA_INVALIDA` e
  `HORA_INVALIDA` foram propostas no passo 0). `dataCorte` = maior data aceita com batida.
- `POST /ponto/importar` (A P, `PontoController`): 400 (mes, arquivo, colunas) → 413 → 422 (mais de um contrato,
  `LerPlanilhaEnviadaAsync` da base) → 409. Numa transação: `ExecuteDelete` dos dias do mês dos colaboradores com dia
  aceito, `AddRange` e um `SaveChanges` (lote). Log só `{ mes, colaboradores, dias }`.
- Testes: `LeitorPontoExcelTests`, `ImportacaoPontoExcelTests` (puros, `PlanilhaPonto` gera o .xlsx),
  `PontoImportacaoApiTests` (meses 2078, CPFs `820nn000k`).
- `situacao` (passo 2, `ClassificacaoDiaPonto`, puro, em `Domain/PontoExcel/`), gravada em `DiaPontoExcel.Situacao`,
  na ordem: `Carga` em texto com tradução (Folga → `Folga`; Ignorar → segue; outros → `Ocorrencia`) → texto sem
  tradução → `OcorrenciaNaoReconhecida` → com batida: pares completos `Trabalhado`, senão `BatidaIncompleta` (o dia da
  exportação, só com a entrada, também) → sem batida com observação → `Ocorrencia` → até a `dataCorte` da importação
  que gravou o dia `SemBatida`, depois (ou sem `dataCorte`) `Futuro`.
- Traduções (`TraducaoOcorrenciaPonto`, por contrato, `Chave` = `TextoNormalizado.Normalizar`, índice único
  `IndicesUnicos.TraducaoOcorrenciaPonto`): seed só em contrato sem nenhuma ("Folga Escala" → Folga; também no seed de
  produção). `GET /ponto/traducoes?mes=` (A F, `PapelAdminOuFiscalizacao`; 400 só com mês inválido) = `{ traducoes,
  naoReconhecidas }` (dias em `OcorrenciaNaoReconhecida` do mês; sem `mes`, de todos os meses). `PUT` (só A) recebe um
  ARRAY PURO e responde 204 (docs/04, formato de 14/12), substitui tudo e recalcula só os dias com `CargaTexto`;
  400 por item (`[i].texto`/`[i].tipo`; tipo ausente nunca vira Folga; repetido depois de normalizar), log só
  `{ traducoes, diasReclassificados }`. Importação e PUT travam a linha do contrato (`FOR UPDATE`).
  `ImportacaoPonto.NaoReconhecidas` é o retrato da hora da importação. Testes: `ClassificacaoDiaPontoTests`,
  `PontoTraducoesApiTests` (2078-06/07, CPFs `8203n000k`; restaura a tabela no `finally`).
- Leituras (passo 3, A F P, `mes` obrigatório, contratos do usuário): `GET /ponto/importacoes?mes=` (histórico,
  `importadoPor` = nome do usuário, mais recente primeiro; sem auditoria: não tem dado de colaborador),
  `GET /ponto/resumo?mes=` (um por colaborador com dia no mês, por nome sem acento; contadores de
  `ConsultaPontoExcel.Contar`, `Futuro` sem contador, saldo somado) e `GET /ponto?mes=&colaboradorId=` (400 → 404; dias
  por data; batidas "HH:mm"; `normais`/`saldo`/`totalExtra` vazios saem 0 porque o contrato não os tem como `| null`;
  `diaSemana` calculado pela data, DOM a SAB; em C# `DiaPontoExcelDto`, porque `DiaPontoDto` é o do cartão em PDF). Resumo e dias: `[Auditar("Colaborador", RegistrarLeitura = true)]` com
  só `{ mes, colaboradores, dias }` (dias leva o id do colaborador). Testes: `ConsultaPontoExcelTests`,
  `PontoConsultasApiTests` (2078-08 e 2078-10, CPFs `8204n000k`).
- **4-D bis (arquivo real de novembro, branch `feat/m3a-bis`)** substitui o que divergir acima. Passo 1 (leitura):
  27 colunas (`Entrada3`/`Saída3` opcionais e guardadas; `PlanilhaPonto` gera as 27, `SemTerceiroPar` = Q37); texto
  vazio e o texto `''` = célula vazia (`LeitorPontoExcel.TextoDe`); `hh:mm*` vale a hora e `*` sozinho vale vazio, os
  dois ligam `DiaPontoExcel.BatidaEditada` (nunca `HORA_INVALIDA` por causa do `*`; `SepararMarcaEditada`); matrícula
  com menos de 3 caracteres (`0`, `1`) não vincula, só o nome (`ImportacaoPontoExcel.VinculaPelaMatricula`); `Jornada`
  por dia. `DiaPontoExcelDto.batidaEditada` (regra 9); `entrada3`/`saida3` no DTO como "HH:mm" ou null (item 12, 15/12). Teste de integração em 2078-11
  (CPFs `82005000k`).
  Passo 2 (situação, substitui a ordem do passo 2 da M3-a): a tabela vale para `Carga` E `Observações`; tipos novos
  `Comparecimento` e `Compensacao`; situação nova `SemJornada` (sem contador no resumo). Ordem em
  `ClassificacaoDiaPonto.Classificar`: observação traduzida (fora Ignorar) → `Ocorrencia`, mesmo com batidas e qualquer
  tipo → observação ou Carga sem tradução → `OcorrenciaNaoReconhecida` → Carga em texto traduzida para tipo de
  ocorrência → `Ocorrencia` → com batida `Trabalhado` ("Folga Escala" e parciais também), `BatidaIncompleta` só com
  entrada aberta (`EntradaAberta`: ímpar ou a última preenchida é entrada) até a `dataCorte` → sem batida: Carga Folga
  ou 0:00 → `Folga`; Carga vazia (ou Ignorar) → `SemJornada`; em horas → `SemBatida`/`Futuro`. Ignorar = célula vazia.
  Não reconhecidas (importação e GET) = TODO texto de Carga ou Observações sem tradução (`TextosSemTraducao`), qualquer
  que seja a situação. O PUT recalcula os dias com Carga em texto OU observação (`ReclassificacaoPonto`, também usado pelo seed).
  Seed = `TraducaoOcorrenciaPonto.Seed` (11 textos) via `FaltandoNoSeed` (15/12): lista vazia recebe tudo; lista
  EXATAMENTE igual à do seed antigo (só "Folga Escala" → Folga, como a produção ficou na M3-a) recebe os 10 que faltam
  e os dias são recalculados; qualquer outra lista é do Admin e não é tocada. O tipo da ocorrência fica para a M3-b.
  Testes: `ClassificacaoDiaPontoTests`, `PontoTraducoesApiTests` (2078-12, CPF `820030002`).
  Passo 3: `-- verificar-ponto <arquivo.xlsx> [AAAA-MM] [--traducoes-padrao] [--mostrar-textos]`
  (`Api/ComandosLocais/ComandoVerificarPonto.cs` + `Importacao/PontoExcel/VerificacaoPonto.cs`). SÓ LEITURA: mesmo leitor
  e mesma regra da rota; colaboradores e traduções do contrato do seed lidos numa transação `READ ONLY` (o Postgres recusa
  escrita); nada é gravado. Saída só com contagens (linhas, colaboradores, vinculados, não vinculados, situações,
  "Folga por Carga 0:00" (Carga 0:00 = Folga, mantida em 15/12), rejeições, não reconhecidas como tamanho + quantidade; o texto só com `--mostrar-textos`). Sem mês, o mais frequente do
  arquivo. `--traducoes-padrao` usa o seed no lugar da tabela. Caminho ABSOLUTO (o `dotnet run` roda na pasta do projeto).
  Com `--launch-profile Producao`, lê o banco de produção (cofre do seed). Testes: `VerificacaoPontoTests` (puros),
  `VerificarPontoApiTests` (confere que nenhuma contagem do banco muda; CPF `820060001`).

## M3-b (docs/04 seção 4-E): branch `feat/m3b`

- Tipo da ocorrência (passo 1): `DiaPontoExcel.OcorrenciaTipo` (coluna `ocorrencia_tipo`) = o tipo da tradução que deu
  `Ocorrencia` (o da observação ou, sem ela, o da Carga), null nas outras situações. `ClassificacaoDiaPonto.ClassificarComTipo`
  devolve `ClassificacaoDia(Situacao, OcorrenciaTipo)`; gravado na importação e recalculado pelo `ReclassificacaoPonto`
  (PUT das traduções e seed). `DiaPontoExcelDto.ocorrenciaTipo`.
- Conferência (passo 2), regra pura em `Domain/PontoExcel/ConferenciaDiaPonto.cs`: ponto de falta (`SemBatida`, `Falta`),
  de justificativa (`Atestado`, `Comparecimento`, `Abono`) e de descanso (situação `Folga`; `Folga`, `Feriado`,
  `Compensacao`). Sem registro: falta → `FaltaSemRegistro`, justificativa → `OcorrenciaSemRegistro`, resto → `SemOcorrencia`.
  Com registro: falta, justificativa ou descanso → `Justificada` (descanso: provisório, o atestado de vários dias cobre o fim de
  semana); o resto (trabalhado, futuro, sem jornada, sem o dia no ponto…) → `RegistroSemOcorrenciaNoPonto`. Glosa (Q42):
  `FALTA_SEM_JUSTIFICATIVA`; `ATESTADO_MEDICO` (registro sem cobertura, com ou sem dispensa); `DOIS_COMPARECIMENTOS` (dois
  `Comparecimento`/`Declaracao` de 0,5 sem cobertura); nunca em descanso nem abono; ocorrência sem registro não glosa.
- Montagem em `Infrastructure/Importacao/PontoExcel/ConsultaConferencia.cs` (rotas e comando): lê dias (sem batidas),
  registros não excluídos que cruzam o mês (todos os status; dispensa e ponto da cobertura pelos arquivos) e decisões; cruza em
  memória. Mês sem nenhum dia do ponto = `semPonto` e lista vazia. `GET /conferencia` (A F P, auditado com `{ mes,
  colaboradores, dias }`) e `/conferencia/resumo` (A F P; `totalDias` = dias com resultado ≠ SemOcorrencia).
- Decisão (passo 3): `DecisaoConferencia` (tabela `decisao_conferencia`, única por colaborador + data =
  `IndicesUnicos.DecisaoConferencia`), guarda o `ResultadoNaDecisao`: resultado diferente na leitura = `Pendente`
  (`StatusDecisao`), sem apagar. `PUT /conferencia/decisao` (A F, 204): 400 → 404 (dia fora da conferência) → 409; log com ids,
  status, resultado, `paraOficio` e só o TAMANHO da anotação. Editar um registro (PUT) apaga as decisões dos dias dele
  (período antigo e novo) e o volta a `Registrado`.
- `POST /registros-ausencia/{id}/confirmar` (A F; Registrado/Devolvido → Confirmado) e `/devolver` (A F; `{ motivo }` até
  1.000; Registrado → Devolvido), os dois 204: 404 → 409 `STATUS_INVALIDO` → 400. `MotivoDevolucao`, `ConferidoPorId` e
  `ConferidoEm` no registro; `RegistroAusenciaDto.motivoDevolucao` só enquanto `Devolvido` (null nos outros). Log só com a
  ação e o tamanho do motivo. `acoesPermitidas` (`RegrasRegistroAusencia.AcoesPermitidas(status, podeRegistrar,
  podeConferir)`): A P → Editar/Excluir; A F → `Confirmar` (Registrado, Devolvido) e `Devolver` (Registrado).
- Decisões de 15/12 (docs/04 4-E, itens a–i) aprovaram as regras provisórias acima.
- Passo 4: `-- verificar-conferencia AAAA-MM` (`Api/ComandosLocais/ComandoVerificarConferencia.cs`): só leitura (transação
  `READ ONLY`), contrato do seed, só contagens e o tempo. Com `--launch-profile Producao`, o banco de produção.
- Testes: `ConferenciaDiaPontoTests` (puros, um caso por teste; mês cheio), `ConferenciaApiTests` (2079-03 e 2079-11,
  CPFs `821nn000k` e `8219nnnnn` para o mês cheio, colaboradores já desligados), `ClassificacaoDiaPontoTests`.
- Migration `AdicionaConferenciaPonto`.

## M4 (docs/04 seção 4-F): branch `feat/m4`

- Decisões de 15/12 (docs/04 4-F, itens a–h) aprovaram tudo abaixo; o formato da prévia e dos parâmetros segue os nomes que
  o front supôs (`medicao-sollo-web/src/api/typesMedicaoDoMes.ts`): não renomeie campos sem avisar.
- Parâmetros do mês (`Domain/Medicao/ParametrosMedicaoMes.cs`, tabela `parametros_medicao_mes`, única por contrato e mês =
  `IndicesUnicos.ParametrosMedicaoMes`): `va` (R, por dia; `null` = sem VA) e `vtPorColaborador` (jsonb, V do optante).
  Sem linha = `va: null` e nenhum VT. `GET` e `PUT /medicao/parametros?mes=` (A F P; a preposta informa VA e VT), PUT 204:
  400 (mês, va negativo, item, repetido) → 422 (mais de um contrato; colaborador fora do contrato) → 409. Log só
  `{ mes, va, vts (quantidade), novo }`.
- Cálculo puro em `Infrastructure/Medicao/CalculoMedicaoMes.cs` (testes `tests/.../Medicao/CalculoMedicaoMesTests.cs`, um caso
  por teste): K = D; L = falta que o dia CONFIRMADO geraria sem a cobertura (`Contribuicao`, segue a glosa da 4-E; fração 0,5)
  + dias fora do vínculo (depois da demissão e antes da admissão); O = a parte que a cobertura apaga (L − O =
  glosa da 4-E; dispensa = sem cobertura); **M e N = 0** (correção de 15/12 na 4-F, substitui a regra a: a Sollo não
  desconta atraso nem saída antecipada). O saldo negativo (`MinutosDeFalta`: soma dos `SaldoMinutos` negativos dos dias
  `Trabalhado` do ponto no vínculo, sem extras, sem tolerância, fora os dias com registro de ausência `Confirmado`) fica só
  como informação em `LinhaMedicaoGerada.SaldoNegativoMinutos` (em nenhum DTO): não entra em L, M, N nem P.
  S = seg–sex no vínculo (sem faltas nem feriados); U e W vazios.
  P, Y e provisões pela `CalculadoraMedicao` (arredonda cada valor no fim, provisões sobre Y sem arredondar). Cargo sem
  valor = linha sem valores + aviso `CARGO_SEM_VALOR`. Dias pendentes/devolvidos não contam. Uma linha por colaborador com
  vínculo no mês, por nome sem acento. Avisos: `MES_SEM_PONTO` e `DIAS_PENDENTES` (um só, do mês, primeiro da lista), e por
  colaborador `CARGO_SEM_VALOR`, `SEM_CARGO`, `SEM_MATRICULA`, `SEM_PONTO`, `DIA_DEVOLVIDO`, `PONTO_COBERTURA_PENDENTE`
  (mensagens sem nome).
- `ConsultaMedicao` (banco → cálculo; `CarregarDoSeedAsync` em `READ ONLY` para o comando). `GET /medicao/previa?mes=` (A F,
  auditada com contagens): `{ mes, pendentes, avisos: { codigo, mensagem, colaboradorId }[], postos: { colaborador: { id,
  nome, matricula, cargo }, k, l, m, n, o, p }[], totais: { k, l, m, n, o, p }, diasNoMes, semPonto, podeGerar }`; `p` null
  com cargo sem valor (no total, quando nenhum posto tem valor); sem salário nem valor do posto. `podeGerar` = há ponto e 0 pendentes.
- `GET /medicao/planilha.xlsx?mes=&forcar=true&motivo=` (A F): 400 (mês) → 422 → 403 (forçar sem ser Admin, só com
  bloqueio) → 400 `motivo` (10 a 1.000 caracteres, só ao forçar) → 409 `SEM_PONTO` / `CONFERENCIA_PENDENTE` (+ `pendentes`).
  Cada geração grava `GeracaoMedicao` (quem, quando, SHA-256, linhas, total, pendentes, forçada, motivo); o log leva só
  `motivoTamanho`. `PlanilhaMedicaoExcel`: aba única, A–AD, cabeçalho na linha 1, TOTAL no fim,
  fórmulas vivas (P, T, Y, Z–AD, totais) com ROUND como a calculadora, valores gravados (`EvaluateFormulasBeforeSaving`); o
  `LeitorPlanilha` lê o arquivo gerado. ⚠ Ordem/rótulos de A–D e G–J inferidos: conferir com o cabeçalho que o comparar imprime.
- `-- comparar-medicao AAAA-MM <arquivo-sollo.xlsx> [--faltas-da-sollo]` (`ComandoCompararMedicao` + `ComparacaoMedicao`):
  só leitura; imprime o cabeçalho da Sollo (letra: título), pareamento (matrícula, depois nome), diferenças por coluna,
  a diferença em E por cargo do sistema (linhas, diferentes, soma, E do cargo, faixa de E da Sollo, cargo com outro texto),
  os motivos das linhas só no sistema e só na Sollo (contagens; uma linha pode ter mais de um; o cadastro inteiro do
  contrato vem de `ConsultaMedicao.CadastroDoSeedAsync`, `READ ONLY`, para achar matrícula antiga e desligado) e os avisos
  por código. `--faltas-da-sollo` (`ComFaltasDaSollo`): refaz E, F, P, Y e Z–AD com L, M, N e O da Sollo e E, F, K, V e
  VA do sistema (cargo sem valor fica fora e é contado): isola o erro da fórmula do erro dos dados. Nunca nome ou matrícula.
  Testes: `ComparacaoMedicaoTests` (puros, novembro de 2082) e `PlanilhaMedicaoExcelTests`.
- `GET /medicao/atestados.pdf?mes=` (A F): `CargaPacote.CarregarAsync(..., medicaoFinal: true)` (só `Confirmado`, com a dispensa
  e o ponto de quem cobriu como `ItemPacote.Complementos`, cada um com página separadora), mesmo gerador do dia 28 (título
  "Medição"; não bloqueia por pendentes, e `forcar`/`motivo` que o front mande são ignorados). 413 antes de começar (soma + 64 KB por registro > 300 MB). Para a Railway não derrubar, o PDF vai para a resposta
  enquanto é gerado (`FluxoRepasse` + `AposDocumento`); estouro do teto depois de começar = conexão abortada.
- Testes: `CalculoMedicaoMesTests`, `PlanilhaMedicaoExcelTests` (puros), `PacoteDia28Tests` (PDF final),
  `MedicaoGeradaApiTests` (2081-03, CPFs `822nn0001`; valores fictícios no último cargo). Migration `AdicionaMedicaoGerada`.

## Bloco final (docs/04 seção 4-G): branch `feat/bloco-final`

- Mês × competência: a competência do mês (Rascunho) nasce na primeira escrita do fluxo novo do mês: registro de
  ausência (cada mês que o período cruza), importação do ponto e decisão da conferência
  (`Infrastructure/Pendencias/AtualizacaoPendenciasMes.ObterOuCriarCompetenciaAsync`; corrida pelo índice = relê).
  `GET /painel?mes=` sem competência devolve `competencia: null`.
- Auditoria (T10): `LogAcesso.Acao` = `"{descrição} ({MÉTODO} /{rota})"` (`Auditoria/AcoesLegiveis.cs`, chave = método + template
  do ASP.NET; rota sem descrição fica como antes). Descrição variável só por `FiltroAuditoria.ChaveAcao`, com texto FIXO
  (ex.: medição e fechamento forçados). Nunca nome, CPF, observação, anotação, resposta, justificativa ou motivo (só tamanhos).
  Login = `AcoesLegiveis.Login`. Testes: `AcoesLegiveisTests` (cada chave do mapa é uma rota que existe).
- Pendências do fluxo novo (`RegrasFluxoMensal.Automaticas`, valores novos do `RegraId`): regra pura
  `Pendencias/PendenciasFluxoMensal.Gerar` (conferência do mês + registros) e textos `TextosPendenciaMes` (sem nome).
  Por dia: `OcorrenciaSemRegistro` (qualquer decisão, seção 2); glosas só no dia `Confirmado`: `FaltaSemJustificativa`,
  `AtestadoMedico`, `DoisComparecimentos` (seção 3, `Comprovada`, `glosaSugerida` = (falta − cobertura) × E ÷ D);
  `AnotacaoConferencia` (decisão válida com `paraOficio` e anotação; seção da origem do dia, sem origem 2). Por registro
  (datas do período dentro do mês): `RegistroDevolvido` e `PontoCoberturaPendente` (seção 2). Chave da docs/02 3.8 com as datas.
  `SincronizarAsync` (mês, ou só um colaborador) reconcilia com o `ReconciliadorPendencias` SÓ as automáticas do fluxo
  novo; manuais e fluxo antigo (R01–R30, observações da planilha) não são tocados; competência fechada não muda.
  Chamado DEPOIS de gravar, por `Api/Comum/SincronizacaoPendencias` (falha vai para o log da aplicação, a resposta não
  muda): registro (POST, PUT com o período antigo e o novo, DELETE, confirmar, devolver), decisão da conferência (colaborador)
  e importação do ponto (mês). O PUT das traduções não chama: prévia do ofício, ofício, relatório e fechar sincronizam o
  mês inteiro antes. "Fluxo novo" nas leituras = automáticas + `Manual` sem `LinhaPlanilha` (`ConsultasPainel.DoFluxoNovo`).
- Escrita (A F, `PendenciasController`): `?fluxo=novo|antigo` no GET; `POST /competencias/{id}/pendencias` (manual, docs/02);
  `POST /pendencias/{id}/resposta-sollo` (`{ texto, recebidaEm, origem? }`, Aberta/Respondida → Respondida);
  `/decisao` (`Sanada`, `Mantida`, `AceitaPelaFiscalizacao`; justificativa obrigatória nas duas últimas);
  `/reabrir` (justificativa); `POST /competencias/{id}/pendencias/decisao-lote` (tudo ou nada). Interações com
  `PendenciaInteracao.Tipo` (`Mensagem`, `RespostaSollo`, `Decisao`, `Reabertura`), `RecebidaEm`, `Origem`.
  Competência fechada = 409 `COMPETENCIA_FECHADA`; status = 409 `STATUS_INVALIDO`.
- Painel (`PainelController`, A F, só contagens, sem auditoria): `GET /competencias/{id}/painel` e `GET /painel?mes=`
  (`Comum/ConsultasPainel.cs`). Medição = a última `GeracaoMedicao` (coluna nova `glosa_total`). Ofício/relatório = os
  `SaidaGerada` da competência pelo prefixo do nome (`NomesSaidas`). Glosa total (`MedicaoMes.GlosaTotalOuNulo`,
  `LinhaMedicaoGerada.GlosaValor`) = Σ (L − O) × E ÷ D a 2 casas; também em `totais.glosaTotal` da prévia da medição.
- Saídas (`SaidasController`, A F): `GET /competencias/{id}/oficio/previa`, `POST .../saidas/oficio`
  (`{ prazoRespostaDias? }`, padrão 5, 1 a 60) e `POST .../saidas/relatorio-pendencias`: `MontagemOficio` (puro: só Aberta,
  seções com item, dias da mesma origem e colaborador juntos) e `DocxSaidas` (OpenXml; modelo em `Oficio:Modelo` ou
  `dados-locais/modelos/oficio-modelo.docx`, parágrafo `{{CONTEUDO}}`). Arquivo `SaidaGerada` na competência
  (`oficio-AAAA-MM.docx`, nova versão a cada geração), baixado por `/arquivos/{id}/download`. Log só com contagens e hash.
- Fechar (`POST /competencias/{id}/fechar`, só Admin; `FechamentoMes` + `Competencia.FecharMes`): de Rascunho,
  EmConferencia ou Respondida; bloqueios `SEM_PONTO`, `CONFERENCIA_PENDENTE`, `MEDICAO_NAO_GERADA` → 409
  `FECHAMENTO_BLOQUEADO` (+ `bloqueios`); `{ forcar: true, motivo }` (10 a 1.000) fecha mesmo assim, com o motivo no
  `HistoricoStatusCompetencia` (`forcado`, `motivo`), nunca no log. A máquina de estados antiga não mudou.
- Migration `AdicionaBlocoFinal` (aditiva). Testes: `PendenciasFluxoMensalTests`, `MontagemOficioTests`, `DocxSaidasTests`,
  `FechamentoMesTests`, `AcoesLegiveisTests` (puros) e `BlocoFinalApiTests` (2083-05 e 2083-06, CPFs `823nn0001`).

## Ajustes v2 (docs/04 4-H): branch `feat/ajustes-v2`

- Migration `AdicionaAjustesV2` (aditiva): `cargo.va_dia_contrato`, `colaborador.optante_vt` (padrão false) e `vt_go`,
  `geracao_medicao.valores_usados` e `importacao_ponto.pessoas_nao_vinculadas` (jsonb, padrão `[]`).
- VA por cargo: `Cargo.VaDiaContrato` (o `valor_cargo.va_dia` é o histórico do fluxo antigo, não confundir). O seed
  preenche só se estiver vazio (46,38 e 47,00, de `DadosSeed`). `GET /cargos` devolve `vaDia` (null para a Preposta);
  `PUT /cargos/{id}/valores` aceita `vaDia` (ausente mantém, zero vale = sem VA, negativo 400).
- VT por colaborador: `Colaborador.OptanteVt` e `VtGo` (`DefinirVt`: não optante apaga o valor; optante exige > 0).
  POST e PUT de `/colaboradores` passaram a A F P (`ColaboradoresAtivosController.ValidarVt`): `optanteVt` ausente no
  PUT não mexe no VT; `vtGo` sem `optanteVt` = 400. Log só com os nomes dos campos.
- Medição: VA do cargo e VT do optante (`ColaboradorMedicao.VaDia`/`VtGo`, com precedência sobre os parâmetros antigos);
  `GeracaoMedicao.ValoresUsados` guarda o que cada linha usou. `GET/PUT /medicao/parametros` = `[Obsolete]` + header
  `Deprecation: true`: continuam respondendo e a medição não os lê.
- Painel (`ConsultasPainel.PainelAsync`): uma consulta de contagens (subconsultas escalares), a conferência carregando só
  os dias do ponto que podem dar resultado (`ConsultaConferencia.DiasQuePodemTerResultado`: SemBatida, Ocorrencia ou
  com registro) e as gerações dos 6 meses sem `valores_usados`. Campos do front: `competenciaId`, `status`,
  `valoresRestritos`, `historico`, `etapas.*.aviso`, `oficio.minutaGerada`; `distribuicoes` (glosas por motivo,
  ocorrências do ponto por tipo, registros por tipo, só contagens > 0; total de P dos 6 meses até o do painel).
- `GET /conferencia/colaboradores?mes=&pendentes=` (A F P, auditado): regra pura `ConferenciaPorColaborador`; faixa =
  todos os dias do ponto + os da conferência, por data; contagens (trabalhados, faltas, justificados, glosas, pendentes,
  devolvidos) e saldo (soma da coluna Saldo).
- `GET /alertas?mes=` (A F P, `PapelAdminFiscalizacaoOuPreposta`; Leitura e Sollo = 403, coordenação 17/12; auditado
  com contagens): devolvidos com o motivo, pendências
  `Aberta` da seção 2 do fluxo novo e registros sem documento (regra do `?semDocumento=true&mes=`, sem os devolvidos).
- `GET /medicao/pontos-cobertura.pdf?mes=` (A F): `CargaPacote.CarregarPontosCoberturaAsync` (Registrado/Confirmado
  com cobertura e ponto), rosto próprio (`pontosCobertura: true`), mesmo teto de 300 MB e envio em fluxo do PDF final
  (`MedicaoGeradaController.EnviarPdfAsync`).
- Atualização de colaboradores (regra pura `AtualizacaoColaboradoresPonto`): `semCadastro` = não vinculados das
  importações do mês sem candidato no cadastro de HOJE; `ativosSemPonto` = vínculo no mês e nenhum dia no ponto. No
  `POST /ponto/importar` (campo `atualizacaoColaboradores`) e em `GET /ponto/atualizacao-colaboradores?mes=` (A F P).
  Nada é aplicado sozinho; nome e matrícula só na resposta.
- Testes: `ConferenciaPorColaboradorTests`, `AtualizacaoColaboradoresPontoTests`, `CalculoMedicaoMesTests` (puros),
  `AjustesV2ApiTests` (2084-03 e mês cheio 2084-11, CPFs `824nn0001` e `8249nnnnn`), `MedicaoGeradaApiTests` (VA, VT,
  pontos das coberturas), `ValoresCargoApiTests`, `ColaboradoresAtivosApiTests`, `BlocoFinalApiTests` (painel).

## Pendências (etapa 3a, passo 5)

- Código em `Infrastructure/Conferencia/Regras/`: uma classe pequena por regra (ou grupo), que devolve `PendenciaGerada`;
  `GeradorPendencias` roda todas; `ReconciliadorPendencias` aplica a identidade da docs/02 seção 3.8.
- Texto padrão **sem nome nem CPF** (só datas, linha da planilha, página e valores); datas `dd/MM/yyyy`, números em pt-BR.
- Chave (`ChavePendencia`): `R01|{colaboradorId}|2026-11-03`. Com variante: `R09:a-mais|…|`. Datas na chave só nas regras
  por dia ou período (Q4, `CatalogoRegras.ChaveComDatas`); por colaborador, ficam fora. Variantes: R09 `a-mais` (P) e
  `abaixo` (A); R14 `sem-cartao` e `sem-linha`; R19 `calculo` e `tabela` (A).
- Reprocessar: chave que continua mantém status e interações (conteúdo atualizado; `AtualizadaEm` só se mudou); chave que
  sumiu com `Aberta`/`Respondida` → `ResolvidaPorReprocessamento`; resolvida que volta reabre a mesma linha (conta como
  nova); manuais (chave nula) nunca são tocadas. Contagens em `Processamento.Contagens.Pendencias` (jsonb).
- R01 exclui as datas com dispensa (R03: só glosa) e traz `GlosaSugerida` = E ÷ dias do mês, a 2 casas.
- Documentos (`RegrasDocumento`), por período contínuo (folga ≤ 3 dias, `VinculadorAnexos.Periodos`), só para quem tem
  linha na medição: **só página CONFIRMADA comprova**; com página só sugerida, a pendência sai e o texto diz
  "Há sugestão de página (pág. N) aguardando confirmação na T03." R02 = abono (exige e-mail de dispensa) sem cobertura e
  sem dispensa, só em dia que conta como ausência (Q33, provisório: abono de horas com batidas fica fora; o mesmo filtro
  vale para `SituacaoDocumentos.ExigeDocumento`); R08 = demais documentos exigidos (coberta ou não); R15 = demissão da planilha no mês sem página confirmada
  como TRCT. R04 (08/12) = **uma por colaborador** com a lista de datas (chave sem datas): basta UMA página confirmada como
  `AcordoCompensacao` do colaborador na competência (`AnexoResumo` leva dono e tipo).
- Cartão (`RegrasCartao`, só quem tem linha): R11 = saldo do mês do rodapé ≠ 0 (Q11, D12); R13 = cartão sem assinatura.
  R12 (v0.8, `AnaliseBatidas`) = par entrada → saída ACIMA de `limiteJornadaContinuaMinutos` (360) + `toleranciaJornadaContinuaMinutos`
  (Q34, provisório, 10; gravados sem o campo leem 10; no código puro o padrão é 0 e o processamento passa o do contrato), em qualquer jornada,
  uma por dia, com a data e as batidas no texto, `Advertencia` a partir da 3ª no mês (Q15). Exatamente 6 h não é R12, nem
  com carga de 8 h (falta de horas é R11). R30 (aviso) = número ímpar, fora de ordem ou repetida no mesmo minuto; dia com
  batida fora de ordem não entra na R12; a repetida conta uma vez; ímpar deixa a última sem par.
- R14 "sem-cartao" (v0.8, 08/12): não sai para quem foi demitido no 1º dia útil da competência ou antes
  (`RegraR14.SemDiaUtilTrabalhado`, com `CalendarioCompetencia.PrimeiroDiaUtil`, feriados incluídos; a demissão vem da linha).
  Quem saiu no 2º dia útil ou depois continua com a R14.
- R16 (A): diz QUAIS campos divergem (nome, admissão, cargo, matrícula), nunca os valores. R07 (seção 1, por substituto):
  escolaridade inferior à do cargo da linha do titular, só em cobertura efetiva (Q9). Escolaridade do substituto (08/12) = a
  MAIOR entre o cadastro e a exigida pelo cargo dele (linha na medição; senão `CargoAtualId`): sem cadastro, presume-se a
  do próprio cargo, e o cadastro (padrão Médio) só pesa quando informa mais.
- R10 não gera pendência própria: meio período com batida não é ausência (nada); dois meios períodos ou meio período sem
  batida (Q24, Q27.2) já viram dia de ausência no `AvaliadorDias` e caem na R01; o atestado sai na R08.
- Seção do ofício pelo mapa da seção 3.8 (08/12): R14 na seção 2; avisos R16, R19 e R20 também 2 (só entram no ofício
  promovidos a pendência manual). O ofício leva só severidade Pendência.
- Natureza (v0.8, D32): `CatalogoRegras.NaturezaPadrao` segue a tabela da seção 3.8; a regra só a define caso a caso
  (`NaturezaDefinida`) na R07: `Comprovada` só com escolaridade CADASTRADA acima de Médio; presumida ou Médio = `Indicio`.
- Evidências (v0.8): as regras devolvem `PaginaEvidencia` (página + descrição sem nome, "Cartão de ponto, dia 14/11"),
  com a página do cartão pelo `IndiceCartoes` (o cartão que tem o dia); o reconciliador grava `EvidenciaPendencia` com
  o id do PDF do processamento (único, Q31). Regras da planilha (R09, R19, R14 sem-cartao, R15) vêm com a lista vazia.
  Natureza e evidências são conteúdo da regra: o reprocessamento as atualiza.

## IMR (etapa 3a, passo 6)

- `Infrastructure/Conferencia/Imr/CalculadoraImr.cs`, puro. Indicadores automáticos: Cobertura (R01, por dia), GestaoJornada
  (R11, por colaborador), ControlePonto (R13 e R14, por funcionário: quem tem as duas conta uma vez), QualificacaoTecnica (R07).
  Os outros são manuais (PUT da etapa 4) ou da 3b. Peso por indicador em `imrPontos`; faixa em `imrFaixas` (C06, índice 0 a 8).
- Contam só pendências (não avisos) com status Aberta, Respondida ou Mantida.
- Q30 (resolvida, Mayra): GestaoJornada só pontua com a R11 `Mantida`; Aberta e Respondida vão para `OcorrenciasPossiveis`
  (item) e `PontosPossiveis` (total), fora do subtotal e da faixa.
- O processamento grava `Pendencia.IndicadorImr`/`PontosImr` e refaz no lugar um `ItemImr` por indicador automático
  (mesmo com zero ocorrências); itens manuais nunca são tocados.
- Base do desconto (Q18-bis, provisória): `imrSobreFaturaPosGlosa` → soma de P + VA; senão E + VA. Desconto a 2 casas.

## Leituras (etapa 3a, passo 7)

- Montagem em `Api/Comum/Consultas*.cs` (controllers só fazem 404, 403 e chamam): `ConsultasMedicao` (totais, por cargo,
  por regra, IMR), `ConsultasLinhasMedicao` (linhas: monta tudo em memória, `Filtrar` e `Ordenar` são puros),
  `ConsultasPendencias` (`ParaDtoAsync`, em lote) e `ConsultasColaboradorCompetencia` (T06).
- Totais: valor cheio = Σ E, faturável = Σ P, glosa = Σ (E − P), sem VA; sem linhas = null ("não processada").
  `porRegra`: pendências e avisos Aberta, Respondida ou Mantida; glosa = Σ `glosaSugerida`.
- GET /imr: itens gravados na ordem do enum + `CalculadoraImr.Calcular`. Sollo segue a D24 (403 só com a restrição ligada).
- Semáforo (`Semaforo`, ordem Verde < Amarelo < Vermelho): vermelho = pendência Aberta/Respondida; amarelo = só avisos.
  `ajustada` = AjusteManual não revertido (registros de reversão, `ReverteAjusteId`, ficam fora).
- Sollo restrita: além dos campos null, `?comGlosa=true` e `?sort=glosa|totalPosto` na medição dão 403.
- T06 (decisões de 08/12): cartão sem linha na planilha (R14) → 200 com `linha: null`; 404 só sem linha e sem cartão.
  Rodapé ilegível (falta dias trabalhados, saldo ou faltas) → `rodape: null`, nunca zero (D2). `OcorrenciaDto.anexoId`
  = ArquivoDto avulso (hoje sempre null: a Ocorrencia ainda não guarda esse vínculo); `paginaAnexaId` = página do PDF
  único. `paginasAnexas` vazia para quem não pode vê-las (regra 10). `AjusteManualDto.campo` em camelCase (docs/02 3.9).
- Testes: meses 2094/2097 (`MedicaoImrApiTests`), 2095 (`PendenciasApiTests`), 2098 (`ColaboradorCompetenciaApiTests`);
  CPFs 103.*, 105.*, 107.*; restrição em `RestricaoValoresSolloTests` (2036, 2039; CPF 104.* derivado do mês).

## Convenções de código

- Ids: `Guid.CreateVersion7()` gerado no código; o EF está com `ValueGenerated.Never` (ver `ConvencoesModelo`).
- Tabelas e colunas em `snake_case` por convenção própria (`ConvencoesModelo`), sem pacote externo.
- Enums gravados como texto no banco.
- Value objects (parâmetros, requisitos, qualificações, batidas) em `jsonb` (`JsonbExtensions.ComoJsonb`).
- `DateTimeOffset` sempre em UTC (o Npgsql exige). Datas "de calendário" com `DateOnly`; "hoje" é em Brasília (`Datas.HojeEmBrasilia`).
- `TimeProvider` injetado em vez de `DateTime.Now`, para os testes controlarem o tempo.
- Testes: xUnit + Shouldly. Integração na coleção `[Collection(ColecaoApi.Nome)]`.

## Ficou para depois (decidido na etapa 1)

- **Feriados no `Dias` do pacote do dia 28 (docs/04 4-B, 14/12):** hoje conta segunda a sexta; descontar feriados na M3,
  com o calendário do ponto (`PacoteDia28.Dias`).

- **Pendência de segurança (coordenação 11/12, item 11 da M1): usuário desativado continua com o token já emitido até
  expirar.** Aceito por ora. Hoje, para derrubar na hora, só trocando `Jwt__Chave` (todos entram de novo).
- **Auditar login falho e acesso negado (403).** Hoje só ações autenticadas e autorizadas geram `LogAcesso`
  (o login bem-sucedido é gravado pelo próprio `AuthController`).
- **Controle de concorrência** (token de concorrência, p. ex. `xmin` do Postgres) em `Competencia` e `Pendencia`,
  para duas pessoas não decidirem sobre o mesmo item ao mesmo tempo.
- **Escolaridade "não informada" × "Médio"** (etapa 3c, coordenação 08/12): `QualificacoesColaborador.Escolaridade`
  tem padrão Médio, então o cadastro não distingue as duas. Enquanto isso, a R07 com Médio no cadastro fica `Indicio`.
  Quando o cadastro ganhar o "não informado", rever `RegraR07.Natureza` e `EscolaridadeDe`.

## Roadmap (docs/02 seção 8)

1. ✅ Fundação: solução, entidades, migrations, seed, JWT, LogAcesso, `restringirValoresSollo` (D24)
2. ✅ Parser do PDF de ponto (PdfPig), importador da planilha, vínculos, `processar` (passos 1 a 3 da seção 3.6), `enviar` e `iniciar-conferencia`
3. Cálculos C01–C06 e regras R01–R18, com o gabarito do Ofício 33
4. Pendências, interações, decisões, ajustes, **POST de transição** (a máquina já está pronta e testada)
5. Saídas (docx/xlsx) e IMR
6. Deploy (Railway + Supabase)
