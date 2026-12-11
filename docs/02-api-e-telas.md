# Medição Sollo: Contrato da API e Telas

**Versão:** 0.8
**Data:** 08/12/2026

**Mudanças da v0.8** (ajustes do piloto de novembro; `docs/03`, seções 8 e 9; `docs/01`, D32). Nenhum campo existente muda de tipo; tudo é **acréscimo**:
1. **Atestados com contexto** (seção 3.5-A): novo `GET /competencias/{id}/documentos-por-colaborador`, com os dias que exigem documento e a situação de cada um (para os "quadradinhos"), o cartão e as páginas. O `PUT` de páginas anexas aceita `datas` opcional (quais dias a página comprova).
2. **Ausências e coberturas por dia** (seção 3.7): novo `GET /competencias/{id}/ausencias` e o campo `ColaboradorCompetenciaDto.ausencias`, com o **resultado de cada dia: gera glosa, não gera ou pendente**, e o porquê.
3. **Cadastrar colaborador a partir da linha da planilha** (seção 3.5-A): para quem não tem cartão de ponto (por exemplo, demitido no começo do mês).
4. **R12 ampliada e R30 nova** (`docs/01`): mais de 6 h seguidas sem intervalo, em qualquer jornada; registro de ponto inconsistente. Novo parâmetro `limiteJornadaContinuaMinutos`.
5. **Pendência com natureza e evidências** (seção 3.8): `natureza` (comprovada, indício, depende de esclarecimento) e `evidencias` (arquivo e página que mostram o problema).
6. **Telas:** T03 (atestados com contexto e visualizador grande), T05 (aba "Ausências e coberturas") e T06 (ausências do mês).

**Mudanças da v0.7** (preparação da etapa 2; `docs/01` v0.7, D18 a D25):
1. **Fase 1: a fiscalização opera o envio.** Criar competência, enviar arquivos, processar e `enviar` passam a ser permitidos a O, F e G (seções 3.4, 3.5 e 6). **Revisão de 03/12:** a Sollo só faz essas ações (e processar, **em qualquer status**) quando o parâmetro do contrato **`solloOperaEnvio`** for `true` (padrão `false`; liga na **Fase 3**, D26). O front não precisa saber a fase: o backend aplica nas policies, no `acoesPermitidas` da competência e no novo **`ContratoDto.acoesPermitidas`** (`"criar-competencia"`).
2. **Planilha atual da Sollo (D18).** Sai o modelo fixo e o endpoint `GET /modelos/planilha-medicao`. O importador localiza as colunas **pelo título**. Os códigos de erro da planilha foram refeitos (seção 5).
3. **A planilha não tem CPF (D10).** Novo recurso **vínculos da planilha** (seção 3.5-A): cada linha é ligada a um colaborador pelo nome; a fiscalização confirma os casos duvidosos e o nome fica gravado para os meses seguintes.
4. **PDF único com ponto e atestados (Q9).** Novo recurso **páginas anexas** (seção 3.5-A): o sistema separa as páginas que não são cartão de ponto e sugere de quem é cada uma **pelo CPF ou pelo nome no texto da página** (revisão de 03/12: em agosto, os documentos vêm todos depois dos cartões, então a posição não serve). Novo enum `OrigemSugestao` e campo `origemSugestao` no `PaginaAnexaDto`. O PDF original não é dividido nem alterado.
5. **Anexos avulsos** (e-mails de dispensa e compensação, TRCT) não exigem mais nome padronizado: o colaborador e o tipo são informados no envio.
6. Novos `RegraId`: `R19` (cálculo da planilha divergente) e `R20` (possível desvio de função). Novo enum `StatusVinculo`.
7. **Processamento (seção 3.6):** nova ordem (ponto primeiro, depois planilha e vínculos). A etapa 2 implementa só os passos 1 a 3; os demais entram na etapa 3. `ResultadoProcessamentoDto.contagens` ganha campos.
8. **T03** passa a se chamar "Envio de arquivos" e é usada pela fiscalização na Fase 1.

**Mudanças da v0.6** (decisões de 30/11, `docs/01` v0.6):
1. **A Sollo passa a ver glosa e medição** (D24). O mecanismo `valoresRestritos` **continua** como está (campos `null` e `valoresRestritos: true` quando houver restrição), mas o backend só restringe se o parâmetro do contrato **`restringirValoresSollo`** for `true`. O **padrão é `false`**: a Sollo recebe os mesmos valores que a fiscalização, e `valoresRestritos` vem `false`. O front **não muda**: continua decidindo só pelo `valoresRestritos` (seção 3.7). O campo entra no **`ParametrosDto`** (seção 3.2) como `restringirValoresSollo: boolean`, editável pelo mesmo endpoint dos demais parâmetros. Parâmetros gravados antes da v0.6 que não tenham o campo são lidos como `false`.
2. **Textos de exibição:** valem os da seção 3.7 ("Restrito" e "Não processada"). Prompts que citem outros textos estão errados.
3. As demais mudanças da v0.6 do `docs/01` (fases, planilha atual sem CPF, R12, R19) **não alteram a etapa 1**. Os endpoints de importação serão revistos antes da etapa 2.

**Mudanças da v0.5** (proposta da sessão de backend, aceita):
1. Definido o `TotaisMedicaoDto` de `GET /competencias/{id}/medicao/totais` (seção 3.7).
2. `POST /cargos/{id}/valores` responde **200** com o `CargoDto` atualizado (seção 3.3).
3. Auditoria: `de` posterior a `ate` → **400** (seção 3.12).

**Mudanças da v0.4** (levantadas pela sessão de frontend):
1. Novo campo **`valoresRestritos: boolean`** em `CompetenciaResumoDto` (e, por herança, em `CompetenciaDetalheDto`). Ele separa os dois sentidos de `null`:
   - "você não pode ver" (`valoresRestritos: true`);
   - "ainda não foi calculado" (`valoresRestritos: false` e o campo `null`).
2. Exibição do número do contrato: o front mostra "Contrato nº {numero}", sem prefixo fixo.

**Mudanças da v0.3** (pendências levantadas pela sessão de backend, etapa 1):
1. `ContratoDto` ganha o campo `contratante` (seção 3.2).
2. Body definido para `POST /cargos/{id}/valores` (seção 3.3).
3. Filtros `de` e `ate` da auditoria definidos como datas no fuso de Brasília (seção 3.12).
4. Os requisitos do Anexo I, os aliases e os pontos do IMR estão no `docs/01` v0.4.

**Mudanças da v0.2** (pendências levantadas pela sessão de frontend, etapa 1):
1. Novo `ContratoDto` (seção 3.2).
2. `POST /contratos/{id}/competencias` agora responde `201` com `CompetenciaDetalheDto` (seção 3.4).
3. Novo enum `AcaoCompetencia`. `acoesPermitidas` passa a ser `AcaoCompetencia[]` (seções 2 e 3.4).
4. **Restrição de valores para a Sollo** feita **no backend**: os campos vêm `null` (seção 3.7). Antes, só a glosa ficava oculta no front, mas dava para deduzi-la a partir do total faturável.
**Base:** [01-escopo-mvp.md](01-escopo-mvp.md), v0.7. As referências D (decisões), R (regras) e C (cálculos) remetem a esse documento.

Este documento é o **acordo entre backend e frontend**. Se uma das duas sessões precisar mudar um endpoint ou um DTO, a mudança é feita **aqui primeiro** e depois nas duas pontas.

---

## 1. Convenções

| Item | Convenção |
|---|---|
| Base URL | `/api/v1` |
| Formato | JSON, propriedades em `camelCase` |
| Autenticação | `Authorization: Bearer <JWT>`. O token carrega `sub` (id do usuário), `perfil` e `contratoIds` |
| IDs | UUID (string) |
| Datas | ISO 8601: data `2026-08-31`, data e hora `2026-09-08T19:19:00-03:00` |
| Competência | `"2026-08"` (`AAAA-MM`) aparece como campo legível. O identificador é sempre o UUID |
| Dinheiro | `number` com 2 casas no JSON e `decimal` no backend. **Nunca `double` no cálculo** |
| Horas | string `"-05:29"`, `"08:00"`. No backend, `TimeSpan` ou minutos inteiros |
| CPF | Sempre **mascarado na resposta** (`054.841.861-XX`) no protótipo (D8). Ver a seção 1.1 |
| Paginação | `?page=1&pageSize=50`. A resposta vem como `{ items: [], page, pageSize, total }`. **`pageSize` máximo = 500** (08/12; o quadro tem ~270 pessoas, então uma página traz o mês inteiro); acima disso, 400 |
| Ordenação | `?sort=nome` ou `?sort=-glosa` (o "-" indica ordem decrescente) |
| Erros | `application/problem+json` (RFC 7807, `ProblemDetails` do ASP.NET). Validações em `errors: { campo: [mensagens] }` |
| Enums | Strings em `PascalCase` no JSON (`"EmSaneamento"`), nunca números |
| Arquivos | Upload em `multipart/form-data`. Download por **URL assinada** do Supabase, com validade de 5 min |
| Auditoria | Todo `GET` que devolve dados pessoais e toda escrita geram um `LogAcesso` (cláusula 11.10). Desde a v0.7 isso inclui `GET /competencias/{id}`, porque o `ArquivoDto.colaborador` traz nome e CPF mascarado |

### 1.1 Dados anonimizados (D8)

O protótipo trabalha **só com dados anonimizados na base**: CPF terminado em `XX` e último sobrenome reduzido à inicial. A anonimização acontece **antes** de os dados entrarem no sistema, por meio de um script local que gera o dataset de teste. Assim, a API não precisa mascarar nada no protótipo. Mesmo assim, os DTOs usam o campo `cpfMascarado`, para que a troca por dados reais no futuro não mude o contrato.

---

## 2. Enums

