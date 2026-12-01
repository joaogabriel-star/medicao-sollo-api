# Medição Sollo: Contrato da API e Telas

**Versão:** 0.6
**Data:** 30/11/2026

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
| Paginação | `?page=1&pageSize=50`. A resposta vem como `{ items: [], page, pageSize, total }` |
| Ordenação | `?sort=nome` ou `?sort=-glosa` (o "-" indica ordem decrescente) |
| Erros | `application/problem+json` (RFC 7807, `ProblemDetails` do ASP.NET). Validações em `errors: { campo: [mensagens] }` |
| Enums | Strings em `PascalCase` no JSON (`"EmSaneamento"`), nunca números |
| Arquivos | Upload em `multipart/form-data`. Download por **URL assinada** do Supabase, com validade de 5 min |
| Auditoria | Todo `GET` que devolve dados pessoais e toda escrita geram um `LogAcesso` (cláusula 11.10) |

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
  | "RessalvaJudicial";

type Tratamento = "Cobertura" | "Dispensa" | "Compensacao" | "SemCobertura";

type OrigemOcorrencia = "Planilha" | "Ponto" | "Manual";

type StatusConciliacaoCobertura = "Conciliada" | "SoTitular" | "SoSubstituto" | "Divergente";

type RegraId =
  | "R01" | "R02" | "R03" | "R04" | "R05" | "R06" | "R07" | "R08" | "R09"
  | "R10" | "R11" | "R12" | "R13" | "R14" | "R15" | "R16" | "R17" | "R18"
  | "Manual";

type Severidade = "Pendencia" | "Aviso";

type StatusPendencia =
  | "Aberta"                    // gerada, aguardando a Sollo
  | "Respondida"                // a Sollo respondeu, aguardando a fiscalização
  | "Sanada"                    // a fiscalização aceitou a resposta
  | "Mantida"                   // a fiscalização não aceitou; a glosa ou o IMR se aplicam
  | "AceitaPelaFiscalizacao"    // dispensada com justificativa (seção 6.1 do escopo)
  | "ResolvidaPorReprocessamento"; // sumiu depois de a Sollo reenviar os arquivos corrigidos

type IndicadorImr =
  | "Cobertura" | "Cracha" | "GestaoJornada" | "AtrasoVerbas"
  | "ExposicaoInformacao" | "DocumentacaoNaoApresentada" | "ControlePonto";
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
}

