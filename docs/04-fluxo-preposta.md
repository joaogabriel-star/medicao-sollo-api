# 04 · Fluxo da preposta (D35, 10/12/2026)

Este documento substitui a divisão em fases do `docs/01` (seção 1.1) e a importação do PDF único como entrada principal. O que continua valendo do `docs/01` e do `docs/02`: regras R01–R30, cálculos C01–C06, IMR, pendências, ofício, Conferência do dia, ausências por dia, login e auditoria.

## 1. O fluxo

1. O funcionário homologa o atestado na empresa terceirizada (não é a Sollo) e o entrega à **preposta (RH)**, que trabalha no prédio.
2. A preposta escaneia e **registra no sistema no mesmo dia**: colaborador, data ou período, tipo do documento, arquivo e a cobertura (teve ou não; quem cobriu) ou o **e-mail da chefia** dispensando a cobertura.
3. **Todo dia 28**, o sistema gera o **pacote do mês** para o DP da Sollo: o PDF com todos os atestados e o relatório em Excel (modelo: planilha "Ausências"). O DP usa esse pacote para descontar VA e VT.
4. **No fechamento do mês**, a preposta sobe o **Excel do ponto** (exportado do Tirvu). O sistema cruza as faltas do ponto com os registros.
5. A **fiscalização confirma** os atestados e as regras na Conferência do dia. Recorrência ou problema: anota (vai ao ofício). Falta documento: a preposta anexa pelo sistema.
6. Depois de tudo confirmado, o sistema **gera a planilha de medição** (layout da Sollo, colunas A–AD, D18) e o PDF dos atestados confirmados. A fiscalização envia para o pagamento.

**Fase futura única:** API do Tirvu no lugar do Excel do ponto.

## 2. Perfis

| Perfil | Quem | Pode |
|---|---|---|
| **Admin** | João Gabriel | Tudo, inclusive usuários, cadastros, parâmetros e auditoria |
| **Fiscalização** | Equipe COSEG | Ver tudo, confirmar ou devolver registros, anotar para o ofício, gerar a medição |
| **Preposta** | RH no prédio | Colaboradores ativos, registrar e corrigir ausências, subir o Excel do ponto, gerar o pacote do dia 28 |

A Sollo fica sem acesso por enquanto. Os perfis antigos (O F G L S) são mapeados pelo backend: G → Admin, F e O → Fiscalização, Preposta (novo) → Preposta, L continua só leitura, S sem acesso às rotas novas.

**Campo `papel` (10/12):** o login e o `GET /auth/me` passam a devolver, **além** do `perfil` atual (que não muda, para o front publicado não quebrar), `papel: "Admin" | "Fiscalizacao" | "Preposta" | "Leitura" | "Sollo"`, derivado do perfil pelo mapeamento acima. **O menu e as telas novas usam `papel`.**

## 3. Entregas

| Entrega | Data | Conteúdo |
|---|---|---|
| **M1** | 21/12, no ambiente atual (Vercel + Railway, D33) | Perfis; colaboradores ativos (importação inicial pela planilha de medição de novembro; admissão e desligamento à mão); **registro de ausência** (seção 4) |
| **M2** | 28/12 | Pacote do dia 28: PDF dos atestados e relatório em Excel ("Planilha Ausências", Q36); importação ATIVOS (sem salário); valores por cargo (seção 4-B) |
| **M3** | ~05/01 | Excel do ponto (layout a definir); cruzamento ponto × registros; Conferência do dia; confirmação; anotações para o ofício |
| **M4** | ~08/01 | Planilha de medição gerada (A–AD) e PDF dos atestados confirmados |

Ajustes pequenos entram junto. Tudo o que é do PDF único está pausado.

**Onde roda (10/12):** tudo sobe no ambiente atual (Vercel + Railway + Supabase), que serve para acompanhar as novidades. O pedido da VM à TI fica para **quando quase tudo estiver pronto** (seção 5). Se a preposta começar a usar antes disso, os dados passam para a VM com o `exportar-dados` que já existe.

## 4. Contrato da M1 (a API sobe antes; o front começa com mocks)

### Colaboradores ativos

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/colaboradores?q=&ativo=` | A F P | Lista e busca por nome, CPF ou matrícula |
| POST | `/colaboradores/importar-planilha` | A P | `multipart`, a planilha de medição (layout D18, que **não tem CPF**). **Atualiza** quem já existe (achado pela matrícula e, sem ela, pelo nome): cargo e matrícula, admissão e demissão. Quem não existe **não é criado**: entra no resumo como `semCpf` ("admitir à mão"). Resposta: `{ atualizados, semCpf: { linha, nomeNaPlanilha, matricula, cargo }[], ausentesDaPlanilha: ColaboradorDto[] }`. Os ausentes são só sugestões para desligar; **o sistema nunca desliga ninguém sozinho** |
| GET | `/cargos` | A F P | `{ id, nome }[]`, para a admissão |
| POST | `/colaboradores` | A P | Admissão à mão: `{ nome, cpf, matricula, cargoId, admissao }`. 400 CPF inválido; 409 CPF existente |
| PUT | `/colaboradores/{id}` | A P | Dados, cargo e `desligamento: data \| null` |

### Registro de ausência

```ts
type TipoDocumentoAusencia = "AtestadoMedico" | "Comparecimento" | "Acompanhamento" | "Declaracao" | "Outro";
type StatusRegistro = "Registrado" | "Confirmado" | "Devolvido";   // Confirmado e Devolvido chegam na M3