```ts
type Perfil = "Sollo" | "Operador" | "Fiscal" | "Gestor" | "Leitura";

type StatusCompetencia =
  | "Rascunho" | "Enviada" | "EmConferencia" | "EmSaneamento" | "Respondida"
  | "Fechada" | "NfAutorizada" | "NfRecebida" | "EncaminhadaSei";

// Strings de acoesPermitidas = último trecho da rota do POST de transição (seção 3.4)
type AcaoCompetencia =
  | "processar" | "enviar" | "iniciar-conferencia" | "enviar-saneamento" | "responder"
  | "reabrir-saneamento" | "fechar" | "autorizar-nf" | "nota-fiscal" | "encaminhar-sei";

type TipoArquivo = "PlanilhaMedicao" | "PontoPdf" | "Anexo" | "NotaFiscal" | "SaidaGerada";

type TipoAnexo =
  | "AtestadoMedico" | "AtestadoComparecimento" | "AtestadoAcompanhamento"
  | "DeclaracaoComparecimento" | "AtestadoObito" | "EmailDispensa" | "AcordoCompensacao"
  | "Trct" | "ComprovanteQualificacao" | "Outro";

type TipoOcorrencia =
  | "AtestadoMedico" | "AtestadoComparecimento" | "AtestadoAcompanhamento"
  | "DeclaracaoComparecimento" | "AtestadoObito" | "FaltaJustificada" | "FaltaInjustificada"
  | "AfastamentoInss" | "LicencaMaternidade" | "LicencaCasamento" | "Ferias" | "Suspensao"
  | "Abono" | "AbonoSemCompensacao" | "Compensacao" | "TrabalhoExterno" | "Desligamento"
  | "RessalvaJudicial"
  | "ComparecimentoDp"      // comparecimento ao Departamento Pessoal: meio período, sem documento exigido (D27, Conferidor)
  | "DoacaoSangue"          // 07/12: ausência justificada com declaração (Conferidor)
  | "ConvocacaoOficial";    // 07/12: Justiça Eleitoral (TSE), júri, audiência ou intimação; ausência justificada com declaração

type Tratamento = "Cobertura" | "Dispensa" | "Compensacao" | "SemCobertura";

type OrigemOcorrencia = "Planilha" | "Ponto" | "Manual";

type StatusConciliacaoCobertura = "Conciliada" | "SoTitular" | "SoSubstituto" | "Divergente";

type RegraId =
  | "R01" | "R02" | "R03" | "R04" | "R05" | "R06" | "R07" | "R08" | "R09"
  | "R10" | "R11" | "R12" | "R13" | "R14" | "R15" | "R16" | "R17" | "R18"
  | "R19" | "R20"  // v0.7: cálculo da planilha divergente; possível desvio de função
  | "R21"          // 07/12: cobertura em dobro (Conferidor, D27). R18 foi removida, mas o valor continua no enum para não quebrar dados
  | "R30"          // v0.8: registro de ponto inconsistente (aviso). R22 a R29 ficam reservadas para a etapa 3b
  | "Manual";

// v0.8 (D32): o que a pendência é, na linguagem da fiscalização. Nada é glosado sem decisão da fiscalização
type NaturezaPendencia =
  | "Comprovada"      // o próprio documento mostra o problema (ex.: ponto sem cobertura, sem assinatura, batidas sem intervalo)
  | "Indicio"         // sinal que precisa de verificação (ex.: escolaridade presumida, possível desvio de função)
  | "Esclarecimento"; // depende de documento ou explicação da empresa (ex.: atestado não localizado, dispensa sem e-mail)

// v0.8: situação de um dia que exige documento (atestado, declaração, e-mail)
type SituacaoDocumento =
  | "Comprovado"     // há anexo ou página CONFIRMADA ligada ao dia
  | "Sugerido"       // há página sugerida, ainda não confirmada
  | "SemDocumento"   // nada encontrado (vira R08/R02/R04)
  | "NaoExige";      // o tipo de ocorrência não exige documento

// v0.8: efeito de um dia de ausência na fatura
type ResultadoAusencia = "SemGlosa" | "Glosa" | "Pendente";

// v0.7: vínculo de uma linha da planilha ou de uma página anexa com um colaborador
type StatusVinculo =
  | "Confirmado"   // automático (nome ou nome alternativo idêntico) ou confirmado pela fiscalização
  | "Sugerido"     // há um candidato provável; aguarda confirmação
  | "SemSugestao"  // nenhum candidato; a fiscalização escolhe
  | "Descartado";  // só páginas anexas: a página não é documento de colaborador (capa, folha em branco)

// v0.7 (revisão de 03/12): de onde veio a sugestão de dono de uma página anexa
type OrigemSugestao =
  | "Cpf"       // o texto da página contém o CPF de exatamente um cartão da competência (mais confiável)
  | "Nome"         // o texto contém o nome normalizado completo de exatamente um colaborador
  | "NomeParcial"  // o texto contém o primeiro e o último nome de exatamente um colaborador (menos confiável)
  | "NomeAproximado"   // busca tolerante do Conferidor: 1 letra errada, nome colado, 1º nome + ≥ 60% das palavras; só com dono único (ainda menos confiável)
  | "OrdemAlfabetica"  // página escaneada entre duas páginas do MESMO dono, num arquivo em ordem alfabética (≥ 80% dos pares)
  | "Posicao";     // a página está entre dois cartões; sugere o dono do cartão anterior (último recurso)

type Severidade = "Pendencia" | "Aviso";

type StatusPendencia =
  | "Aberta"                    // gerada, aguardando a Sollo
  | "Respondida"                // a Sollo respondeu, aguardando a fiscalização
  | "Sanada"                    // a fiscalização aceitou a resposta
  | "Mantida"                   // a fiscalização não aceitou; a glosa ou o IMR se aplicam
  | "AceitaPelaFiscalizacao"    // dispensada com justificativa (seção 6.1 do escopo)
  | "ResolvidaPorReprocessamento"; // sumiu depois de a Sollo reenviar os arquivos corrigidos

type IndicadorImr =             // modelo oficial do IMR (docs/01, D29 e seção 6)
  | "Cobertura" | "Cracha" | "GestaoJornada" | "DocumentacaoTrabalhista" | "AtrasoVerbas"
  | "ExposicaoInformacao" | "DocumentacaoNaoApresentada" | "ControlePonto"
  | "PoliticaAssedio" | "ReservaVagas" | "QualificacaoTecnica" | "Lgpd";
```

---

## 3. Endpoints

Legenda de perfis: **S** = Sollo · **O** = Operador · **F** = Fiscal · **G** = Gestor · **L** = Leitura.

### 3.1 Autenticação

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| POST | `/auth/login` | público | `{ email, senha }` → `{ token, expiraEm, usuario: UsuarioDto }` |
| GET | `/auth/me` | todos | Devolve o `UsuarioDto` do token |

```ts
interface UsuarioDto { id: string; nome: string; email: string; perfil: Perfil; contratoIds: string[]; }
```

### 3.2 Contratos e parâmetros

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/contratos` | todos | `ContratoDto[]`: contratos a que o usuário tem acesso |
| GET | `/contratos/{contratoId}` | todos | `ContratoDto` |
| GET | `/contratos/{contratoId}/parametros` | O F G L | Parâmetros de regras e cálculos |
| PUT | `/contratos/{contratoId}/parametros` | G | Atualiza (gera `LogAcesso` com o valor antigo e o novo) |

```ts
interface ContratoDto {
  id: string;
  numero: string;                 // "22/2025"
  contratante: string;            // "Ministério das Cidades"
  contratada: string;             // "Sollo Serviços Ltda."
  cnpjContratada: string;         // "24.921.066/0001-82" (dado público de PJ, sem máscara)
  objeto: string;                 // "Apoio administrativo, 280 postos"
  vigenciaInicio: string;         // data. Seed: "2025-12-31" (docs/01, seção 9)
  vigenciaFim: string | null;     // seed: "2026-12-30"
  acoesPermitidas: AcaoContrato[]; // v0.7 (revisão de 03/12): calculado pelo backend para o usuário do token
}

// v0.7 (revisão de 03/12). O front mostra o botão "Nova competência" só se vier "criar-competencia".
type AcaoContrato = "criar-competencia";

interface ParametrosDto {
  divisorHoraDia: number;            // 8,8 (C01)
  percentuais: { decimoTerceiro: number; ferias: number; fgtsRescisao: number; grupoA: number }; // 8,33 / 12,10 / 5,00 / 7,39 (D16)
  imrFaixas: { de: number; ate: number | null; descontoPercentual: number }[]; // D11, D29 (9 faixas: 0 a 15%)
  imrPontos: Record<IndicadorImr, number>;  // D29: 2, 5 ou 12
  toleranciaSaldoHorasMinutos: number;   // 0 (D12)
  toleranciaChegadaCoberturaMinutos: number; // 60. Sem efeito: a R18 foi removida (07/12); mantido só por compatibilidade
  cargosSemCoberturaFerias: string[];    // ids dos cargos (R17)
  // Etapa 3a (07/12): decisões em aberto viram parâmetros, com o padrão entre parênteses
  descontoVaFalta: boolean;              // true (Q27.1): VA só nos dias úteis do vínculo, menos falta, licença, férias e desligamento
  meioPeriodoSemBatidaEhAusencia: boolean; // true (Q27.2): meio período sem nenhuma batida no dia conta como ausência
  diasLicencaRegistro: number;           // 10 (Q27.3): a partir de quantos dias de licença no mês o fato é registrado
  imrSobreFaturaPosGlosa: boolean;       // true (Q18-bis): o desconto do IMR incide sobre a fatura depois da glosa
  feriasIsentasGeramGlosa: boolean;      // false (Q28): férias dos cargos da R17 sem cobertura não geram glosa
  feriadosExtras: string[];              // datas "AAAA-MM-DD" além das detectadas pelo ponto
  toleranciaValoresReais: number;        // 0,05: diferença em R$ abaixo disso não gera R19
  limiteJornadaContinuaMinutos: number;  // 360 (v0.8): trecho de trabalho contínuo acima disso, sem intervalo, gera R12
  toleranciaJornadaContinuaMinutos: number; // 10 (09/12, provisório, Q34): a R12 só sai se o trecho passar de limite + tolerância. Analogia com a CLT, art. 58, §1º (variação de até 10 min diários)
  vigenciaGlosaDispensa: string;         // "2026-09" (D5)
  restringirValoresSollo: boolean;       // false (D24, v0.6). true = Sollo recebe null nos valores antes de Fechada (seção 3.7)
  solloOperaEnvio: boolean;              // false (v0.7, revisão de 03/12; D26). false = Fases 1 e 2: o perfil Sollo NÃO cria competência,
                                         // não envia arquivos, não processa (em nenhum status), não envia e não vê a T03. true = Fase 3 em diante
}
```

### 3.3 Cadastros

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/contratos/{contratoId}/cargos` | todos | Cargos com o valor vigente e os requisitos |
| POST | `/contratos/{contratoId}/cargos/{cargoId}/valores` | G | Nova vigência de valores. Body: `{ valorPosto, remuneracao, vaDia, vigenteDesde }`. Encerra automaticamente a anterior em `vigenteDesde − 1 dia`. Responde 422 se `vigenteDesde` não for posterior ao início da vigência atual. Responde **200** com o `CargoDto` atualizado |
| PUT | `/contratos/{contratoId}/cargos/{cargoId}/requisitos` | G | Atualiza os requisitos (Anexo I) |
| GET | `/contratos/{contratoId}/colaboradores` | O F G L | Lista com busca (`?q=nome-ou-matricula`) e filtros (`?cargoId=`, `?ativo=`) |
| GET | `/colaboradores/{colaboradorId}` | O F G L | Detalhe, com qualificações e histórico de matrículas |
| PUT | `/colaboradores/{colaboradorId}/qualificacoes` | O F G | Atualiza as qualificações comprovadas (usadas pela R07) |

```ts
interface CargoDto {
  id: string; nome: string; aliases: string[];
  valorVigente: { valorPosto: number; remuneracao: number; vaDia: number; vigenteDesde: string; vigenteAte: string | null };
  requisitos: { escolaridade: "Medio" | "Tecnico" | "Superior" | "PosGraduacao";
                exigeRegistroProfissional: boolean; exigeIdiomaAvancado: boolean;
                experienciaMesesMin: number; experienciaAdmPublicaMesesMin: number; cursos: string[] };
}

interface ColaboradorDto {
  id: string; cpfMascarado: string; nome: string; matriculas: string[];
  cargoAtual: { id: string; nome: string } | null;
  admissao: string | null; demissao: string | null;   // admissao é null quando o cartão de ponto não a trouxe legível (nunca se inventa data)
  qualificacoes: { escolaridade: CargoDto["requisitos"]["escolaridade"]; registroProfissional: boolean;
                   idiomaAvancado: boolean; experienciaMeses: number; experienciaAdmPublicaMeses: number;
                   comprovanteArquivoIds: string[] };
}
```

### 3.4 Competências e transições de status