interface ParametrosDto {
  divisorHoraDia: number;            // 8,8 (C01)
  percentuais: { decimoTerceiro: number; ferias: number; fgtsRescisao: number; grupoA: number }; // 8,33 / 12,10 / 5,00 / 7,39 (D16)
  imrFaixas: { de: number; ate: number | null; descontoPercentual: number }[]; // D11
  imrPontos: Record<IndicadorImr, number>;
  toleranciaSaldoHorasMinutos: number;   // 0 (D12)
  toleranciaChegadaCoberturaMinutos: number; // 60 (R18)
  cargosSemCoberturaFerias: string[];    // ids dos cargos (R17)
  vigenciaGlosaDispensa: string;         // "2026-09" (D5)
  restringirValoresSollo: boolean;       // false (D24, v0.6). true = Sollo recebe null nos valores antes de Fechada (seção 3.7)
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
  admissao: string; demissao: string | null;
  qualificacoes: { escolaridade: CargoDto["requisitos"]["escolaridade"]; registroProfissional: boolean;
                   idiomaAvancado: boolean; experienciaMeses: number; experienciaAdmPublicaMeses: number;
                   comprovanteArquivoIds: string[] };
}
```

### 3.4 Competências e transições de status

| Método | Rota | Perfis | Transição / descrição |
|---|---|---|---|
| GET | `/contratos/{contratoId}/competencias` | todos | Lista (`CompetenciaResumoDto[]`) |
| POST | `/contratos/{contratoId}/competencias` | S | Cria em `Rascunho`. Body: `{ mes: "2026-09" }`. Responde **`201 Created`** com `CompetenciaDetalheDto` e o header `Location: /api/v1/competencias/{id}`, ou 409 se já existir |
| GET | `/competencias/{id}` | todos | `CompetenciaDetalheDto` |
| POST | `/competencias/{id}/processar` | S O F G | Importa os arquivos e roda as regras (seção 3.6). Permitido em `Rascunho`, `EmSaneamento` e `Respondida` |
| POST | `/competencias/{id}/enviar` | S | `Rascunho → Enviada`. Exige planilha e ponto processados **sem erro de layout** |
| POST | `/competencias/{id}/iniciar-conferencia` | O F G | `Enviada → EmConferencia` |
| POST | `/competencias/{id}/enviar-saneamento` | O F G | `EmConferencia → EmSaneamento`. Body: `{ numeroOficio?: string }`. Exige ao menos uma pendência `Aberta` |
| POST | `/competencias/{id}/responder` | S | `EmSaneamento → Respondida`. Exige que todas as pendências `Aberta` tenham ao menos uma interação da Sollo |
| POST | `/competencias/{id}/reabrir-saneamento` | O F G | `Respondida → EmSaneamento` (nova rodada) |
| POST | `/competencias/{id}/fechar` | G | `EmConferencia` ou `Respondida → Fechada`. **Bloqueia** se houver pendência `Aberta` ou `Respondida` |
| POST | `/competencias/{id}/autorizar-nf` | G | `Fechada → NfAutorizada`. Congela o valor da medição |
| POST | `/competencias/{id}/nota-fiscal` | S | `NfAutorizada → NfRecebida`. `multipart`: arquivo + `{ numero, valor, emitidaEm }`. Responde 422 se o valor for diferente do autorizado |
| POST | `/competencias/{id}/encaminhar-sei` | O F G | `NfRecebida → EncaminhadaSei`. Body: `{ numeroProcessoSei }` |

```ts
interface CompetenciaResumoDto {
  id: string; mes: string; status: StatusCompetencia;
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
  acoesPermitidas: AcaoCompetencia[]; // ex.: ["processar","enviar"]. O front usa para habilitar os botões
}
```

**Restrição de valores** (vale para todos os DTOs): quando o usuário é **Sollo** e o status é **anterior a `Fechada`**, o **backend** envia `totais: null`, `imr: null` e os campos de valor da seção 3.7 como `null`. Veja a seção 3.7.

```ts
```

> `acoesPermitidas` é calculado pelo backend a partir do status e do perfil. **O front não reimplementa a máquina de estados**: só mostra os botões que vêm nessa lista.

### 3.5 Arquivos

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/modelos/planilha-medicao` | todos | Baixa o **modelo fixo** (xlsx, abas `Postos` e `Ocorrências`, com listas de validação) |
| POST | `/competencias/{id}/arquivos/planilha` | S | `multipart`, 1 xlsx. Substitui a versão anterior (a antiga continua guardada) |
| POST | `/competencias/{id}/arquivos/ponto` | S | `multipart`, 1 PDF. Calcula o SHA-256 (D1) |
| POST | `/competencias/{id}/arquivos/anexos` | S O F G | `multipart`, vários PDFs ou imagens. Valida o nome `CPF_AAAAMMDD_TIPO.ext` |
| GET | `/competencias/{id}/arquivos` | todos | Lista (`?tipo=Anexo`) |
| GET | `/arquivos/{arquivoId}/download` | todos | `{ url, expiraEm }` (URL assinada) |
| DELETE | `/arquivos/{arquivoId}` | S | Só em `Rascunho`. É exclusão lógica |

```ts
interface ArquivoDto {
  id: string; tipo: TipoArquivo; tipoAnexo: TipoAnexo | null; nomeOriginal: string;
  tamanhoBytes: number; sha256: string; versao: number; vigente: boolean;
  colaboradorId: string | null; data: string | null; // extraídos do nome padronizado do anexo
  enviadoPor: string; enviadoEm: string;
}
```

Regras de upload:
- tamanho máximo: 50 MB para o ponto e 10 MB por anexo;
- tipos aceitos: `.xlsx` para a planilha, `.pdf` para o ponto, `.pdf/.jpg/.png` para anexos;
- o mesmo SHA-256 enviado de novo para a mesma competência **não cria nova versão**, só devolve a existente.

### 3.6 Processamento

`POST /competencias/{id}/processar` → `200 ResultadoProcessamentoDto`

No MVP o processamento é **síncrono**. São cerca de 273 cartões, e o processamento deve levar poucos segundos. Se passar de 30 s, migramos para fila e job (`202` + `GET /processamentos/{id}`) sem mudar o DTO.