interface RegistroAusenciaDto {
  id: string;
  colaborador: { id: string; nome: string; matricula: string | null; cargo: string | null };
  dataInicio: string; dataFim: string;          // um dia: as duas iguais
  fracao: 1 | 0.5;                               // meio período só quando dataInicio = dataFim
  tipoDocumento: TipoDocumentoAusencia;
  arquivos: { id: string; nome: string; tamanho: number }[];        // o atestado escaneado (1 ou mais)
  cobertura: { houve: true; substituto: { id: string; nome: string } }
           | { houve: false; dispensa: { arquivoId: string } | null }; // e-mail da chefia
  observacao: string | null;
  status: StatusRegistro;
  acoesPermitidas: ("Editar" | "Excluir")[];     // o servidor decide (status + papel); o front só mostra os botões
  registradoPor: string; registradoEm: string;
}

interface ColaboradorDto {
  id: string; nome: string; cpfMascarado: string; matricula: string | null;
  cargo: { id: string; nome: string } | null;
  admissao: string | null; desligamento: string | null; ativo: boolean;
}
```

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/registros-ausencia?mes=AAAA-MM&colaboradorId=&tipo=&status=` | A F P | Lista do mês (pelo `dataInicio`) |
| POST | `/registros-ausencia` | A P | `multipart`: os campos do DTO e os arquivos (PDF, JPG ou PNG, 10 MB cada). **400** datas invertidas, meio período com mais de um dia, cobertura sem substituto, substituto igual ao titular. **409** se já existe registro do mesmo colaborador sobrepondo as datas. **422** colaborador desligado antes da data |
| PUT | `/registros-ausencia/{id}` | A P | Corrige. Só com status `Registrado` ou `Devolvido` (senão 409) |
| DELETE | `/registros-ausencia/{id}` | A P | Só com status `Registrado` |
| GET | `/arquivos/{id}/download` | A F P | Já existe |

**Campos do `multipart`** (`POST` e `PUT`, fixados em 11/12; textos como campos de formulário, datas `AAAA-MM-DD`, booleanos `true`/`false`):

| Campo | Tipo | Obs. |
|---|---|---|
| `colaboradorId` | texto | obrigatório no `POST`; não muda no `PUT` |
| `dataInicio`, `dataFim` | texto | obrigatórios |
| `fracao` | `1` ou `0.5` | |
| `tipoDocumento` | texto | valor de `TipoDocumentoAusencia` |
| `houveCobertura` | booleano | |
| `substitutoId` | texto | obrigatório quando `houveCobertura = true` |
| `observacao` | texto | opcional, até 1.000 caracteres |
| `arquivos` | arquivo, repetível | o atestado (PDF, JPG ou PNG, 10 MB cada); ao menos 1 no `POST` |
| `arquivoDispensa` | arquivo, único | o e-mail da chefia; só quando `houveCobertura = false`; opcional |
| `removerArquivoIds` | texto, repetível | só no `PUT`: arquivos já enviados a remover |

Tudo auditado. Os arquivos ficam no armazenamento de arquivos (interface já existente: disco no servidor do prédio).

### Usuários (admin) e troca de senha