| Método | Rota | Perfis | Transição / descrição |
|---|---|---|---|
| GET | `/contratos/{contratoId}/competencias` | todos | Lista (`CompetenciaResumoDto[]`) |
| POST | `/contratos/{contratoId}/competencias` | S O F G | Cria em `Rascunho`. Na Fase 1 quem cria é a fiscalização (v0.7). Body: `{ mes: "2026-09" }`. Responde **`201 Created`** com `CompetenciaDetalheDto` e o header `Location: /api/v1/competencias/{id}`, ou 409 se já existir |
| GET | `/competencias/{id}` | todos | `CompetenciaDetalheDto` |
| POST | `/competencias/{id}/processar` | S O F G | Importa os arquivos e roda as regras (seção 3.6). Permitido em `Rascunho`, `EmSaneamento` e `Respondida` |
| POST | `/competencias/{id}/enviar` | S O F G | `Rascunho → Enviada`. Exige planilha e ponto processados **sem erro de layout**. Na Fase 1 a fiscalização envia e em seguida inicia a conferência (v0.7) |
| POST | `/competencias/{id}/iniciar-conferencia` | O F G | `Enviada → EmConferencia` |
| POST | `/competencias/{id}/enviar-saneamento` | O F G | `EmConferencia → EmSaneamento`. Body: `{ numeroOficio?: string }`. Exige ao menos uma pendência `Aberta` |
| POST | `/competencias/{id}/responder` | S | `EmSaneamento → Respondida`. Exige que todas as pendências `Aberta` tenham ao menos uma interação da Sollo |
| POST | `/competencias/{id}/reabrir-saneamento` | O F G | `Respondida → EmSaneamento` (nova rodada) |
| POST | `/competencias/{id}/fechar` | G | `EmConferencia` ou `Respondida → Fechada`. **Bloqueia** se houver pendência `Aberta` ou `Respondida` |
| POST | `/competencias/{id}/autorizar-nf` | G | `Fechada → NfAutorizada`. Congela o valor da medição |
| POST | `/competencias/{id}/nota-fiscal` | S | `NfAutorizada → NfRecebida`. `multipart`: arquivo + `{ numero, valor, emitidaEm }`. Responde 422 se o valor for diferente do autorizado |
| POST | `/competencias/{id}/encaminhar-sei` | O F G | `NfRecebida → EncaminhadaSei`. Body: `{ numeroProcessoSei }` |

**Resposta das transições (todas as rotas POST acima, exceto a criação e `processar`):** **200** com o `CompetenciaDetalheDto` já com o novo `status` e as novas `acoesPermitidas`; **403** se o perfil não pode; **409** se o status atual não permite a transição; **422** se a regra da transição falha (por exemplo, `enviar` sem planilha ou ponto processados, ou com erro de layout), com a mensagem em `detail`. Ordem de implementação: `enviar` e `iniciar-conferencia` logo depois do `processar` (etapa 2); as demais na etapa 4.

```ts
interface CompetenciaResumoDto {
  id: string; mes: string; status: StatusCompetencia;
  acoesPermitidas: AcaoCompetencia[]; // v0.7 (revisão de 03/12): movido do Detalhe para o Resumo, para a T02 decidir o clique sem chamada extra
  valoresRestritos: boolean; // true = restrição aplicada (só se o contrato tiver restringirValoresSollo = true; padrão false, v0.6). Os campos de valor vêm null por RESTRIÇÃO
  totais: { valorCheio: number; totalFaturavel: number; glosa: number } | null; // null também quando ainda não processada
  pendencias: { abertas: number; respondidas: number; total: number };
  atualizadaEm: string;
}

interface CompetenciaDetalheDto extends CompetenciaResumoDto {
  contratoId: string; diasNoMes: number;
  numeroOficio: string | null; numeroNf: string | null; numeroProcessoSei: string | null;
  arquivos: ArquivoDto[];
  ultimoProcessamento: ResultadoProcessamentoDto | null;
  imr: { pontos: number; descontoPercentual: number } | null;
  historico: { de: StatusCompetencia | null; para: StatusCompetencia; por: string; em: string }[];
  // acoesPermitidas: herdado do Resumo (v0.7). Ex.: ["processar","enviar"]. O front usa para habilitar os botões
}
```

**Restrição de valores** (vale para todos os DTOs; **só com `restringirValoresSollo = true`**, padrão `false` desde a v0.6): quando o usuário é **Sollo** e o status é **anterior a `Fechada`**, o **backend** envia `totais: null`, `imr: null` e os campos de valor da seção 3.7 como `null`. Veja a seção 3.7.

```ts
```

> `acoesPermitidas` é calculado pelo backend a partir do status e do perfil. **O front não reimplementa a máquina de estados**: só mostra os botões que vêm nessa lista.

### 3.5 Arquivos

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| ~~GET~~ | ~~`/modelos/planilha-medicao`~~ | — | **Removido na v0.7** (D18). Volta, se for o caso, com a grade da Fase 3 |
| POST | `/competencias/{id}/arquivos/planilha` | S O F G | `multipart`, 1 xlsx **no layout atual da Sollo**. Substitui a versão anterior (a antiga continua guardada) |
| POST | `/competencias/{id}/arquivos/ponto` | S O F G | `multipart`, 1 PDF: o **PDF único** com os cartões de ponto e os atestados escaneados (Q9). Calcula o SHA-256 (D1). O arquivo é guardado **sem alteração** |
| POST | `/competencias/{id}/arquivos/anexos` | S O F G | `multipart`, **um arquivo por chamada**, PDF ou imagem, com os campos `tipoAnexo` (obrigatório), `colaboradorId` (opcional) e `data` (opcional, `AAAA-MM-DD`). Serve para os documentos que **não** vêm no PDF único: e-mails de dispensa e de compensação, TRCT, comprovantes de qualificação. **Não exige mais nome padronizado** (v0.7) |
| GET | `/competencias/{id}/arquivos` | todos | Lista (`?tipo=Anexo`) |
| GET | `/arquivos/{arquivoId}/download` | todos | `{ url, expiraEm }` (URL temporária). Para abrir uma página específica de um PDF, o front acrescenta `#page=N` à URL |
| DELETE | `/arquivos/{arquivoId}` | S O F G | Só em `Rascunho`. É exclusão lógica |

```ts
interface ArquivoDto {
  id: string; tipo: TipoArquivo; tipoAnexo: TipoAnexo | null; nomeOriginal: string;
  tamanhoBytes: number; sha256: string; versao: number; vigente: boolean;
  colaboradorId: string | null; data: string | null; // informados no envio do anexo (v0.7)
  colaborador: ColaboradorRefDto | null;             // v0.7 (03/12): o mesmo colaborador, com nome, para a lista mostrar de quem é
  enviadoPor: string; enviadoEm: string;
}
```

**Detalhes do upload e do processamento** (v0.7, 03/12):
- no `multipart/form-data`, o arquivo vai no campo **`arquivo`**; os demais campos do anexo vão como `tipoAnexo`, `colaboradorId` e `data`;
- `POST /competencias/{id}/processar` sem planilha vigente **ou** sem PDF vigente responde **422** (`ProblemDetails` com a mensagem do que falta);
- os dois `PUT` da seção 3.5-A respondem **200** com o item atualizado (`VinculoLinhaPlanilhaDto` ou `PaginaAnexaDto`);
- `GET /contratos/{id}/colaboradores?q=` segue a paginação padrão (`{ items, page, pageSize, total }`);
- a T03 mostra as áreas de envio quando o `acoesPermitidas` da competência contém `"processar"`: é a mesma permissão de enviar arquivos.

Regras de upload:
- tamanho máximo: **300 MB** para o PDF único (08/12: era 100 MB; novembro, com ponto, coberturas e atestados escaneados juntos, passou disso. O de agosto tem 473 páginas), **20 MB** para a planilha e 10 MB por anexo;
- tipos aceitos: `.xlsx` para a planilha, `.pdf` para o ponto, `.pdf/.jpg/.png` para anexos. O backend confere também a **assinatura do conteúdo** (não só a extensão);
- upload aceito em `Rascunho`, `EmSaneamento` e `Respondida`; fora deles, **409**;
- respostas: **201** com o `ArquivoDto` quando o arquivo é novo; **200** com o `ArquivoDto` existente quando o SHA-256 já foi enviado para a mesma competência (não cria versão nova). O front trata os dois como sucesso;
- planilha e ponto têm **uma versão vigente** por competência; enviar um arquivo novo cria a versão N+1 e desativa a anterior. Reenviar o hash de uma versão antiga ou excluída **reativa** essa versão. Excluir a versão vigente **não reativa** outra automaticamente: a competência fica sem aquele arquivo até um novo envio;
- **download:** `GET /arquivos/{id}/download` exige login, confere o contrato e registra o `LogAcesso`. Devolve `{ url, expiraEm }`. A `url` é temporária (5 minutos) e funciona **sem** o cabeçalho `Authorization`, para abrir num `iframe` ou numa aba nova. Com o armazenamento local, ela aponta para a própria API; no deploy, para o bucket. O front só usa a `url` recebida, sem montá-la;
- **armazenamento (D23):** o backend grava os arquivos por meio de uma interface. No desenvolvimento, uma pasta local fora do repositório; no deploy (etapa 6), um bucket privado. A URL de download é sempre temporária.

### 3.5-A Vínculos: linhas da planilha e páginas anexas (v0.7)

São gerados pelo processamento (seção 3.6) e confirmados pela fiscalização na T03. **Confirmações sobrevivem ao reprocessamento:**
- uma linha da planilha confirmada grava o nome como **nome alternativo** do colaborador; no mês seguinte, o mesmo nome é ligado sozinho (`Confirmado`);
- uma página anexa confirmada ou descartada fica guardada pela chave (SHA-256 do PDF + página).

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/competencias/{id}/planilha/vinculos` | O F G L (S na Fase 2) | `VinculoLinhaPlanilhaDto[]`. Filtro `?status=Sugerido` |
| PUT | `/competencias/{id}/planilha/vinculos/{vinculoId}` | O F G | Body `{ colaboradorId }`. Confirma o vínculo e grava o nome alternativo. 422 se o colaborador já estiver ligado a outra linha da mesma planilha |
| POST | `/competencias/{id}/planilha/vinculos/confirmar-lote` | O F G | Body `{ minimoSimilaridade: number }` (de 0,70 a 1,00; menos que 0,70 → 400). Confirma, **numa só transação**, todas as linhas `Sugerido` cuja melhor sugestão tem similaridade ≥ ao mínimo (sugestões por matrícula contam pela similaridade do nome), **com um único candidato** e sem disputa entre linhas pelo mesmo colaborador. Grava o nome alternativo e a auditoria de cada uma. Resposta **200** `{ confirmados: number, ignorados: number }`. 409 fora de Rascunho, EmSaneamento e Respondida. O front mostra a contagem antes (cálculo pelas sugestões da lista) e pede confirmação |
| POST | `/competencias/{id}/planilha/vinculos/{vinculoId}/cadastrar-colaborador` | O F G | **v0.8.** Para a linha **sem cartão de ponto** (por exemplo, demitido no começo do mês): cria o colaborador a partir da linha e confirma o vínculo, numa transação. Body `{ cpf: string }` (11 dígitos, com dígito verificador válido; a fiscalização tira da folha ou do TRCT). Nome, matrícula, cargo, admissão e demissão vêm da linha. Resposta **201** com o `VinculoLinhaPlanilhaDto` já `Confirmado`. **400** se o CPF for inválido (tamanho, dígito verificador ou todos os dígitos iguais). **409** em dois casos, distinguidos pelo campo `codigo` do `ProblemDetails` (09/12): `"CPF_EXISTENTE"`, com `colaborador: ColaboradorRefDto` (quem já tem o CPF), e a tela oferece "Ligar a este colaborador", que é o `PUT` acima; ou `"STATUS_INVALIDO"`, quando a competência não está em `Rascunho`, `EmSaneamento` ou `Respondida`, e a tela só mostra a mensagem. **422** se a linha já estiver confirmada ou se o cargo da linha não for reconhecido. Auditado. O CPF nunca volta na resposta, só `cpfMascarado`. CPF com todos os dígitos iguais é recusado (400). **A linha só entra no cálculo no próximo processamento**, como no `PUT` de vínculo; a T03 avisa "Processe de novo para incluir a linha" |
| GET | `/competencias/{id}/paginas-anexas` | O F G L (S na Fase 2) | `PaginaAnexaDto[]`. Filtro `?status=` e `?colaboradorId=`. **10/12 (3c-C):** `?tipo=` (nome do enum `TipoAnexo`; "comparecimento" inclui declaração e comparecimento no DP) e `?q=` (só com `status=SemSugestao`: busca por número da página, data lida, título e tipo; busca por nome é a B5, ainda em proposta) |
| GET | `/competencias/{id}/documentos-por-colaborador` | O F G L (S na Fase 2) | **v0.8.** `DocumentosColaboradorDto[]`: um item por colaborador que tem **dia exigindo documento** ou **página anexa** sugerida ou confirmada. Filtro `?situacao=SemDocumento` (colaboradores com pelo menos um dia nessa situação). **Calculado na leitura:** reflete as confirmações feitas na T03 sem precisar reprocessar. Ordem: primeiro quem tem dia `SemDocumento` ou `Sugerido`, depois nome. Segue o mesmo filtro das regras de documento: abono de horas em dia trabalhado não aparece (Q33, 09/12) |
| PUT | `/competencias/{id}/paginas-anexas/{paginaId}` | O F G | Body `{ colaboradorId: string \| null, tipoAnexo: TipoAnexo \| null, descartar: boolean, datas?: string[] \| null, devolver?: boolean }`. **10/12 (3c-C, B6):** `devolver = true` faz a página voltar a `SemSugestao`, sem dono e sem `datas` (serve para "Não é deste colaborador" e para **desfazer um descarte**); **400** se vier junto com `descartar`, `colaboradorId` ou `datas`; auditado. O descarte, portanto, **pode ser desfeito**. **v0.8:** `datas` (opcional) diz **quais dias** a página comprova, escolhidos nos quadradinhos da T03; sem `datas`, o backend liga a página aos dias pelo tipo e pela proximidade, como antes. **422** se alguma data não tiver ocorrência do colaborador que exija documento. **400** se vier `descartar = true` com `datas` (09/12). Confirmar **sem** `datas` roda a ligação automática **na hora**, para o dia já aparecer como `Comprovado` sem reprocessar (09/12). Confirma (com `colaboradorId`), troca o colaborador ou descarta a página. **400** se vier `descartar = true` junto com `colaboradorId`, ou se não vier nenhum dos dois. **409** se a competência não estiver em `Rascunho`, `EmSaneamento` ou `Respondida` (vale também para o `PUT` de vínculos da planilha). **422** se o colaborador já estiver confirmado em outra linha (inclusive quando duas confirmações simultâneas disputam o mesmo colaborador). `?colaboradorId=` casa com o dono confirmado ou, sem confirmação, com o sugerido |

```ts
interface ColaboradorRefDto { id: string; nome: string; cpfMascarado: string; matricula: string }