Passos, na ordem:
1. Ler a planilha (abas `Postos` e `Ocorrências`). Erros de layout **interrompem** o processamento.
2. Ler o PDF de ponto com PdfPig. Cartões que não puderem ser lidos geram erro, mas o processamento continua.
3. Casar os colaboradores por CPF (D10).
4. Ligar os anexos às ocorrências pelo nome padronizado.
5. Conciliar as coberturas (`Cob.:` × `Sub.:`).
6. Calcular as linhas da medição (C01–C05).
7. Rodar as regras R01–R18 e gerar ou atualizar as pendências (seção 3.8, *identidade*).
8. Calcular o IMR automático (C06).

```ts
interface ResultadoProcessamentoDto {
  id: string; executadoEm: string; executadoPor: string; duracaoMs: number;
  sucesso: boolean;                 // false = erro de layout bloqueante
  errosLayout: ErroImportacaoDto[]; // bloqueiam o envio
  avisosImportacao: ErroImportacaoDto[];
  contagens: { colaboradoresPlanilha: number; cartoesLidos: number; diasLidos: number;
               ocorrencias: number; coberturas: number; anexosVinculados: number; anexosSemVinculo: number };
  pendencias: { novas: number; mantidas: number; resolvidasPorReprocessamento: number;
                porRegra: Record<RegraId, number> };
}

interface ErroImportacaoDto {
  arquivo: "Planilha" | "Ponto" | "Anexo";
  local: string;      // "Ocorrências!E12", "Ponto pág. 42", "anexo 0548_20260806_ATESTADO.pdf"
  codigo: string;     // ver seção 5
  mensagem: string;   // texto em português, pronto para exibir
}
```

### 3.7 Medição e colaborador na competência

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/competencias/{id}/medicao` | todos* | Linhas paginadas. Filtros: `?q=`, `?cargoId=`, `?comPendencia=true`, `?comGlosa=true`, `?regra=R01` |
| GET | `/competencias/{id}/medicao/totais` | todos* | Totais e contagens por cargo |
| GET | `/competencias/{id}/colaboradores/{colaboradorId}` | todos* | **Visão completa do colaborador no mês** (tela T06) |

\* **Visibilidade para a Sollo (decidido em 16/10, detalhado na v0.2; tornado opcional na v0.6):** a restrição abaixo **só se aplica quando o parâmetro do contrato `restringirValoresSollo` é `true`**. O padrão é `false` (D24), e nesse caso a Sollo vê tudo e `valoresRestritos` vem `false`. Com o parâmetro ligado: antes de `Fechada`, a Sollo vê **os fatos** (faltas, coberturas, ocorrências, pendências e o valor contratual do posto). **Não vê o resultado da conferência**, ou seja, nada que permita calcular a glosa ou o IMR.
- **O backend envia `null`** nestes campos: `CompetenciaResumoDto.totais`, `CompetenciaDetalheDto.imr`, `LinhaMedicaoDto.totalPosto`, `LinhaMedicaoDto.glosa`, `PendenciaDto.pontosImr` e `PendenciaDto.glosaSugerida`. O endpoint `/medicao/totais` devolve **403**.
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
  // A etapa 3 vai acrescentar porRegra: { regra: RegraId; glosa: number }[] (usado na T08)
}

interface ColaboradorCompetenciaDto {
  linha: LinhaMedicaoDto;
  cartao: { layout: "Simples" | "Estendido"; lotacao: string; jornada: string; assinado: boolean;
            rodape: { diasTrabalhados: number; saldoMes: string; faltas: number; faltasInjustificadas: number | null; faltasJustificadas: number | null };
            paginaPdf: number; arquivoId: string } | null;
  dias: DiaPontoDto[];                          // 28 a 31 itens
  ocorrencias: OcorrenciaDto[];
  coberturasRecebidas: CoberturaDto[];          // alguém cobriu este colaborador
  coberturasRealizadas: CoberturaDto[];         // este colaborador cobriu alguém (feristas)
  anexos: ArquivoDto[];
  pendencias: PendenciaDto[];
  ajustes: AjusteManualDto[];
}

interface DiaPontoDto {
  data: string; diaSemana: string; posto: string; carga: string | null;
  batidas: { hora: string; ajustada: boolean }[];   // 0 a 4
  saldoNegativo: string | null; saldoPositivo: string | null; bancoSaldo: string | null;
  observacaoBruta: string | null;                    // texto exatamente como no PDF
  tipoInterpretado: TipoOcorrencia | "FolgaEscala" | "Normal" | "SemRegistro";
  cobertura: { tipo: "Cob" | "Sub"; nomeLido: string; colaboradorId: string | null } | null;
}

interface OcorrenciaDto {
  id: string; origem: OrigemOcorrencia; tipo: TipoOcorrencia;
  dataInicio: string; dataFim: string; fracao: 1 | 0.5; horas: number; minutos: number;
  tratamento: Tratamento; substituto: { id: string; nome: string } | null;
  anexoId: string | null;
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
| GET | `/competencias/{id}/pendencias` | todos | Filtros: `?status=`, `?regra=`, `?colaboradorId=`, `?severidade=`. Ordem padrão: colaborador e data |
| GET | `/pendencias/{pendenciaId}` | todos | Detalhe com as interações |
| POST | `/competencias/{id}/pendencias` | O F G | Cria uma pendência **manual** (`regra: "Manual"`) |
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
| 2 | Complementação de documentação comprobatória | R02, R04, R05, R06, R08, R09, R13, R15 |
| 3 | Ausência de cobertura nos postos | R01, R10 (quando o dia soma inteiro) |
| 4 | Saldo de horas e ausência de intervalo | R11, R12 |

R14, R16 e R18 são avisos para a fiscalização e só entram no ofício se forem promovidos a pendência manual.

### 3.9 Ajustes manuais

| Método | Rota | Perfis | Descrição |
|---|---|---|---|
| GET | `/competencias/{id}/ajustes` | O F G L | Lista |
| POST | `/competencias/{id}/ajustes` | O F G | Cria. Só antes de `Fechada` |
| POST | `/ajustes/{ajusteId}/reverter` | O F G | Reverte com justificativa. **Não apaga**: cria um registro de reversão |

```ts
interface AjusteManualDto {
  id: string; linhaMedicaoId: string;
  campo: "faltaDias" | "faltaHoras" | "faltaMinutos" | "coberturaDias" | "vaDias" | "vtValor";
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
           origem: "Automatico" | "Manual"; pendenciaIds: string[]; observacao: string | null }[];
  pontosTotal: number; faixa: number; descontoPercentual: number; valorDesconto: number;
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
- **Ações:** a Sollo tem o botão "Nova competência". Clicar numa linha abre T03 se a competência for da Sollo e estiver em `Rascunho`; nos demais casos, abre T04.
- **API:** `GET /contratos/{id}/competencias`, `POST /contratos/{id}/competencias`.

