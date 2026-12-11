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
| **M2** | 28/12 | Pacote do dia 28: PDF dos atestados e relatório em Excel (colunas a definir pela planilha "Ausências") |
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
| Q36 | Colunas da planilha "Ausências" (modelo do relatório do dia 28) | ⏳ O usuário cola o cabeçalho |
| Q37 | Colunas do Excel do ponto do Tirvu | ⏳ O usuário exporta um e cola o cabeçalho |
| Q38 | A planilha "Dados Folha Pagamento" | ⏸ Ignorada por ora (10/12): a atual está errada. Virá no formato da folha de pagamento em PDF, só que em planilha. Entra com VA/VT e INSS/FGTS, depois da M4 |
| Q39 | Com a medição gerada pelo sistema, a Sollo deixa de mandar a dela? (a R19 perde o sentido) | ⏳ Suposição: sim |
| Q40 | Como o e-mail da chefia é anexado: PDF do e-mail impresso, ou `.msg`/`.eml`? | ⏳ Suposição: PDF ou imagem |