interface VinculoLinhaPlanilhaDto {
  id: string;
  linhaPlanilha: number;              // número da linha no Excel, para a fiscalização achar
  nomeNaPlanilha: string;
  matriculaNaPlanilha: string | null;
  cargoNaPlanilha: string | null;
  status: StatusVinculo;              // Confirmado | Sugerido | SemSugestao
  colaborador: ColaboradorRefDto | null;   // o confirmado, ou o sugerido quando status = Sugerido
  sugestoes: (ColaboradorRefDto & { similaridade: number })[]; // até 3, similaridade de 0 a 1
  observacaoOficio: { pendenciaId: string; texto: string } | null; // 09/12 (3c-B): anotação da fiscalização que vai ao ofício
}

// 09/12 (3c-B, pedido do piloto: linha de demitido sem cartão)
// PUT /competencias/{id}/planilha/vinculos/{vinculoId}/observacao   (O F G)  body { texto: string | null }
// - texto preenchido: cria (ou atualiza) uma pendência regra "Manual", natureza "Esclarecimento", seção 2 do ofício,
//   título "Linha {n} da planilha", texto = o da fiscalização. colaboradorId = o do vínculo, se houver. Auditado.
// - texto null: remove a observação (a pendência sai, se ainda estiver Aberta; senão 409).
// - A linha com observação deixa de contar em "nomes pendentes" e aparece como "Anotada para o ofício".
// - 409 com status errado (mesma regra do PUT de vínculos); 400 com texto vazio ou acima de 2.000 caracteres.
// É uma antecipação estreita do POST de pendência manual (etapa 4), presa à linha da planilha.

interface PaginaAnexaDto {
  id: string;
  arquivoId: string;                  // o PDF único
  paginaInicial: number; paginaFinal: number; // só agrupa páginas consecutivas com o MESMO dono sugerido; sem sugestão = uma página por item
  status: StatusVinculo;              // Sugerido | SemSugestao | Confirmado | Descartado
  colaboradorSugerido: ColaboradorRefDto | null; // ver "Como o dono da página é sugerido", abaixo
  origemSugestao: OrigemSugestao | null;         // null quando não há sugestão
  colaborador: ColaboradorRefDto | null;         // depois de confirmado
  tipoAnexo: TipoAnexo | null;        // informado na confirmação (atestado médico, de comparecimento...)
  datas: string[];                    // v0.8: dias que a página comprova (vazio enquanto não confirmada)
  tituloDetectado: string | null;     // 10/12 (3c-C, B3): título curto lido no topo da página ("Declaração de comparecimento"). null = página imagem ou sem título. Nunca o texto da página
  tipoDetectado: TipoAnexo | null;    // 10/12 (3c-C, B3): deduzido do título e das palavras da página; desempata a ligação automática
  datasLidas: string[];               // 09/12 (3c-B): datas do mês encontradas no TEXTO da página (ex.: "no dia 23/11/2026"); vazio se a página é imagem. A ligação automática prefere esses dias aos da proximidade
}

// v0.8: GET /competencias/{id}/documentos-por-colaborador (T03, aba Atestados)
interface DocumentosColaboradorDto {
  colaborador: ColaboradorRefDto;
  resumo: string;                     // frase pronta, sem nome: "3 dias de atestado no ponto (04, 05 e 06/11): 1 comprovado, 1 com página sugerida, 1 sem documento"
  cartao: { arquivoId: string; paginaPdf: number } | null;   // para mostrar o cartão AO LADO do atestado
  dias: {                             // só os dias com ocorrência que exige documento, em ordem
    data: string; tipo: TipoOcorrencia; fracao: 1 | 0.5;
    situacao: SituacaoDocumento;      // nunca "NaoExige" aqui
    paginaAnexaIds: string[];         // páginas confirmadas ou sugeridas para o dia
    anexoIds: string[];               // "Outros documentos" ligados ao dia
  }[];
  paginas: PaginaAnexaDto[];          // sugeridas ou confirmadas para este colaborador
  contagens: { comprovados: number; sugeridos: number; semDocumento: number };
}
```

As **páginas sem sugestão** não pertencem a ninguém e continuam vindo só de `GET /paginas-anexas?status=SemSugestao`. Na T03, elas ficam num grupo próprio, como hoje.

**Como o vínculo da planilha é feito**, nesta ordem, parando no primeiro que encontrar:
1. nome normalizado (sem acento, maiúsculas, **sem pontuação** como ponto, vírgula, hífen e apóstrofo, espaços únicos) idêntico ao nome do cartão de ponto ou a um nome alternativo já confirmado → `Confirmado`;
2. matrícula idêntica a uma matrícula conhecida do colaborador → `Sugerido` (não confirma sozinho, porque matrícula diverge entre as fontes, D10);
3. nome parecido (similaridade ≥ 0,85) → `Sugerido`;
4. nada → `SemSugestao`.

Um colaborador só pode estar ligado a **uma** linha da planilha na competência.

**Como o dono de uma página anexa é sugerido** (revisão de 03/12). A inspeção do PDF de agosto mostrou que os 273 cartões vêm **todos primeiro** (págs. 1–273) e as 200 páginas de documentos **todas no fim** (págs. 274–473). A posição, portanto, não indica o dono. A ordem passa a ser, parando no primeiro que der resultado único:
1. o texto da página contém o **CPF** de exatamente um cartão da competência → `Sugerido`, `origemSugestao: "Cpf"`;
2. o texto contém o **nome normalizado** (ou um nome alternativo confirmado) de exatamente um colaborador → `Sugerido`, `"Nome"`;
3. o texto contém o **primeiro e o último nome** de exatamente um colaborador, como palavras inteiras → `Sugerido`, `"NomeParcial"`. Acrescentado em 03/12: em agosto, esse nível cobre mais 23 páginas;
4. **busca tolerante** do Conferidor (`docs/03`, seção 6), com **dono único** → `Sugerido`, `"NomeAproximado"`. Em agosto, mais 16 páginas; empate = sem sugestão (07/12);
5. página **escaneada** entre duas páginas com o **mesmo dono**, num arquivo em ordem alfabética (≥ 80% dos pares em ordem) → `Sugerido`, `"OrdemAlfabetica"`. Em agosto, 2 páginas. Faixas com vários candidatos **não** geram sugestão (07/12);
6. a página está **entre dois cartões** → dono do cartão anterior, `"Posicao"` (em agosto, nunca acontece);
7. página sem texto (scan) fora do caso 5, sem candidato ou com **mais de um** candidato → `SemSugestao`, e a fiscalização escolhe.

Medição em agosto/2026 (178 páginas com texto, 22 sem): CPF 15, nome 57, nome parcial cerca de 23, sem sugestão cerca de 83 com texto, mais as 22 sem texto. **A sugestão é ajuda, não decisão:** toda página precisa da confirmação da fiscalização.

A leitura do texto serve **só para a comparação, em memória**. O sistema não guarda o texto dos atestados e não faz OCR das páginas escaneadas.

### 3.6 Processamento

`POST /competencias/{id}/processar` → `200 ResultadoProcessamentoDto`

No MVP o processamento é **síncrono**. São cerca de 273 cartões, e o processamento deve levar poucos segundos. Se passar de 30 s, migramos para fila e job (`202` + `GET /processamentos/{id}`) sem mudar o DTO.

Passos, na ordem (v0.7):
1. **Ler o PDF único com PdfPig.**
   - Páginas de **cartão de ponto**: cabeçalho (com o **CPF**, que identifica o colaborador e cria ou atualiza o cadastro), dias e rodapé. Cartões que não puderem ser lidos geram aviso, e o processamento continua.
   - Páginas que **não são cartão** (atestados e outros documentos, escaneados ou digitais): viram **páginas anexas**, com o colaborador **sugerido pelo CPF ou pelo nome encontrado no texto da página** (seção 3.5-A, revisão de 03/12).
2. **Ler a planilha atual da Sollo** (D18). Localizar a aba e a linha de cabeçalho **pelos títulos das colunas**. Ler, por linha, o cadastro (nome, matrícula, cargo, admissão, demissão, VT), os lançamentos do mês (falta em dias, horas e minutos, cobertura), as colunas que a Sollo calculou e a observação. Erros de **estrutura** (cabeçalho ou coluna obrigatória ausente) **interrompem** o processamento; problemas de uma linha só geram aviso.
3. **Vincular as linhas da planilha aos colaboradores** (seção 3.5-A).
4. Ligar os anexos às ausências.
5. Conciliar as coberturas (`Cob.:` × `Sub.:`).
6. Calcular as linhas da medição (C01–C05), comparando com o que a Sollo calculou (R19).
7. Rodar as regras R01–R20 e gerar ou atualizar as pendências (seção 3.8, *identidade*).
8. Calcular o IMR automático (C06).

**Na etapa 2, só os passos 1 a 3 estão implementados.** Os campos de pendências do resultado vêm zerados até a etapa 3.

```ts
interface ResultadoProcessamentoDto {
  id: string; executadoEm: string; executadoPor: string; duracaoMs: number;
  sucesso: boolean;                 // false = erro de layout bloqueante
  errosLayout: ErroImportacaoDto[]; // bloqueiam o envio
  avisosImportacao: ErroImportacaoDto[];
  contagens: { colaboradoresPlanilha: number; cartoesLidos: number; diasLidos: number;
               ocorrencias: number; coberturas: number; anexosVinculados: number; anexosSemVinculo: number;
               // v0.7
               paginasPdf: number;
               linhasPlanilhaConfirmadas: number; linhasPlanilhaPendentes: number;     // pendentes = Sugerido + SemSugestao
               paginasAnexasConfirmadas: number; paginasAnexasPendentes: number;
               cartoesSemAssinatura: number };
  pendencias: { novas: number; mantidas: number; resolvidasPorReprocessamento: number;
                porRegra: Record<RegraId, number> };
}