### T03: Envio (Sollo)
- **Perfil:** Sollo, em `Rascunho`, `EmSaneamento` ou `Respondida` (para reenviar arquivos corrigidos).
- **Conteúdo:**
  1. **Passo 1, Modelo:** link "Baixar modelo da planilha".
  2. **Passo 2, Arquivos:** três áreas de arrastar e soltar (Planilha, Ponto PDF e Anexos), cada uma com a lista de arquivos enviados (nome, tamanho, versão, hash abreviado). Os anexos cujo nome está fora do padrão aparecem em vermelho, com a mensagem do erro.
  3. **Passo 3, Pré-checagem:** o botão "Processar" mostra o `ResultadoProcessamentoDto`:
     - erros de layout (bloqueantes), com o local exato (`Ocorrências!E12`);
     - avisos;
     - **pendências que a fiscalização vai ver**, agrupadas por regra, com um link para cada uma.
  4. **Passo 4, Enviar:** o botão fica habilitado só se `acoesPermitidas` contém `"enviar"`. Antes de enviar, um diálogo de confirmação mostra quantas pendências continuam abertas.
- **API:** `GET /modelos/planilha-medicao`, `POST /competencias/{id}/arquivos/*`, `POST /competencias/{id}/processar`, `GET /competencias/{id}/pendencias`, `POST /competencias/{id}/enviar`.
- **Por que importa:** é aqui que a Sollo corrige **antes** de existir um ofício. É o maior ganho para os dois lados.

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
- **API:** `GET /competencias/{id}/medicao`, `GET /competencias/{id}/medicao/totais`.
- **Ideia central:** a fiscalização trabalha **de cima para baixo** e para quando os vermelhos acabam. Os verdes não precisam ser abertos.

### T06: Colaborador no mês
- **Perfis:** todos (com a restrição de valores para a Sollo).
- **Layout em 3 colunas, ou abas no celular:**
  1. **Calendário do mês:** 1 célula por dia, com cor por tipo (normal, folga, atestado, falta, cobertura recebida, cobertura realizada, meio período). Passar o mouse mostra as batidas, os saldos e a `observacaoBruta` exatamente como está no PDF. Os dias com pendência ganham uma borda vermelha.
  2. **Dados:** a linha da medição (com os campos ajustados destacados e o botão "Ajustar"), as ocorrências, as coberturas recebidas e realizadas (com o status de conciliação) e o rodapé do cartão (saldo do mês, faltas I/J, assinado sim/não).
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