```ts
interface UsuarioDto { id: string; nome: string; email: string; papel: "Admin" | "Fiscalizacao" | "Preposta"; ativo: boolean; deveTrocarSenha: boolean }
```

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/usuarios` | A | Lista |
| POST | `/usuarios` | A | `{ nome, email, papel }`. O **servidor gera uma senha temporária**, devolvida **uma única vez** na resposta (`senhaTemporaria`), e nunca gravada em log. 409 e-mail existente. O usuário nasce com `deveTrocarSenha = true` |
| PUT | `/usuarios/{id}` | A | `{ nome?, papel?, ativo? }`. 409 se desativar o último Admin |
| POST | `/usuarios/{id}/redefinir-senha` | A | Nova senha temporária, devolvida uma vez; `deveTrocarSenha = true` |
| POST | `/auth/trocar-senha` | todos | `{ senhaAtual, novaSenha }`. Mínimo 10 caracteres. Limpa `deveTrocarSenha`. Enquanto for `true`, o front só mostra a tela de troca |

**Formatos de resposta (fixados em 11/12, conforme o front já usa):**
- `GET /colaboradores`: array simples de `ColaboradorDto` (sem paginação).
- `POST` e `PUT /colaboradores`: devolvem o `ColaboradorDto`.
- `POST /usuarios` e `POST /usuarios/{id}/redefinir-senha`: devolvem o `UsuarioDto` com `senhaTemporaria` no mesmo nível.
- `POST /auth/trocar-senha`: 204 sem corpo.
- `removerArquivoIds` aceita o id de **qualquer** arquivo do registro, inclusive o e-mail da chefia (`arquivoDispensa`). O front manda esse id quando a preposta tira ou troca o e-mail, ou passa a dizer "houve cobertura".

**Decisões de 11/12 sobre a implementação do backend da M1:**
- `deveTrocarSenha` entra no `UsuarioDto` do login e do `/auth/me`. Enquanto for `true`, o backend responde **403 `TROCA_SENHA_OBRIGATORIA`** em todas as rotas, menos `/auth/me` e `/auth/trocar-senha` (o logout é só do front, não há rota). O front leva essa resposta à tela de troca.
- `senhaTemporaria` fica **no mesmo nível** do usuário (não `{ usuario, senhaTemporaria }`), como acima.
- Não existe `removerDispensa`: o e-mail da chefia sai por `removerArquivoIds`.
- Documento no registro é opcional na API (a preposta pode anexar depois, máx. 5); o front segue pedindo ao menos 1 por enquanto.
- Dois meios períodos (`fracao` 0.5) no mesmo dia **não** são sobreposição; só dá 409 se a soma do dia passar de 1.
- Importação: linha ambígua vai para `semCpf`; nunca muda nome; `atualizados` conta só quem mudou; usuário com mais de um contrato dá 422. Último admin contado por contrato. `PUT /colaboradores` substitui o registro inteiro. Matrícula opcional, admissão obrigatória. `registradoPor` traz só o nome.

Tudo auditado, **sem** registrar senha. O comando `redefinir-senha` por linha de comando continua existindo.

### Telas da M1

- **Registrar ausência** (preposta): busca do colaborador, datas, dia inteiro ou meio, tipo do documento, anexar o arquivo (arrastar ou escanear), "Teve cobertura?" Sim (busca de quem cobriu) ou Não (anexar o e-mail da chefia, opcional), observação. Salvar e registrar outra.
- **Ausências do mês** (preposta e fiscalização): lista com filtros (colaborador, tipo, status), abrir o documento, editar, excluir.
- **Colaboradores** (admin e preposta): importar a planilha, admitir, desligar, buscar.
- **Usuários** (admin): criar, perfil, desativar, redefinir senha.
- **Início**: continua; para a preposta, mostra "Ausências registradas no mês" e o atalho "Registrar ausência".

## 4-B. Contrato da M2 (14/12): pacote do dia 28, importação ATIVOS e valores por cargo

**Decisões do usuário (14/12):** VA = R$ 46,38 por dia, informado pela **preposta** (uso na M3/M4, não na M2); os 268 postos são **só quem trabalha** (vagas não entram); os valores por cargo **não mudam no tempo** (sem vigência; mudam só por cargo).

### Importação ATIVOS (Admin e Preposta)

`POST /colaboradores/importar-ativos` (multipart, campo `arquivo`, `.xlsx`). Lê a aba `ATIVOS` (sem diferenciar maiúsculas) por **nome de coluna**: `MAT`, `NOME`, `CARGO`, `ADMISSÃO`, `CPF`. A coluna **`SALARIO` é ignorada: não é lida para o banco, não vai para log nem para a resposta.**
- CPF válido e inexistente → **cria** o colaborador (ativo; cargo pelo nome, sem diferenciar maiúsculas e espaços).
- CPF existente → **atualiza** matrícula, cargo e admissão; não muda nome nem status.
- CPF inválido/ausente, cargo desconhecido ou linha repetida → vai para `rejeitadas[]` com `{ linha, motivo }` (**sem nome nem CPF**; o motivo é um código).
- Nunca desliga ninguém. Quem está ativo no sistema e fora da planilha vai em `ausentesDaPlanilha[]` (`{ id, matricula|null }`, o front mostra o nome pelo id).
- Resposta: `{ criados, atualizados, semMudanca, rejeitadas[], ausentesDaPlanilha[] }`. Auditado, sem dados pessoais no log.

**Ajustes de 14/12 (leitura do front, passo 0):**
- **Nomes na resposta:** `itens` da prévia ganham `colaboradorNome` e `substitutoNome` (`string | null`), e `ausentesDaPlanilha[]` ganha `nome`. Os nomes vão só na resposta autenticada, nunca no log.
- **Códigos de `rejeitadas[].motivo`:** `CPF_INVALIDO` (inclui CPF ausente), `CARGO_DESCONHECIDO`, `LINHA_REPETIDA`, `ADMISSAO_INVALIDA`, `NOME_INVALIDO` (fixados em 14/12, conforme implementado). O backend não cria outros sem avisar. Matrícula repetida em outro colaborador não rejeita a linha nesta entrega.
- **Downloads:** a API responde `Content-Disposition` com `filename*=UTF-8''...` e expõe o cabeçalho (`Access-Control-Expose-Headers: Content-Disposition`) no CORS.
- **`GET /cargos`** passa a trazer `valorPosto` e `remuneracao` (`null` para quem não vê) e fica liberado para **Admin, Fiscalização e Preposta** (a Preposta recebe `null`).
- **Valores por cargo:** tela própria `/cargos` (menu para Admin e Fiscalização), **não** uma aba de Colaboradores, para a Fiscalização não alcançar a lista de colaboradores (CPF).
- Renomear o botão antigo para "Importar planilha de medição"; o novo é "Importar planilha ATIVOS".

### Valores por cargo (tabela do contrato)

`CargoDto` ganha `valorPosto: number | null` e `remuneracao: number | null`, **só para Admin e Fiscalização** (para os outros vêm `null`; segue `valoresRestritos`). `PUT /cargos/{id}/valores` (só Admin): `{ valorPosto, remuneracao }`, ambos > 0. Sem vigência. Auditado (valor anterior e novo). Os valores são do contrato, não de pessoa. Quem os digita é o Admin (nenhum valor entra em seed, teste ou documento).

### Pacote do dia 28 (Admin, Fiscalização e Preposta)

| Método | Rota | Descrição |
|---|---|---|
| GET | `/pacote-dia-28?mes=AAAA-MM` | Prévia em JSON (abaixo) |
| GET | `/pacote-dia-28/relatorio.xlsx?mes=AAAA-MM` | Excel "Planilha Ausências" |
| GET | `/pacote-dia-28/atestados.pdf?mes=AAAA-MM` | PDF único dos atestados do mês |

**Quais registros entram:** os que **cruzam o mês** (`dataInicio` ≤ último dia e `dataFim` ≥ dia 1), com status `Registrado` ou `Confirmado` (**`Devolvido` fica de fora**). Ordem: nome do colaborador, depois `dataInicio`.

```ts
interface PacoteDia28Dto {
  mes: string; periodoApuracao: { inicio: string; fim: string }
  totalRegistros: number; semDocumento: number
  itens: { registroId: string; colaboradorId: string; matricula: string | null; cargo: string | null
           tipoDocumento: string; dataInicio: string; dataFim: string; dias: number
           substitutoId: string | null; houveCobertura: boolean; temDocumento: boolean }[]
}
```

**Excel** (layout fixado na Q36; mesma estrutura do modelo "Planilha Ausências"): aba `Planilha Ausências`; A1 `Posto: MINISTÉRIO DAS CIDADES`, C1 `Enviar DP - até o dia 28`; A2 `Período de apuração: 01/MM/AAAA A DD/MM/AAAA` (do dia 1 ao último dia do mês); linha 3 vazia; **cabeçalho na linha 4:** `Matrícula Ausente`, `Ausente`, `Cargo`, `Motivo`, `Início Lançamento`, `Fim Lançamento`, `Substituto`, `Matrícula Substituto`, `Início Cobertura`, `Fim Cobertura`, `Dias`, `Diferença salarial`; dados a partir da linha 5, **uma linha por registro**. Datas `dd/mm/aaaa` como **data do Excel** (não texto); `Motivo` com o nome legível do tipo de documento. `Início/Fim Cobertura` = o período do registro quando `houveCobertura`, senão vazios. **`Dias` = dias úteis (segunda a sexta) do período dentro do mês × `fracao`** (decidido em 14/12). **Feriados não são descontados nesta entrega** (sem calendário de feriados ainda; registrar como pendência para a M3, que traz o feriado do ponto). A função de contagem fica isolada para trocar depois. **`Diferença salarial` sai vazia** (é do DP). Nenhum arquivo do mês passa de 5.000 linhas.

**PDF:** para cada registro, uma **página de rosto** (colaborador, matrícula, tipo, período, fração) seguida dos documentos (`arquivos`; imagens viram página). **O e-mail da chefia (`arquivoDispensa`) não entra no PDF do dia 28.** Ele só vai ao DP **junto com a medição de faturamento** (PDF da M4). Registro sem documento aparece só com a página de rosto e um aviso "sem documento anexado". Usar o `JuntadorPdf` existente, sem site externo, **sem carregar todos os arquivos na memória ao mesmo tempo**; se passar de 300 MB, 413 com mensagem clara.

**Auditoria:** cada prévia e cada download gravam `{ mes, totalRegistros }` no log, **sem nome nem arquivo**.

### Telas da M2
**Atualizado em 14/12:** **não há tela própria "Pacote do dia 28"**. Os dois botões ("Baixar relatório em Excel" e "Baixar PDF dos atestados") ficam em **Ausências do mês**, junto do seletor de mês e do alerta de registros sem documento e sem ponto da cobertura. As rotas da API não mudam. (Antes: tela própria com seletor de mês, prévia em tabela, alerta e dois botões.) Também: botão "Importar planilha ATIVOS" em Colaboradores e aba "Valores por cargo" (Admin edita; Fiscalização só vê).

## 4-C. Ajuste da M2 (14/12): quem cobriu pode não ser colaborador + ponto da cobertura

**Motivo:** quem cobre um posto muitas vezes **não está na lista de colaboradores ativos** (a aba "COBERTURAS" da planilha de ausências é um grupo à parte: nome, função e telefone). E a fiscalização precisa do **ponto de quem cobriu** para provar a cobertura. Sem tela nova: tudo entra no formulário "Registrar ausência" e na edição em "Ausências do mês".

**Campos novos do `multipart` (`POST` e `PUT /registros-ausencia`), todos aditivos:**

| Campo | Detalhe |
|---|---|
| `substitutoNome` | texto, até 120; **exclusivo com `substitutoId`** (nenhum dos dois com `houveCobertura = true` → 400; os dois juntos → 400) |
| `substitutoFuncao` | texto opcional, até 80; só vale com `substitutoNome` |
| `arquivoPontoCobertura` | arquivo único (PDF, JPG ou PNG, 10 MB); **opcional** (pode ser anexado depois); no `PUT`, um novo arquivo **substitui** o anterior; para só remover, `removerArquivoIds` com o id dele |

**`RegistroAusenciaDto.cobertura`** ganha (aditivo, nada existente muda): `substitutoExterno: { nome: string; funcao: string | null } | null` (preenchido quando a cobertura não é colaborador; nesse caso `substituto` vem `null`) e `arquivoPonto: <mesmo tipo dos itens de arquivos> | null`.

**Pacote do dia 28:** coluna `Substituto` com o nome do colaborador **ou** o `substitutoNome`; `Matrícula Substituto` vazia para externo. Prévia: `substitutoId` nulo e `substitutoNome` preenchido para externo, e cada item ganha `pontoCoberturaPendente: boolean` (`houveCobertura` sem `arquivoPonto`). O PDF do dia 28 **não** leva o ponto da cobertura (ele vai à medição de faturamento, M4).

**Regras:** o arquivo do ponto da cobertura é visto por Admin, Fiscalização e Preposta (como os demais). Auditoria sem nome nem arquivo. `substitutoNome` é dado pessoal: nunca em log.

**Valores por cargo:** a edição continua liberada para o Admin (reajustes futuros). **Sem vigência**: mudar o valor muda todo cálculo gerado depois, inclusive de meses passados; o valor anterior e o novo ficam no log de auditoria. Se for preciso preservar o histórico, a vigência por data entra antes da M4.

## 4-D. Contrato da M3-a (14/12): importação do Excel do ponto

**M3 foi dividida:** **M3-a** (esta seção): importar o Excel do ponto de **todos os colaboradores** do mês, guardar os dias e as ocorrências brutas e consultar por colaborador. **M3-b** (depois): cruzar com os registros da preposta e a Conferência do dia. O usuário confirmou (14/12) que o Excel traz **todos os colaboradores, cada um com os seus dias**. Layout na Q37 (tabela plana, uma linha por dia, 25 colunas).

### Leitura do arquivo
- `.xlsx`, até 20 MB, primeira aba. Colunas **por nome** (sem acento, sem maiúsculas, sem espaços nas pontas): `Posto de Serviço`, `Colaborador`, `Matrícula`, `Cargo`, `Dia`, `Competência`, `Posto do Ponto`, `Jornada`, `Origem`, `Entrada1`, `Saída1`, `Entrada2`, `Saída2`, `Carga`, `Normais`, `Saldo`, `Extra 1`, `% Extra 1`, `Extra 2`, `% Extra 2`, `Extra 3`, `% Extra 3`, `Adicional`, `Total Extra`, `Observações`. Colunas extras são ignoradas; faltando `Colaborador`, `Matrícula`, `Competência` ou `Carga` → 400.
- Linhas em branco e **cabeçalhos repetidos** (linha em que `Colaborador` = "Colaborador") são ignorados.
- `Competência` é a **data do dia**: texto `dd/mm/aaaa` ou data do Excel. Horas: texto `hh:mm` (saldo com sinal `-`) **ou** número de fração do dia; tolere os dois. `Matrícula`: número ou texto, guardada como texto.
- **Vínculo com o colaborador:** pela matrícula; se não achar, pelo nome normalizado (sem acento e maiúsculas). Não vinculados vão em `naoVinculados[]` e **não são gravados**. Nunca cria colaborador.
- Data fora do `mes` informado → linha rejeitada (`DATA_FORA_DO_MES`). Mesmo colaborador e mesma data duas vezes → vale a primeira, a outra vai em `rejeitadas` (`DIA_REPETIDO`).
- **Reimportar o mesmo mês substitui** os dias dos colaboradores presentes no arquivo (uma transação). Não apaga quem ficou fora do arquivo.

### Classificação do dia (`situacao`)
`dataCorte` = a maior data do arquivo (do mês) que tem alguma batida. Para cada dia:
- `Trabalhado`: tem as batidas completas (pares de entrada e saída).
- `BatidaIncompleta`: tem batida, mas faltam saída(s), com data **≤ dataCorte**. (No dia da exportação, é pendente, não falta.)
- `Folga`: `Carga` em texto que a tabela de traduções classifica como `Folga` (inicial: "Folga Escala").
- `Ocorrencia`: `Carga` em texto classificado como outro tipo (Falta, Atestado, Abono, Feriado, Outro) **ou**, sem batidas, com `Observações` preenchida.
- `OcorrenciaNaoReconhecida`: `Carga` em texto **sem tradução** (o texto bruto é guardado).
- `SemBatida`: dia passado (≤ dataCorte), `Carga` em horas, sem batida e sem observação (candidato a falta; **não vira falta sozinho**).
- `Futuro`: data > dataCorte, sem batida (**nunca é falta**).
Guardar sempre `cargaTexto` e `observacao` **brutos**.

### Tabela de traduções de ocorrência
`GET /ponto/traducoes` (Admin, Fiscalização), `PUT /ponto/traducoes` (só Admin): lista de `{ texto, tipo }` com `tipo` em `Folga | Falta | Atestado | Abono | Feriado | Outro | Ignorar`; texto comparado normalizado (sem acento, maiúsculas, espaços). Seed único: `Folga Escala → Folga`. **Formato (14/12):** `PUT /ponto/traducoes` **substitui a lista inteira**: o corpo é um **array puro** `[ { texto, tipo } ]` (a lista completa da tela), resposta 204. `GET /ponto/traducoes?mes=AAAA-MM` devolve `{ traducoes: [ { texto, tipo } ], naoReconhecidas: [ { texto, quantidade } ] }`; sem `mes`, as não reconhecidas são de todos os meses importados. Reclassificar uma tradução **recalcula a `situacao`** dos dias já importados.

### Rotas
| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| POST | `/ponto/importar` | A, Preposta | multipart: `arquivo`, `mes` (`AAAA-MM`). Resposta: `{ importacaoId, mes, dataCorte, colaboradores, dias, naoVinculados[ { matricula, nome } ], rejeitadas[ { linha, motivo } ], ocorrenciasNaoReconhecidas[ { texto, quantidade } ] }` |
| GET | `/ponto/importacoes?mes=` | A, F, Preposta | histórico (quem, quando, contagens; sem arquivo) |
| GET | `/ponto/resumo?mes=` | A, F, Preposta | por colaborador: `{ colaboradorId, nome, matricula, trabalhados, folgas, ocorrencias, semBatida, batidasIncompletas, naoReconhecidas, saldoMinutos }` |
| GET | `/ponto?mes=&colaboradorId=` | A, F, Preposta | dias: `{ data, diaSemana, jornada, origem, entrada1, saida1, entrada2, saida2, cargaMinutos \| null, cargaTexto \| null, normaisMinutos, saldoMinutos, totalExtraMinutos, observacao, situacao }` (horas como `"HH:mm"` ou `null`) |

Auditoria: só `{ mes, colaboradores, dias }`; **nunca nome, matrícula ou observação em log**. Dados reais só em `dados-locais/`; testes com `.xlsx` sintético gerado no próprio teste. Entidades novas (importação do ponto, dia do ponto, tradução); migration, **ordem de publicação: backup, seed, merge**.

### Telas da M3-a
Tela **"Ponto do mês"** (menu para Admin, Fiscalização e Preposta): seletor de mês, botão "Importar Excel do ponto" (Admin e Preposta) com o resumo do resultado (não vinculados e ocorrências não reconhecidas em destaque), tabela **por colaborador** (busca por nome ou matrícula) e, ao abrir um colaborador, os **dias** com a situação em cores. Seção "Traduções de ocorrência" (Admin edita; Fiscalização só vê).

### 4-D bis. Ajustes após o arquivo real de novembro (14/12)

Lido o relatório real (267 colaboradores × 30 dias = 8.010 linhas, `Planilha1`, **27 colunas**). **Esta subseção substitui o que divergir da 4-D acima.**

**O que o arquivo real mostra:**
- **27 colunas:** as 25 da Q37 **mais `Entrada3` e `Saída3`**, entre `Saída2` e `Carga` (`Entrada3` tem 1 valor em 8.010 linhas; `Saída3` é vazia). `Extra 1/2/3`, `% Extra` e `Adicional` são **100% vazias**; só `Total Extra` é usada (sempre igual a `Saldo` quando preenchido). Mapear **sempre por nome**.
- **Células vazias vêm como texto vazio `''`**, não nulas.
- **Matrícula** é inteiro; 263 têm 5 dígitos, 2 têm 10 dígitos e 2 são `0` e `1`. A ordem das linhas não é crescente nem alfabética estrita (1 inversão).
- **`Carga` só tem 3 formas:** `hh:mm`, `Folga Escala` e vazio (25 linhas, 2 pessoas). **Ocorrências NÃO aparecem em `Carga`: aparecem em `Observações`**, com a `Carga` em horas e, em geral, sem batidas. Valores distintos de `Observações` (todos sem dado pessoal): `Lanç. Operacional - MCID - ATESTADO COMPARECIMENTO`, `Lanç. Operacional - MCID - ATEST ACOMP`, `Lanç. Operacional - MCID - DECLARAÇÃO COMP.`, `Lanç. Operacional - MCID - ABONO`, `Lanç. Operacional - MCID - COMPENSAÇÃO`, `Lanç. Operacional - FOLGA TSE`, `FERIADO - FINADOS`, `FERIADO - PROCLAMAÇÃO DA REPÚBLICA`, `FERIADO - DIA DA CONSCIÊNCIA NEGRA`, `FALTA`.
- **Horas** são texto `hh:mm`, `-hh:mm` (só em `Saldo` e `Total Extra`) e **`hh:mm*`** (o `*` marca batida **editada**; sempre com `Origem` = `Editado`); 4 células têm só `*`.
- **`Folga Escala` com 4 batidas** em 255 linhas (30/11, compensação trabalhada). **Dia sem batida com `Carga` em horas e sem observação** em 231 linhas: são as **faltas puras** (candidatas), sem marca nenhuma.
- `Jornada` varia dentro da mesma pessoa (ex.: "MCID - COMPENSAÇÃO" em 02/11 e 30/11). Nenhuma jornada passa da meia-noite.

**Regras novas (valem no lugar das da 4-D):**
1. **Colunas:** ler `Entrada3` e `Saída3` (opcionais, guardadas); colunas extras ignoradas; `''` é vazio.
2. **Asterisco:** `hh:mm*` vale como `hh:mm` e marca o dia como `batidaEditada = true`; `*` sozinho vale vazio e também marca `batidaEditada`. Nunca `HORA_INVALIDA` por causa de `*`.
3. **Tabela de traduções vale para `Carga` E para `Observações`** (texto normalizado, igualdade exata). A ocorrência vem da **observação traduzida**.
4. **Tipos de tradução** passam a ser: `Folga | Falta | Atestado | Comparecimento | Abono | Feriado | Compensacao | Outro | Ignorar`.
5. **Seed inicial** (além de `Folga Escala → Folga`): `...ATESTADO COMPARECIMENTO`, `...ATEST ACOMP` → `Atestado`; `...DECLARAÇÃO COMP.` → `Comparecimento`; `...ABONO` → `Abono`; `...COMPENSAÇÃO` → `Compensacao`; `Lanç. Operacional - FOLGA TSE` → `Folga`; os três `FERIADO - ...` → `Feriado`; `FALTA` → `Falta` (todos com o texto exato acima, normalizado).
6. **Ordem da `situacao`:** (a) observação traduzida → `Ocorrencia` (com o tipo; vale **mesmo com batidas**, ex.: comparecimento parcial); (b) observação sem tradução ou `Carga` em texto sem tradução → `OcorrenciaNaoReconhecida`; (c) **tem batidas → `Trabalhado`** (completas) ou `BatidaIncompleta` (só até `dataCorte`); **`Folga Escala` com batidas é `Trabalhado`** (com `cargaTexto` guardado), **não** `Folga`; (d) sem batidas: `Carga` = `Folga Escala` (traduzida) → `Folga`; **`Carga` em horas = 0:00 → `Folga`**; **`Carga` vazia → `SemJornada`**; `Carga` em horas > 0 e sem observação → `SemBatida` (candidata a falta, **não vira falta sozinha**) se ≤ `dataCorte`, senão `Futuro`.
7. **Batidas parciais** (ex.: só entrada1 e saída2, sem intervalo) são `Trabalhado`, não incompletas: só é `BatidaIncompleta` quando há **entrada sem a saída correspondente** (número ímpar de batidas, ou o último par aberto) até a `dataCorte`.
8. **Vínculo:** matrícula exata; mas **matrícula com menos de 3 dígitos (`0`, `1`) não vincula**: usa só o nome normalizado. Matrículas de 10 dígitos são aceitas.
9. **`Saldo` e `Total Extra` vêm do arquivo** (não derivar). Nova coluna no dia: `batidaEditada`; novas situações no DTO: `SemJornada`.
10. A chave do dia continua (colaborador, data); a `Jornada` é guardada **por dia**.
11. **Códigos de `rejeitadas[].motivo` do ponto** (fixados em 14/12, na ordem de verificação): `DATA_INVALIDA` (Competência vazia ou ilegível), `DATA_FORA_DO_MES`, `HORA_INVALIDA` (hora ilegível; nunca por causa de `*`), `DIA_REPETIDO`.

## 5. Servidor do prédio (pedir à TI quando quase tudo estiver pronto)

- VM Linux com Docker e Docker Compose; 2 vCPU, 4 GB de RAM, 50 GB de disco para os arquivos.
- PostgreSQL 16 (na própria VM, em contêiner, ou um banco da TI).
- Nome interno (por exemplo `medicao-sollo.cidades.gov.br`) com HTTPS (certificado interno).
- Backup diário do banco e da pasta de arquivos (responsabilidade da TI, D30).
- Acesso só pela rede interna.
- Prazo: definido quando o pedido for feito, com uma semana para instalar e testar.

## 6. Em aberto

| # | Questão | Situação |
|---|---|---|
| Q36 | Colunas da planilha "Ausências" (modelo do relatório do dia 28) | ✅ 11/12. Aba **"Planilha Ausências"**. Linha 1: `Posto: MINISTÉRIO DAS CIDADES` e, na coluna C, `Enviar DP - até o dia 28`. Linha 2: `Período de apuração: 01/MM/AAAA A DD/MM/AAAA`. Linha 3 vazia. **Cabeçalho na linha 4, 12 colunas:** `Matrícula Ausente`, `Ausente`, `Cargo`, `Motivo`, `Início Lançamento`, `Fim Lançamento`, `Substituto`, `Matrícula Substituto`, `Início Cobertura`, `Fim Cobertura`, `Dias`, `Diferença salarial`. Dados a partir da linha 5. A cobertura tem datas próprias (podem diferir do lançamento). A planilha de novembro traz outras abas (ATIVOS, VAGAS, COBERTURAS, Planilha1) que **não** fazem parte do relatório do dia 28. |
| Q41 | Aba **ATIVOS** do arquivo de ausências: `MAT, NOME, CARGO, ADMISSÃO, SALARIO, CPF` (262 linhas). É a **única fonte conhecida com CPF**; o salário é dado sensível | ✅ 11/12. **Importação "Planilha ATIVOS"** na M2: lê `MAT`, `NOME`, `CARGO`, `ADMISSÃO` e `CPF`; cria/atualiza colaboradores com CPF. **O salário nunca é gravado como dado do colaborador, nem entra em log.** O salário só existe numa **tabela de salário por cargo** (M2), usada na coluna "Diferença salarial" do relatório do dia 28 |
| Q37 | Colunas do Excel do ponto do Tirvu | ✅ 11/12 (arquivo de uma pessoa, dezembro). Aba única `Planilha1`, **tabela plana**: cabeçalho na linha 1 e **uma linha por dia**, identificação repetida em toda linha; sem totais, mesclagens nem fórmulas. **25 colunas:** `Posto de Serviço`, `Colaborador`, `Matrícula` (número), `Cargo`, `Dia` (SEG…DOM), `Competência` (texto `dd/mm/aaaa` = a data do dia), `Posto do Ponto`, `Jornada` (texto "SIGLA - 08H00 ÀS 17H00"), `Origem`, `Entrada1`, `Saída1`, `Entrada2`, `Saída2`, `Carga`, `Normais`, `Saldo`, `Extra 1`, `% Extra 1`, `Extra 2`, `% Extra 2`, `Extra 3`, `% Extra 3`, `Adicional`, `Total Extra`, `Observações`. Horas em texto `hh:mm` (saldo pode ter sinal `-`). Dia sem escala: `Carga` = "Folga Escala". Dias futuros vêm sem batida (**não são falta**). **Com todos:** segundo o usuário, depois do último dia do mês segue a próxima pessoa em ordem alfabética (não confirmado se o cabeçalho se repete). Importador: mapear por **nome da coluna** (sem acento e sem maiúsculas); chave = Matrícula + Colaborador + Posto; tolerar cabeçalho repetido e linhas em branco. 🟡 **Ocorrências (relato do usuário, 14/12, ainda sem arquivo de exemplo):** num dia com ocorrência (falta etc.) a coluna **`Carga`** traz um **texto** em vez de `hh:mm` (como "Folga Escala"), a coluna **`Observações`** vem preenchida e o dia fica **sem batidas de entrada e saída**. **Os textos exatos de `Carga` e de `Observações` ainda não são conhecidos**: o importador deve guardar o texto **bruto** e não adivinhar. ⏳ Validar com um arquivo de um mês fechado, de alguém com falta, atestado e feriado, assim que o usuário conseguir exportar |
| Q38 | A planilha "Dados Folha Pagamento" | ⏸ Ignorada por ora (10/12): a atual está errada. **Estrutura lida em 11/12:** aba `Plan1`, A1:S90, 1 linha por colaborador (89), sem blocos, sem datas, sem batidas, sem fórmulas. Colunas: Empresa, Contrato, Posto, Matrícula, Nome, Jornada, H.E, Add. Noturno, VR, VT, Injustificada, Justificada, Intra, Hr Escala, Hr Feriado, Add. Noturno, Atrasos, H.E., Falta. Horas em texto `HH:MM:SS` (Atrasos negativo; H.E. passa de 24h). É um **resumo mensal por pessoa**, não o ponto dia a dia (não serve como Q37). Sem competência, CPF, cargo, salário nem INSS/FGTS; VR e VT vazias. Virá no formato da folha de pagamento em PDF, só que em planilha. Entra com VA/VT e INSS/FGTS, depois da M4 |
| Q42 | Regra da glosa e do pacote (explicação do usuário, 11/12) | 🟡 Parcial. **Glosa:** só atestado médico e **dois** atestados/declarações de comparecimento em turnos diferentes no mesmo dia geram glosa; **com cobertura não há glosa; sem cobertura há; e a glosa também ocorre quando há dispensa de cobertura** (e-mail da chefia). **A "Diferença salarial" é tratada com o DP da Sollo, não na medição.** Uma declaração de comparecimento só não gera. **Desconto de VA/VT** (pacote do dia 28): é para quem tem atestado médico ou comparecimento (confirmar a regra exata com a preposta). **O cálculo do valor é feito hoje no Excel de faturamento**, não no pacote do dia 28. Os atestados e os dados de cobertura registrados pela preposta durante o mês **já sobem para o faturamento**; a fiscalização só confirma. **Fórmula lida na planilha de medição (11/12, aba única, tabela A1:AD270, 268 postos):** `Total do posto (P) = K×(E/D) − L×(E/D) − M×(E/D/8,8) − N×(E/D/8,8/60) + O×(E/D) + V`, onde E = valor do posto, D = dias do mês de referência (30 em novembro), K = dias faturados, L = falta (dias), M = falta (horas), N = falta (minutos), O = cobertura (dias), V = VT GO. Cada falta é debitada ao valor diário cheio e cada dia de cobertura é creditado ao mesmo valor; **cobertura parcial (O < L) glosa a diferença**; **dispensa de cobertura deixa O vazio e o dia é glosado**. Horas de falta usam jornada de **8,8 h**. Valores por cargo: um par fixo (posto, remuneração) por cargo (8 cargos). Demissão: K continua cheio e os dias pós-saída entram como falta. Provisões (Z–AD) são percentuais sobre `Y = F/K×(K−L)`. Descontos de VA/VT (U, W) estão vazios. ⏳ Falta: as dúvidas que a preposta vai responder |
| Q39 | Com a medição gerada pelo sistema, a Sollo deixa de mandar a dela? (a R19 perde o sentido) | ✅ 11/12 (resposta final). **Sim: a Sollo deixa de mandar a planilha de medição.** A preposta (funcionária da Sollo) registra atestados e coberturas no sistema e sobe o Excel do ponto; os dados vão direto para a aba de **Competências**, onde a fiscalização só verifica e confirma. O sistema **gera** a planilha de medição (M4) e é ela que serve ao faturamento. A R19 (comparação com a planilha da Sollo) deixa de existir como conferência de entrada; passa a ser auditoria interna do que o sistema calculou. (Substitui a resposta anterior do mesmo dia) |
| Q40 | Como o e-mail da chefia é anexado: PDF do e-mail impresso, ou `.msg`/`.eml`? | ✅ 11/12. **PDF** quando a chefia nega a cobertura; a preposta pode anexar **imagem** (PDF, JPG ou PNG, como já está) |