interface ErroImportacaoDto {
  arquivo: "Planilha" | "Ponto" | "Anexo";
  local: string;      // "Planilha linha 37, coluna FALTA (DIA)", "Ponto pág. 42", "anexo email-dispensa.pdf"
  codigo: string;     // ver seção 5
  mensagem: string;   // texto em português, pronto para exibir
}
```

### 3.7 Medição e colaborador na competência

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/competencias/{id}/medicao` | todos* | Linhas paginadas. Filtros: `?q=`, `?cargoId=`, `?comPendencia=true`, `?comGlosa=true`, `?regra=R01`. Ordenação `?sort=` (por exemplo `-glosa`, `nome`, `-semaforo`). **Sem `sort`, o padrão é `-semaforo`** (vermelho, amarelo, verde), depois nome. `pendenciasAbertas` conta as pendências `Aberta` e `Respondida`; o semáforo fica vermelho só com severidade `Pendencia` (07/12) |
| GET | `/competencias/{id}/medicao/totais` | todos* | Totais e contagens por cargo |
| GET | `/competencias/{id}/colaboradores/{colaboradorId}` | todos* | **Visão completa do colaborador no mês** (tela T06) |
| GET | `/competencias/{id}/ausencias` | todos* | **v0.8.** `AusenciaDiaDto[]`, um item por **dia de ausência** de cada titular (dia inteiro ou meio período). Filtros: `?resultado=Glosa\|SemGlosa\|Pendente`, `?q=` (nome), `?cargoId=`, `?data=`. Ordem: `Pendente`, depois `Glosa`, depois `SemGlosa`; dentro de cada grupo, data e nome. Lista simples, sem paginação. **A Sollo com `valoresRestritos` também acessa** e pode filtrar por `resultado` (09/12): o resultado e a explicação são fatos de que ela precisa para responder; só `valorGlosa` vem `null` |

\* **Visibilidade para a Sollo (decidido em 16/10, detalhado na v0.2; tornado opcional na v0.6):** a restrição abaixo **só se aplica quando o parâmetro do contrato `restringirValoresSollo` é `true`**. O padrão é `false` (D24), e nesse caso a Sollo vê tudo e `valoresRestritos` vem `false`. Com o parâmetro ligado: antes de `Fechada`, a Sollo vê **os fatos** (faltas, coberturas, ocorrências, pendências e o valor contratual do posto). **Não vê o resultado da conferência**, ou seja, nada que permita calcular a glosa ou o IMR.
- **O backend envia `null`** nestes campos: `CompetenciaResumoDto.totais`, `CompetenciaDetalheDto.imr`, `LinhaMedicaoDto.totalPosto`, `LinhaMedicaoDto.glosa`, `PendenciaDto.pontosImr`, `PendenciaDto.glosaSugerida` e `AusenciaDiaDto.valorGlosa` (v0.8). O endpoint `/medicao/totais` devolve **403**.
- **O backend** envia `valoresRestritos: true` na competência sempre que aplicar essa restrição.
- **O front** decide a exibição pelo `valoresRestritos` da competência, e **não** pelo perfil nem pelo status:
  - `valoresRestritos: true` → "Restrito";
  - `valoresRestritos: false` e campo `null` → "Não processada" (totais) ou "—" (campos sem valor, como `pontosImr` de uma regra que não gera IMR).

  Não basta esconder no front: o JSON pode ser lido no navegador.
- A partir de `Fechada`, a Sollo vê tudo. Isso evita negociação de valor durante a conferência.

```ts
interface LinhaMedicaoDto {
  id: string; colaborador: { id: string; nome: string; cpfMascarado: string; matricula: string };
  cargo: { id: string; nome: string };
  valorPosto: number; remuneracao: number;
  diasFaturados: number; faltaDias: number; faltaHoras: number; faltaMinutos: number; coberturaDias: number;
  totalPosto: number | null; glosa: number | null;  // C01, C02. null para a Sollo antes de Fechada
  optanteVt: boolean; vtValor: number; vaDia: number; vaDias: number; vaTotal: number; // C03
  salarioBruto: number; provisoes: { decimoTerceiro: number; ferias: number; fgtsRescisao: number; grupoA: number; total: number }; // C04, C05
  pendenciasAbertas: number;
  semaforo: "Verde" | "Amarelo" | "Vermelho";   // verde = nada; amarelo = só avisos; vermelho = pendência aberta
  ajustada: boolean;                            // há AjusteManual em algum campo
}

// GET /competencias/{id}/medicao/totais (403 para a Sollo antes de Fechada)
interface TotaisMedicaoDto {
  totais: { valorCheio: number; totalFaturavel: number; glosa: number } | null; // null = ainda não processada
  porCargo: { cargo: { id: string; nome: string }; colaboradores: number;
              valorCheio: number; totalFaturavel: number; glosa: number }[];
  porRegra: { regra: RegraId; pendencias: number; glosa: number }[];   // 07/12 (etapa 3a). Usado na T04 e na T08
}

// 08/12: responde 200 se o colaborador tem linha OU cartão na competência (o caso da R14 precisa abrir na T06).
// 404 só se não tiver nenhum dos dois.
interface ColaboradorCompetenciaDto {
  colaborador: { id: string; nome: string; cpfMascarado: string; cargo: { id: string; nome: string } | null }; // 08/12: sempre presente, inclusive sem linha
  linha: LinhaMedicaoDto | null;                // 08/12: null = cartão sem linha na planilha (R14)
  cartao: { layout: "Simples" | "Estendido"; lotacao: string; jornada: string; assinado: boolean;
            rodape: { diasTrabalhados: number; saldoMes: string; faltas: number; faltasInjustificadas: number | null; faltasJustificadas: number | null } | null; // 08/12: null = rodapé ilegível; a tela mostra "não lido"
            paginaPdf: number; arquivoId: string } | null;
  dias: DiaPontoDto[];                          // 28 a 31 itens
  ocorrencias: OcorrenciaDto[];
  coberturasRecebidas: CoberturaDto[];          // alguém cobriu este colaborador
  coberturasRealizadas: CoberturaDto[];         // este colaborador cobriu alguém (feristas)
  anexos: ArquivoDto[];                         // "Outros documentos" enviados com este colaborador
  paginasAnexas: PaginaAnexaDto[];              // 07/12: páginas do PDF único sugeridas ou confirmadas para este colaborador
  pendencias: PendenciaDto[];
  ajustes: AjusteManualDto[];
  ausencias: AusenciaDiaDto[];                  // v0.8: as ausências do colaborador no mês, com o resultado de cada dia
}

// v0.8: GET /competencias/{id}/ausencias e ColaboradorCompetenciaDto.ausencias
interface AusenciaDiaDto {
  data: string;
  titular: { id: string; nome: string; cargo: { id: string; nome: string } | null };
  motivo: TipoOcorrencia | "SemRegistro" | "NaoReconhecido"; // "SemRegistro" = dia útil sem batida e sem ocorrência (inclui "sem marcação"; a explicacao distingue, 09/12); "NaoReconhecido" (09/12) = há observação no ponto, mas o motivo não foi reconhecido (PONTO_OCORRENCIA_DESCONHECIDA)
  fracao: 1 | 0.5;
  documento: SituacaoDocumento;                 // o atestado, declaração ou e-mail do dia
  exigeCobertura: boolean;                      // false: meio período abonado (R10), férias isentas (R17), compensação
  tratamento: Tratamento;                       // como o dia ficou: Cobertura | Dispensa | Compensacao | SemCobertura
  cobertura: {
    substituto: { id: string | null; nome: string };
    status: StatusConciliacaoCobertura;         // Conciliada = aparece nos dois cartões
    emDobro: boolean;                           // R21
    requisitoOk: boolean | null;                // R07; null = não avaliado
    cartao: { arquivoId: string; paginaPdf: number } | null; // 09/12 (3c-B): página do cartão de QUEM COBRIU; null se não achado
  } | null;
  dispensa: { anexoId: string } | null;         // 10/12 (3c-C, B7): o e-mail da chefia ligado ao dia, quando o tratamento é Dispensa ou Compensacao
  resultado: ResultadoAusencia;                 // ver a tabela abaixo
  explicacao: string;                           // frase pronta, sem nome: "Coberto, confirmado no ponto de quem cobriu: sem glosa."
  valorGlosa: number | null;                    // valor do dia (E/d, ou a fração). null quando resultado = SemGlosa, ou quando valoresRestritos
  pendenciaIds: string[];                       // pendências ligadas ao dia (R01, R02, R05, R06, R08, R21...)
}
```

**Como o resultado do dia é decidido** (o sistema **sugere**; a decisão final continua sendo da fiscalização, `docs/01` 6.1):

| Situação do dia | `resultado` | Por quê |
|---|---|---|
| Cobertura `Conciliada`, sem cobertura em dobro | `SemGlosa` | Posto ocupado e comprovado nos dois cartões |
| Não exige cobertura (meio período abonado, férias isentas pela R17, compensação comprovada) | `SemGlosa` | D14, R17, R04 |
| Dispensa **com** e-mail | `Glosa` | D5: dispensa paga só o serviço prestado; sem IMR (R03) |
| Sem cobertura e sem dispensa | `Glosa` | R01 (mais o IMR) |
| Cobertura `SoTitular`, `SoSubstituto` ou `Divergente`, cobertura em dobro, dispensa ou compensação **sem** o e-mail | `Pendente` | Depende de documento ou esclarecimento da empresa (R02, R04, R05, R06, R21). Se a empresa não comprovar, vira `Glosa` |
| **Qualquer** dia com pendência de cobertura **em aberto** (R05, R06 ou R21), mesmo com status `Conciliada` (09/12) | `Pendente` | A pendência prevalece sobre o status da conciliação |

O `resultado` é recalculado a cada leitura a partir do último processamento e das confirmações. Não muda a linha da medição: quem muda valores é o processamento ou o ajuste manual.

**A soma não fecha com a glosa da linha, e isso é esperado** (09/12). `valorGlosa` é só o valor **do dia** (E ÷ dias do mês × fração, 2 casas). A glosa da linha (C02 = E − P) inclui também horas e minutos de falta (M, N), o VT, os dias fora do vínculo (admissão ou demissão no mês), o caso em que a planilha prevalece sobre o ponto e os arredondamentos. As duas só coincidem no caso limpo (mês inteiro, ponto prevalecendo, sem horas, minutos nem VT). A T05 mostra a soma dos dias com a nota "valor dos dias de ausência; a glosa da linha inclui horas, minutos e outros ajustes".

interface DiaPontoDto {
  data: string; diaSemana: string; posto: string; carga: string | null;
  batidas: { hora: string; ajustada: boolean }[];   // 0 a 4
  saldoNegativo: string | null; saldoPositivo: string | null; bancoSaldo: string | null;
  observacaoBruta: string | null;                    // texto exatamente como no PDF
  tipoInterpretado: TipoOcorrencia | "FolgaEscala" | "Feriado" | "Normal" | "SemRegistro";  // "Feriado": 07/12
  cobertura: { tipo: "Cob" | "Sub"; nomeLido: string; colaboradorId: string | null } | null;
}

interface OcorrenciaDto {
  id: string; origem: OrigemOcorrencia; tipo: TipoOcorrencia;
  dataInicio: string; dataFim: string; fracao: 1 | 0.5; horas: number; minutos: number;
  tratamento: Tratamento; substituto: { id: string; nome: string } | null;
  anexoId: string | null;                       // ArquivoDto ("Outros documentos") que comprova a ocorrência
  paginaAnexaId: string | null;                 // 08/12: ou a PaginaAnexa confirmada do PDF único. Os dois podem ser null (R08)
}