| Código | Arquivo | Bloqueia? | Exemplo de mensagem |
|---|---|---|---|
| `PLAN_ABA_AUSENTE` | Planilha | Sim | "A aba 'Ocorrências' não foi encontrada. Use o modelo atual." |
| `PLAN_COLUNA_AUSENTE` | Planilha | Sim | "Coluna 'Tratamento' ausente na aba Ocorrências." |
| `PLAN_CPF_INVALIDO` | Planilha | Sim | "Postos!A15: CPF inválido." |
| `PLAN_CPF_DUPLICADO` | Planilha | Sim | "Postos!A15 e A88: o mesmo CPF aparece duas vezes." |
| `PLAN_CARGO_DESCONHECIDO` | Planilha | Sim | "Postos!D20: o cargo 'ASS. ADM' não está na lista." |
| `PLAN_ENUM_INVALIDO` | Planilha | Sim | "Ocorrências!E12: o tipo 'ALTESTADO' não é válido." |
| `PLAN_DATA_FORA_COMPETENCIA` | Planilha | Sim | "Ocorrências!B30: 05/09/2026 está fora de 08/2026." |
| `PLAN_SUBSTITUTO_OBRIGATORIO` | Planilha | Sim | "Ocorrências!H7: o tratamento 'Cobertura' exige o CPF do substituto." |
| `PLAN_OCORRENCIA_CPF_SEM_POSTO` | Planilha | Sim | "Ocorrências!A9: o CPF não consta na aba Postos." |
| `PONTO_NAO_PDF_TEXTO` | Ponto | Sim | "O PDF não tem texto extraível. Envie o arquivo original emitido pelo sistema de ponto, não um scan." |
| `PONTO_PERIODO_DIVERGENTE` | Ponto | Sim | "O cartão da pág. 12 é de 01/07 a 31/07/2026." |
| `PONTO_CARTAO_ILEGIVEL` | Ponto | Não | "Pág. 42: não foi possível ler a grade do cartão." |
| `PONTO_CPF_SEM_POSTO` | Ponto | Não | "Pág. 118: cartão MCID de CPF que não consta na planilha." (vira R14) |
| `ANEXO_NOME_FORA_PADRAO` | Anexo | Não | "'atestado joana.pdf' fora do padrão CPF_AAAAMMDD_TIPO." |
| `ANEXO_CPF_DESCONHECIDO` | Anexo | Não | "O anexo cita um CPF que não consta na competência." |
| `ANEXO_SEM_OCORRENCIA` | Anexo | Não | "Anexo sem ocorrência correspondente na data." |

---

## 6. Matriz de permissões (resumo)

| Ação | S | O | F | G | L |
|---|:-:|:-:|:-:|:-:|:-:|
| Criar competência, enviar arquivos, processar no rascunho, enviar | ✅ | | | | |
| Responder pendência, enviar NF | ✅ | | | | |
| Processar fora do rascunho | ✅ | ✅ | ✅ | ✅ | |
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
- **Competência 08/2026 anonimizada:**
  - a planilha no modelo fixo, gerada a partir da planilha FINAL de agosto;
  - um PDF de ponto anonimizado ou, se não for viável anonimizar o PDF, um conjunto de cartões sintéticos no mesmo layout.
- **Gabarito:** os itens do Ofício 33 servem de **casos de teste** das regras. Cada item vira um teste que verifica se a regra correspondente gera a pendência.

---

## 8. Ordem de construção sugerida

| Etapa | Backend | Frontend |
|---|---|---|
| 1 | Solução, EF Core, entidades, migrations, seed, auth JWT, `LogAcesso` | Projeto Vite, roteamento, login, layout, cliente HTTP, T02 com mock |
| 2 | Parser do PDF de ponto (PdfPig) e importador da planilha, com testes | T03 (upload e pré-checagem) usando mock do `ResultadoProcessamentoDto` |
| 3 | Cálculos C01–C06 e regras R01–R18, com testes usando o gabarito | T05 e T06 |
| 4 | Pendências, interações, decisões, ajustes, transições de status | T07 e T04 |
| 5 | Saídas (docx/xlsx) e IMR | T08, T09 e T10 |
| 6 | Deploy no Railway e no Supabase | Deploy na Vercel, apontando para a API |

O frontend consegue avançar **com mocks** baseados nos DTOs deste documento, sem esperar o backend.