interface CoberturaDto {
  id: string; data: string;
  titular: { id: string; nome: string }; substituto: { id: string | null; nome: string };
  motivo: TipoOcorrencia | null; status: StatusConciliacaoCobertura;
  primeiraBatidaSubstituto: string | null;           // R18
}
```

### 3.8 Pendências

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/competencias/{id}/pendencias` | todos | Filtros: `?status=`, `?regra=`, `?colaboradorId=`, `?severidade=`. Ordem padrão: colaborador e data. **Lista simples, sem paginação** no MVP (algumas centenas por mês) |
| GET | `/pendencias/{pendenciaId}` | todos | Detalhe com as interações |
| POST | `/competencias/{id}/pendencias` | O F G | Cria uma pendência **manual** (`regra: "Manual"`). **Etapa 4.** Body (09/12): `{ colaboradorId?: string, datas: string[], titulo: string, texto: string, secaoOficio: 1 \| 2 \| 3 \| 4, natureza: NaturezaPendencia }`; **400** se faltar `natureza`, `titulo` ou `texto` |
| POST | `/pendencias/{pendenciaId}/interacoes` | S O F G | `multipart`: `{ texto }` + anexos. Uma interação da Sollo muda o status de `Aberta` para `Respondida` |
| POST | `/pendencias/{pendenciaId}/decisao` | O F G | `{ decisao: "Sanada" \| "Mantida" \| "AceitaPelaFiscalizacao", justificativa }`. A justificativa é **obrigatória** em `Mantida` e `AceitaPelaFiscalizacao` |
| POST | `/pendencias/{pendenciaId}/ciente` | F G | Registra o ciente do fiscal (D13) |
| POST | `/pendencias/{pendenciaId}/reabrir` | O F G | Volta para `Aberta`, com justificativa |

```ts
interface PendenciaDto {
  id: string; regra: RegraId; severidade: Severidade; status: StatusPendencia;
  colaborador: { id: string; nome: string; cpfMascarado: string } | null;
  datas: string[];                     // lista de dias afetados
  titulo: string;                      // ex.: "Ausência de cobertura"
  texto: string;                       // texto padrão, já pronto para o ofício
  secaoOficio: 1 | 2 | 3 | 4;          // seção do ofício (estrutura do Ofício 33)
  pontosImr: number | null; indicadorImr: IndicadorImr | null; glosaSugerida: number | null;
  advertencia: boolean;                // 07/12: R12 a partir da 3ª falta de intervalo no mês (Q15). false nas demais regras
  natureza: NaturezaPendencia;         // v0.8 (D32): ver a tabela abaixo
  evidencias: { arquivoId: string; pagina: number; descricao: string }[]; // v0.8: onde ver o problema. Ex.: { cartão, pág. 118, "Cartão de ponto, dia 14/11" }. Sem nome na descrição
  cienteFiscal: { por: string; em: string } | null;
  interacoes: { id: string; autor: string; perfil: Perfil; texto: string; anexos: ArquivoDto[]; em: string }[];
  criadaEm: string; atualizadaEm: string;
}
```

**Identidade da pendência automática:** a chave é `(competenciaId, regra, colaboradorId, datas ordenadas)`. Ao reprocessar:
- se a chave **continua existindo**, a pendência é a mesma, e status e interações são preservados;
- se a chave **sumiu** e a pendência estava `Aberta` ou `Respondida`, ela vira `ResolvidaPorReprocessamento`;
- se surgiu uma chave **nova**, a pendência é criada `Aberta`;
- pendências **manuais** nunca são alteradas pelo reprocessamento.

**Mapa regra → seção do ofício** (estrutura do Ofício 33):

| Seção | Título | Regras |
|---|---|---|
| 1 | Desvio de função / requisito na cobertura | R07 |
| 2 | Complementação de documentação comprobatória | R02, R04, R05, R06, R08, R09 (só a pendência), R13, **R14**, R15, R21. Pendência manual promovida de um aviso (R16, R19, R20) também entra aqui |
| 3 | Ausência de cobertura nos postos | R01, R10 (quando o dia soma inteiro) |
| 4 | Saldo de horas e ausência de intervalo | R11, R12 |

R16, R19, R20 e R30 são avisos para a fiscalização e só entram no ofício se forem promovidos a pendência manual. A R18 foi removida (07/12) e não gera nada.

**Natureza padrão por regra** (v0.8, D32). O backend preenche; a fiscalização pode discordar na decisão (etapa 4):

| Natureza | Regras | Por quê |
|---|---|---|
| `Comprovada` | R01, R09 (a pendência "faturado a mais" e o aviso "faturado abaixo do ponto"), R11, R12, R13, R19, R21 | O ponto ou a própria planilha mostram o problema |
| `Esclarecimento` | R02, R04, R05, R06, R08, R14, R15 | Falta documento ou explicação da empresa |
| `Indicio` | R07 com escolaridade **presumida**, R16, R20, R30 | Sinal que precisa ser verificado. R07 com escolaridade **cadastrada** é `Comprovada` |

**Evidências por regra** (v0.8): R01, R11, R12, R13, R21 e R30 apontam a página do **cartão** (R21, os dois cartões); R05 e R06, os cartões do titular e de quem cobriu; R08, o cartão (e a página sugerida, se houver); R09 e R19 não têm página (são da planilha) e vêm com a lista vazia.

### 3.9 Ajustes manuais

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/competencias/{id}/ajustes` | O F G L | Lista |
| POST | `/competencias/{id}/ajustes` | O F G | Cria. Só antes de `Fechada` |
| POST | `/ajustes/{ajusteId}/reverter` | O F G | Reverte com justificativa. **Não apaga**: cria um registro de reversão |

```ts
interface AjusteManualDto {
  id: string; linhaMedicaoId: string;
  campo: "faltaDias" | "faltaHoras" | "faltaMinutos" | "coberturaDias" | "vaDias" | "vtValor"; // 08/12: camelCase, exatamente estes valores no JSON (como os demais enums do contrato)
  valorCalculado: number; valorAjustado: number; justificativa: string;
  autor: string; em: string; revertido: boolean;
}
```

Os ajustes **sobrevivem ao reprocessamento**. Se o valor calculado mudar depois de um reprocessamento, o ajuste é marcado como `requerRevisao` (um aviso na tela T08).

### 3.10 IMR

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/competencias/{id}/imr` | O F G L (S após `Fechada`) | Itens e total |
| PUT | `/competencias/{id}/imr/{indicador}` | F G | Lança à mão as ocorrências dos indicadores não automáticos (crachá, atraso de verbas, exposição, documentação). Body: `{ ocorrencias, observacao }` |

```ts
interface ImrDto {
  itens: { indicador: IndicadorImr; pontosPorOcorrencia: number; ocorrencias: number; subtotal: number;
           origem: "Automatico" | "Manual"; pendenciaIds: string[]; observacao: string | null;
           ocorrenciasPossiveis: number }[]; // 08/12: pendências ainda não decididas que só contam se a fiscalização as mantiver (hoje só GestaoJornada, Q30). Não entram em `ocorrencias` nem no subtotal
  pontosTotal: number;
  pontosPossiveis: number;    // 08/12: soma de ocorrenciasPossiveis × peso, mostrada à parte na tela
  faixa: number;              // 07/12: número do ajuste do modelo oficial. 0 = tolerância, 1 a 8 = "Ajuste 1" a "Ajuste 8" (D29)
  descontoPercentual: number; valorDesconto: number;
  baseDesconto: number;       // 07/12: valor sobre o qual o percentual incide (Q18-bis)
}
```

### 3.11 Saídas geradas

| Método | Rota | Perfis | Arquivo |
|---|---|---|---|
| POST | `/competencias/{id}/saidas/oficio` | O F G | **Minuta do ofício** (docx), com as pendências `Aberta` agrupadas pelas seções 1 a 4 |
| POST | `/competencias/{id}/saidas/medicao` | O F G | Planilha de medição no **layout atual A–AD** (xlsx) |
| POST | `/competencias/{id}/saidas/imr` | F G | IMR no layout do Anexo IV (xlsx) |
| POST | `/competencias/{id}/saidas/relatorio-pendencias` | O F G | Lista por colaborador, no estilo da "Relação SOLLO" (docx) |

Cada saída é guardada como `ArquivoDto` com `tipo: "SaidaGerada"`, e a chamada devolve esse DTO. O download usa `/arquivos/{id}/download`.

### 3.12 Auditoria

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/auditoria` | G | Filtros: `?usuarioId=`, `?entidade=`, `?de=AAAA-MM-DD`, `?ate=AAAA-MM-DD`. As datas são interpretadas no fuso de Brasília (`America/Sao_Paulo`), com `ate` inclusivo (o dia inteiro). `de` posterior a `ate` → 400. Paginado, do mais recente para o mais antigo |

```ts
interface LogAcessoDto { id: string; usuario: string; perfil: Perfil; acao: string; entidade: string;
                         entidadeId: string | null; finalidade: string | null; ip: string; em: string; }
```

---

## 4. Telas

### Mapa de navegação

```
T01 Login
 └─ T02 Competências
     ├─ T03 Envio (Sollo, em Rascunho)
     └─ T04 Painel da competência
         ├─ T05 Conferência (tabela de colaboradores)
         │   └─ T06 Colaborador no mês
         ├─ T07 Pendências / Saneamento
         └─ T08 Fechamento (totais, IMR, ajustes, saídas, NF)
Menu lateral: T09 Cadastros · T10 Auditoria (Gestor)
```

### T01: Login
- **Perfis:** todos.
- **Conteúdo:** e-mail, senha e o aviso "Ambiente de protótipo: dados anonimizados".
- **API:** `POST /auth/login`.

### T02: Competências
- **Perfis:** todos.
- **Conteúdo:** uma tabela de competências com mês, status (badge colorido), total faturável, glosa (oculta para a Sollo antes de `Fechada`), pendências abertas e respondidas, e data da última atualização.
- **Ações:** o botão "Nova competência" aparece quando o `ContratoDto.acoesPermitidas` contém `"criar-competencia"` (v0.7). Clicar numa linha em `Rascunho` abre T03 quando o `acoesPermitidas` da competência contém `"processar"`; nos demais casos, abre T04. Assim o front não decide por perfil nem por fase.
- **API:** `GET /contratos/{id}/competencias`, `POST /contratos/{id}/competencias`.

### T03: Envio de arquivos (v0.7)
- **Perfis:** O, F e G. A Sollo só quando o contrato tiver `solloOperaEnvio = true` (**Fase 3** em diante; D26). Quem decide é o backend, pelo `acoesPermitidas`; ao ligar o parâmetro, nada muda no front. Disponível em `Rascunho`, `EmSaneamento` ou `Respondida` (para reenviar arquivos corrigidos).
- **Na Fase 2**, a preposta não usa a T03: ela anexa documentos direto no colaborador (tela a definir no início da Fase 2, provavelmente a partir da T06).
- **Conteúdo, em passos:**
  1. **Arquivos:** três áreas de arrastar e soltar, cada uma com a lista dos arquivos enviados (nome, tamanho, versão, hash abreviado):
     - **Planilha de medição** (xlsx, o layout atual da Sollo);
     - **PDF de ponto e atestados** (o PDF único);
     - **Outros documentos:** e-mails de dispensa e de compensação, TRCT. Ao soltar cada arquivo, a tela pede o **tipo** (obrigatório), o **colaborador** (busca por nome) e a **data** (opcionais).
  2. **Processar:** o botão "Processar" mostra o `ResultadoProcessamentoDto`:
     - erros de estrutura (bloqueantes), com o local exato;
     - avisos;
     - contagens (páginas, cartões, dias, linhas da planilha, páginas anexas).
  3. **Nomes da planilha:** a lista de `VinculoLinhaPlanilhaDto` com status `Sugerido` ou `SemSugestao`. Para cada linha: o nome como está na planilha, a linha do Excel e as sugestões com o percentual de semelhança. A fiscalização **confirma** a sugestão ou **escolhe outro** colaborador. Um contador mostra quantas faltam.
  4. **Atestados encontrados no PDF:** a lista de `PaginaAnexaDto`, agrupável por colaborador sugerido, mostrando **de onde veio a sugestão** (CPF, nome ou posição) para a fiscalização saber o quanto confiar. Ao selecionar um item, um **visualizador** abre o PDF na página certa. Ações: **confirmar** (escolhendo o tipo de anexo), **trocar o colaborador** ou **descartar** (não é atestado).
     - **v0.8, com contexto** (`GET /documentos-por-colaborador`): cada colaborador mostra o `resumo` e o **mês em quadradinhos**, um por dia, coloridos pela `situacao` (verde `Comprovado`, amarelo `Sugerido`, vermelho `SemDocumento`; dias sem exigência em cinza claro). Filtro "Só com dia sem documento".
     - **v0.8, visualizador grande:** "Ver no PDF" abre um **modal quase em tela cheia** com a página do atestado e, **ao lado, a página do cartão** do colaborador (`cartao.paginaPdf`). Dentro do modal: página anterior e próxima, os quadradinhos do mês (clicar marca os dias que a página comprova, que vão em `datas` no `PUT`; **ao abrir, vêm marcados só os dias cujo `paginaAnexaIds` já contém esta página**; se nenhum estiver marcado na confirmação, `datas` vai `null` e o backend liga sozinho, 09/12) e as ações Confirmar, Trocar e Descartar. Depois de agir, o modal avança para o **próximo item pendente**.
  4-bis. **Conferência do dia (09/12, bloco 3c-B, pedido do piloto).** Componente único, usado no modal de atestados da T03, no clique de um dia da aba Ausências da T05 e no calendário da T06.
     - **Faixa do mês no topo, fixa.** Cor = situação do documento do dia: verde `Comprovado`, amarelo `Sugerido`, vermelho `SemDocumento`, **cor própria para abono** (`DiaPontoDto.tipoInterpretado = "Abono"`, mesmo sem exigir documento, Q33), cinza para os demais. O dia aberto fica com contorno.
     - **Clicar num dia = navegar para o dia** (não marca mais nada). A tela troca o documento para o daquele dia (`dias[].paginaAnexaIds`, ou "Sem documento") e destaca a linha do dia nos cartões.
     - **Três painéis**, lado a lado em tela larga e com setas (‹ ›) em tela estreita: **Documento** (atestado, declaração ou e-mail), **Ponto do titular** (`cartao`) e **Ponto de quem cobriu** (`AusenciaDiaDto.cobertura.cartao`; se não houve cobertura, o painel diz "Sem cobertura neste dia").
     - **Linha do dia destacada** nos dois cartões: o front renderiza a página com pdf.js e procura a data (`dd/mm/aaaa`) no texto da página. Se não achar (página imagem), não destaca, e mostra acima do cartão a linha do `DiaPontoDto` em texto.
     - **Veredito do dia**, embaixo: Documento ✔/✘ · Ponto ✔/✘ · Cobertura ✔/✘/não exige → `resultado` e `explicacao` do servidor (`SemGlosa`, `Glosa` ou `Pendente`). O front **não decide** glosa: só mostra o que o servidor sugeriu (D32).
     - **Dia sem documento** (vermelho), com ou sem página pendente: o painel Documento oferece **"Procurar entre as páginas sem dono"** (`GET /paginas-anexas?status=SemSugestao`), com as páginas cujas `datasLidas` contêm o dia **primeiro**, e navegação ‹ › entre elas. "Este é o documento do dia" confirma a página para o colaborador e o dia (`PUT` com `colaboradorId`, `tipoAnexo` e `datas: [dia]`). Se nenhuma servir, nada a fazer: o dia continua sem documento e a R08 vai ao ofício.
     - **Diálogos de confirmação** (Descartar, Trocar colaborador) abrem **por cima** do modal, nunca atrás dele (bug do piloto, 09/12).
     - **Marcar o que a página comprova:** no painel Documento, a caixa "Este documento comprova o dia DD/MM" (vai em `datas` no `PUT`). Se a página tem `datasLidas`, a tela mostra "Data no documento: DD/MM" e, se divergir do dia sugerido, oferece ir para esse dia.
  3-bis. **v0.8, linha sem cartão de ponto:** na aba Nomes, uma linha `SemSugestao` ganha o botão **"Cadastrar a partir da planilha"**, que pede só o CPF (`POST .../cadastrar-colaborador`). Se responder 409 por CPF existente, a tela oferece ligar a linha ao colaborador que já existe. **09/12 (3c-B):** e o botão **"Anotar para o ofício"**, com um campo de texto (ex.: "Colaborador desligado; não há cartão de ponto. Solicitamos o termo de rescisão e o esclarecimento do valor faturado."). Salvo, a linha mostra o selo "Anotada para o ofício", com editar e remover, e sai da contagem de nomes pendentes.
  5. **Seguir:** botões vindos de `acoesPermitidas` (por exemplo, "Enviar" e, em seguida, "Iniciar conferência"). Antes de enviar, um diálogo mostra quantos nomes e páginas continuam sem confirmação; isso **não bloqueia** o envio.
- **Organização na tela (decidida em 04/12):** os cinco passos acima são agrupados em **duas telas com abas**. Só o layout muda; tipos e endpoints são os mesmos.
  - **Tela 1, "Envio":** aba **Arquivos** (passo 1) e aba **Processar** (passo 2). Ao processar com sucesso, a tela segue para a tela 2.
  - **Tela 2, "Conferência":**
    - **Topo fixo** com dois conjuntos de contagens: as do último processamento (páginas, cartões, linhas da planilha, páginas anexas) e as pendências de confirmação ("Faltam N de M" nomes e páginas de atestado). Os avisos e erros do processamento ficam logo abaixo, rolando com a página.
    - **Abas:** Nomes da planilha (passo 3), Atestados do PDF (passo 4) e **Prévia do ofício**.
    - **Seguir** (passo 5): barra fixa no rodapé, com os botões de `acoesPermitidas`.
  - **Acesso à tela 2:** bloqueada enquanto `ultimoProcessamento` for `null`; livre depois, mesmo que novos arquivos sejam enviados (nesse caso a tela mostra o aviso "Há arquivos enviados depois do último processamento").
  - **Aba ativa na URL** (`?aba=`), para o botão "voltar" do navegador funcionar.
  - **Prévia do ofício:** nesta etapa a aba mostra "Em construção". A prévia real é a **minuta do ofício** (`POST /competencias/{id}/saidas/oficio`), que depende das regras da etapa 3. Quando existir, o front só exibe o que o backend devolve; o front não monta texto de ofício nem calcula valores.
- **Ajustes de fluxo planejados (decididos em 04/12, depois do teste de uso; ainda não implementados, tipos e endpoints não mudam):**
  1. **"Processar" no fim da aba Arquivos,** como ação principal. Desabilitado, mostra o que falta (planilha e/ou PDF de ponto vigentes). Aparece só com `"processar"` em `acoesPermitidas`. A aba **Processar** continua só com o resultado do último processamento.
  2. **Indicador de progresso:** 1 Arquivos → 2 Processar → 3 Nomes → 4 Atestados → 5 Prévia → Enviar.
  3. **"Seguir" como próximo passo** na tela 2 (Nomes → Atestados → Prévia do ofício), visível em todas as abas, **permitido com pendências** (só avisa). No último passo aparecem "Enviar" e "Iniciar conferência", vindos de `acoesPermitidas`.
  4. **Passada de design:** topo fixo compacto (detalhes recolhíveis), cabeçalho da tela sempre visível, hierarquia de títulos sem repetição, espaçamentos e cores de estado, e responsividade do topo fixo e da tabela.
  Ordem: 1, 3, 4, um commit por item, com testes.
- **API:** `POST /competencias/{id}/arquivos/*`, `GET /competencias/{id}/arquivos`, `GET /arquivos/{id}/download`, `POST /competencias/{id}/processar`, `GET/PUT /competencias/{id}/planilha/vinculos`, `GET/PUT /competencias/{id}/paginas-anexas`, `GET /contratos/{id}/colaboradores?q=` (busca), `POST` de transição.
- **Por que importa:** é onde as três fontes (planilha, ponto e documentos) passam a falar do **mesmo colaborador**. Na Fase 2, a Sollo usa esta mesma tela como pré-checagem, antes de existir um ofício.

### T04: Painel da competência
- **Perfis:** todos.
- **Conteúdo:**
  - cabeçalho com o mês, o status e uma linha do tempo dos status (`historico`);
  - cards com valor cheio, total faturável, glosa, IMR (pontos e %) e número de colaboradores;
  - gráfico ou lista de **pendências por regra** (clicar filtra T07);
  - lista de arquivos;
  - resumo do último processamento.
- **Ações:** botões gerados a partir de `acoesPermitidas` (Iniciar conferência, Enviar para saneamento, Fechar, Autorizar NF…). Toda transição pede confirmação.
- **API:** `GET /competencias/{id}` e os `POST` de transição.

### T05: Conferência
- **Perfis:** O, F, G, L (e S, sem as colunas de valor antes de `Fechada`).
- **Conteúdo:** uma tabela com uma linha por colaborador: semáforo, nome, matrícula, cargo, faltas, coberturas, total do posto, glosa, nº de pendências e o ícone "ajustado".
  - **Filtros:** busca, cargo, "só com pendência", "só com glosa" e regra.
  - **Ordenação:** por qualquer coluna.
  - **Padrão:** vermelhos primeiro.
- **Ações:** clicar abre T06. Há ainda o botão "Exportar planilha de medição".
- **v0.8, aba "Ausências e coberturas"** (`GET /ausencias`), ao lado da aba de colaboradores (aba ativa em `?aba=`):
  - uma linha por dia de ausência: data, titular, cargo, motivo, documento (selo pela `situacao`), cobertura (quem cobriu e o status), **resultado** (selo: verde "Sem glosa", vermelho "Glosa", amarelo "Pendente"), `valorGlosa` e a `explicacao`;
  - **contadores no topo** por resultado, com a soma de `valorGlosa` (respeitando `valoresRestritos`);
  - filtros por resultado, cargo, data e nome; padrão: `Pendente` primeiro;
  - clicar abre a T06 do titular, no dia.
- **API:** `GET /competencias/{id}/medicao`, `GET /competencias/{id}/medicao/totais`, `GET /competencias/{id}/ausencias` (v0.8).
- **Ideia central:** a fiscalização trabalha **de cima para baixo** e para quando os vermelhos acabam. Os verdes não precisam ser abertos.

### T06: Colaborador no mês
- **Perfis:** todos (com a restrição de valores para a Sollo).
- **Layout em 3 colunas.** Em tela estreita as colunas **empilham** (07/12: aceito no MVP; a fiscalização usa o computador).
  1. **Calendário do mês:** 1 célula por dia, com cor por tipo (normal, folga, **feriado**, atestado, falta, cobertura recebida, cobertura realizada, meio período). Passar o mouse mostra as batidas, os saldos e a `observacaoBruta` exatamente como está no PDF. Os dias com pendência `Aberta`, `Respondida` ou `Mantida` ganham uma borda vermelha (07/12); os demais status (`Sanada`, `AceitaPelaFiscalizacao`, `ResolvidaPorReprocessamento`) não marcam o dia.
  2. **Dados:** a linha da medição (com os campos ajustados destacados e o botão "Ajustar"), as ocorrências, as coberturas recebidas e realizadas (com o status de conciliação) e o rodapé do cartão (saldo do mês, faltas I/J, assinado sim/não). **v0.8:** um bloco **"Ausências do mês"** com as `ausencias`: data, motivo, documento, cobertura e o **resultado** com a explicação. Clicar num dia do calendário destaca a ausência correspondente.
  - **v0.8, pendências:** cada pendência mostra o selo da `natureza` (Comprovada, Indício, Esclarecimento) e as `evidencias` como links que abrem o visualizador na página.
  3. **Documentos e pendências:** a lista de anexos com um **visualizador embutido** (PDF ou imagem) e um botão para abrir a página exata do cartão no PDF de ponto. Abaixo, as pendências do colaborador, com as ações de T07.
- **Ações:** ajustar um campo (modal com o valor calculado, o novo valor e a justificativa obrigatória); criar uma pendência manual; decidir sobre uma pendência.
- **API:** `GET /competencias/{id}/colaboradores/{colaboradorId}`, `GET /arquivos/{id}/download`, `POST /competencias/{id}/ajustes`, `POST /competencias/{id}/pendencias`, `POST /pendencias/{id}/decisao`.
- **Substitui:** abrir o PDF de 473 páginas, procurar a pessoa, abrir o cartão de quem cobriu e voltar para a planilha.

### T07: Pendências / Saneamento
- **Perfis:** todos.
- **Conteúdo:** lista mestre-detalhe.
  - **Esquerda:** pendências com filtros por status, regra, seção do ofício e colaborador, e contadores por status.
  - **Direita:** a pendência selecionada, com o texto padrão, as datas, o link para T06 do colaborador e a **conversa** (interações em ordem cronológica, com anexos).
- **Ações:**
  - **Sollo:** responder (texto e anexos).
  - **O, F, G:** decidir (Sanada, Mantida ou Aceita pela fiscalização, com justificativa), registrar ciente (F, G), reabrir, ou fazer a mesma decisão para **várias pendências selecionadas** de uma vez (com justificativa única).
- **API:** `GET /competencias/{id}/pendencias`, `GET /pendencias/{id}`, `POST /pendencias/{id}/interacoes`, `/decisao`, `/ciente`, `/reabrir`.
- **Substitui:** a cadeia de e-mails "RE: RE: Faturamento Agosto".

### T08: Fechamento
- **Perfis:** O, F, G (e S, só para leitura, a partir de `Fechada`).
- **Conteúdo:**
  - **Totais:** valor cheio, glosa por regra e por cargo, total faturável, desconto IMR e **valor para a NF**;
  - **IMR:** tabela dos indicadores (automáticos travados; manuais editáveis por F e G);
  - **Ajustes manuais:** lista com autor, justificativa e o aviso `requerRevisao`;
  - **Saídas:** botões "Gerar minuta do ofício", "Gerar medição (xlsx)", "Gerar IMR", "Gerar relatório de pendências", com a lista das saídas já geradas;
  - **NF:** depois de `NfAutorizada`, a Sollo envia a NF aqui, e o sistema compara o valor.
- **API:** `GET /competencias/{id}/medicao/totais`, `GET/PUT /competencias/{id}/imr`, `GET /competencias/{id}/ajustes`, `POST /competencias/{id}/saidas/*`, `POST /competencias/{id}/fechar`, `/autorizar-nf`, `/nota-fiscal`, `/encaminhar-sei`.

### T09: Cadastros
- **Perfis:** G (edição); O e F (só colaboradores e qualificações); L (leitura).
- **Abas:**
  - **Cargos e valores:** tabela com a vigência atual; o botão "Nova vigência" encerra a anterior.
  - **Requisitos:** um formulário por cargo (Anexo I).
  - **Colaboradores:** busca e detalhe com qualificações e comprovantes.
  - **Parâmetros:** os campos de `ParametrosDto`, com um aviso de que a mudança afeta os próximos processamentos.
- **API:** seção 3.3 e `GET/PUT /contratos/{id}/parametros`.

### T10: Auditoria
- **Perfil:** G.
- **Conteúdo:** tabela do `LogAcesso` com filtros.
- **API:** `GET /auditoria`.

### Componentes de interface reutilizáveis
- `StatusBadge` (competência e pendência);
- `Semaforo`;
- `CalendarioMes`;
- `VisualizadorArquivo` (PDF ou imagem, com página inicial);
- `DropzoneArquivos`;
- `ModalJustificativa` (texto obrigatório com mínimo de 10 caracteres, usado em ajuste, decisão e reabertura);
- `TabelaPaginada`;
- `Dinheiro` (formatação `R$ 2.642.526,52`);
- `BotoesAcoes` (lê `acoesPermitidas`).

---

## 5. Códigos de erro de importação

Refeita na v0.7 para a planilha atual (D18) e o PDF único.

| Código | Arquivo | Bloqueia? | Exemplo de mensagem |
|---|---|---|---|
| `PLAN_CABECALHO_NAO_ENCONTRADO` | Planilha | Sim | "Não encontrei a linha de cabeçalho (com 'NOME' e 'FALTA (DIA)') em nenhuma aba." |
| `PLAN_COLUNA_AUSENTE` | Planilha | Sim | "Coluna obrigatória 'COBERTURA' não encontrada no cabeçalho da linha 3." |
| `PLAN_VALOR_INVALIDO` | Planilha | Não | "Linha 37, coluna FALTA (DIA): 'um' não é número. A linha foi lida sem esse valor." |
| `PLAN_NOME_DUPLICADO` | Planilha | Não | "Linhas 37 e 112 têm o mesmo nome. Confira o vínculo das duas." |
| `PLAN_NOME_SEM_VINCULO` | Planilha | Não | "Linha 37: 'MARIA S. LIMA' sem colaborador correspondente no ponto. Confirme na T03." |
| `PLAN_CARGO_DESCONHECIDO` | Planilha | Não | "Linha 20: o cargo 'ASS. ADM' não corresponde a nenhum cargo nem alias. A linha fica fora do cálculo até ser corrigida." |
| `CARGO_SEM_VALOR_VIGENTE` | Planilha | Não | "Linha 20: o cargo 'Recepcionista' não tem valor vigente em 08/2026. A linha fica fora do cálculo e da R19 (b) até o gestor cadastrar a vigência." (07/12; sai no processamento, etapa 3a) |
| `CARGO_VIGENCIA_NO_MES` | Planilha | Não | "O cargo 'Recepcionista' tem nova vigência a partir de 15/08/2026. O cálculo foi proporcional aos dias de cada vigência." (**um aviso por cargo**, não por linha; Q29 resolvida em 08/12) |
| `PLAN_DATA_FORA_COMPETENCIA` | Planilha | Não | "Linha 30: demissão em 05/09/2026, fora de 08/2026." |
| `PONTO_ADMISSAO_AUSENTE` | Ponto | Não | "Pág. 118: cartão sem data de admissão legível; colaborador criado sem admissão." (sem nome nem CPF na mensagem) |
| `PONTO_NAO_PDF_TEXTO` | Ponto | Sim | "Nenhuma página do PDF tem texto extraível. Envie o arquivo original emitido pelo sistema de ponto, não um scan." |
| `PONTO_PERIODO_DIVERGENTE` | Ponto | Sim | **Um único erro para o arquivo** (agregado, como na planilha): "273 cartões têm período diferente de 08/2026 (por exemplo, o da pág. 12 é de 01/07 a 31/07/2026)." Cita a contagem e até 3 exemplos de página |
| `PONTO_CARTAO_ILEGIVEL` | Ponto | Não | "Pág. 42: não foi possível ler a grade do cartão." |
| `PONTO_OCORRENCIA_DESCONHECIDA` | Ponto | Não | "Pág. 24, dia 25/08/2026: motivo da observação não reconhecido; guardado como veio no PDF." (a mensagem não cita o texto, que pode ter nome de pessoa; o fiscal vê o texto em `observacaoBruta`) |
| `PONTO_SEM_ASSINATURA` | Ponto | Não | "Pág. 57: cartão sem a linha 'Arquivo assinado digitalmente'." (vira R13 na etapa 3) |
| `PONTO_PAGINA_SEM_DONO` | Ponto | Não | "Pág. 301: página sem dono identificado; escolha o colaborador na T03." |
| `PONTO_CPF_SEM_POSTO` | Ponto | Não | "Pág. 118: cartão MCID de colaborador sem linha na planilha." (vira R14). Sai só para o cartão cujo colaborador não está **nem confirmado nem sugerido** em nenhuma linha; os sugeridos já aparecem na aba "Nomes da planilha" |
| `ANEXO_SEM_OCORRENCIA` | Anexo | Não | "Anexo sem ocorrência correspondente na data." (etapa 3) |

---

## 6. Matriz de permissões (resumo)

| Ação | S | O | F | G | L |
|---|:-:|:-:|:-:|:-:|:-:|
| Criar competência, enviar arquivos, processar no rascunho, enviar, excluir arquivo (v0.7) | ✅ só com `solloOperaEnvio` | ✅ | ✅ | ✅ | |
| Ver vínculos da planilha e páginas anexas (v0.7) | ✅ só com `solloOperaEnvio` | ✅ | ✅ | ✅ | ✅ |
| Confirmar vínculos da planilha e páginas anexas (v0.7) | a definir na Fase 3 | ✅ | ✅ | ✅ | |

**Preposta na Fase 2 (D26):** ela só anexa documentos nos colaboradores. A forma de acesso (perfil próprio ou permissão limitada) será definida no início da Fase 2 e entra nesta matriz nessa hora.
| Responder pendência, enviar NF | ✅ | | | | |
| Processar fora do rascunho | ✅ só com `solloOperaEnvio` | ✅ | ✅ | ✅ | |
| Iniciar conferência, enviar para saneamento, reabrir saneamento | | ✅ | ✅ | ✅ | |
| Decidir ou reabrir pendência, criar pendência manual, ajuste manual | | ✅ | ✅ | ✅ | |
| Ciente do fiscal, IMR manual | | | ✅ | ✅ | |
| Fechar, autorizar NF, editar cargos, valores e parâmetros, ver auditoria | | | | ✅ | |
| Ver glosa, IMR e glosa sugerida antes de `Fechada` | | ✅ | ✅ | ✅ | ✅ |
| Gerar saídas | | ✅ | ✅ | ✅ | |

A matriz é aplicada no **backend**, por policies de autorização. O front só esconde os botões, o que é apenas conforto visual e não segurança.

---

## 7. Dados de teste (seed)

- **Usuários:** um por perfil, com e-mails `sollo@teste.local`, `operador@teste.local`, `fiscal@teste.local`, `gestor@teste.local` e `leitura@teste.local`, e senha definida em variável de ambiente.
- **Contrato:** CA 22/2025, com os 8 cargos, os valores da seção 9 do escopo, os requisitos do Anexo I e os parâmetros padrão.
- **Dados reais de agosto (v0.7):** os originais (planilha FINAL e PDF único) ficam **só** em `dados-locais/`, fora do Git. Testes que usam os originais rodam apenas onde a pasta existe e são ignorados com mensagem nos outros lugares, como os de integração sem `TESTS_DB`.
- **Fixtures versionadas:** geradas por uma ferramenta local a partir dos originais, com **nomes e CPFs fictícios** (troca consistente: a mesma pessoa vira sempre o mesmo nome fictício, nas duas fontes) e o restante preservado:
  - a planilha no layout atual, como xlsx;
  - cartões de ponto representados como **palavras com posição** (JSON: página, texto, x, y), que é exatamente o que o PdfPig entrega ao leitor. Assim o leitor é testado com o layout real, sem PDF com dados pessoais no repositório.
- Antes de qualquer fixture entrar num commit, o dono do projeto confere uma amostra.
- **Gabarito:** os itens do Ofício 33 servem de **casos de teste** das regras. Cada item vira um teste que verifica se a regra correspondente gera a pendência.

---

## 8. Ordem de construção sugerida

| Etapa | Backend | Frontend |
|---|---|---|
| 1 | Solução, EF Core, entidades, migrations, seed, auth JWT, `LogAcesso` | Projeto Vite, roteamento, login, layout, cliente HTTP, T02 com mock |
| 2 | Leitor do PDF único (cartões e páginas anexas), importador da planilha atual, vínculos (seção 3.5-A), armazenamento de arquivos e processamento dos passos 1 a 3 (seção 3.6), com testes | Teste contra o backend real; T03 (envio, processamento, vínculos e páginas anexas) com mock |
| 3 | Cálculos C01–C06 e regras R01–R20, com testes usando o gabarito | T05 e T06 |
| 4 | Pendências, interações, decisões, ajustes, transições de status | T07 e T04 |
| 5 | Saídas (docx/xlsx) e IMR | T08, T09 e T10 |
| 6 | Deploy no Railway e no Supabase | Deploy na Vercel, apontando para a API |

O frontend consegue avançar **com mocks** baseados nos DTOs deste documento, sem esperar o backend.
