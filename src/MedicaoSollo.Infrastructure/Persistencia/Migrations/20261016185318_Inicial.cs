using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class Inicial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "contrato",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    numero = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    contratante = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    contratada = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    cnpj_contratada = table.Column<string>(type: "character varying(18)", maxLength: 18, nullable: false),
                    objeto = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    vigencia_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    vigencia_fim = table.Column<DateOnly>(type: "date", nullable: true),
                    parametros = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_contrato", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "usuario",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    senha_hash = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    perfil = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    ativo = table.Column<bool>(type: "boolean", nullable: false),
                    criado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuario", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cargo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    aliases = table.Column<List<string>>(type: "text[]", nullable: false),
                    requisitos = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cargo", x => x.id);
                    table.ForeignKey(
                        name: "fk_cargo_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "competencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mes = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    dias_no_mes = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    numero_oficio = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    numero_nf = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    numero_processo_sei = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_competencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_competencia_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "log_acesso",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    usuario_nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    perfil = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    acao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    entidade = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    entidade_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    finalidade = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    ip = table.Column<string>(type: "character varying(45)", maxLength: 45, nullable: false),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status_http = table.Column<int>(type: "integer", nullable: true),
                    detalhes = table.Column<string>(type: "jsonb", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_log_acesso", x => x.id);
                    table.ForeignKey(
                        name: "fk_log_acesso_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "usuario_contrato",
                columns: table => new
                {
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_usuario_contrato", x => new { x.usuario_id, x.contrato_id });
                    table.ForeignKey(
                        name: "fk_usuario_contrato_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_usuario_contrato_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "colaborador",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cpf = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: false),
                    nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nome_normalizado = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    matriculas = table.Column<List<string>>(type: "text[]", nullable: false),
                    cargo_atual_id = table.Column<Guid>(type: "uuid", nullable: true),
                    admissao = table.Column<DateOnly>(type: "date", nullable: false),
                    demissao = table.Column<DateOnly>(type: "date", nullable: true),
                    qualificacoes = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_colaborador", x => x.id);
                    table.ForeignKey(
                        name: "fk_colaborador_cargo_cargo_atual_id",
                        column: x => x.cargo_atual_id,
                        principalTable: "cargo",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_colaborador_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "valor_cargo",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cargo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor_posto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    remuneracao = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    va_dia = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    vigencia_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    vigencia_fim = table.Column<DateOnly>(type: "date", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_valor_cargo", x => x.id);
                    table.ForeignKey(
                        name: "fk_valor_cargo_cargo_cargo_id",
                        column: x => x.cargo_id,
                        principalTable: "cargo",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "historico_status_competencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    de = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    para = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    usuario_id = table.Column<Guid>(type: "uuid", nullable: false),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_historico_status_competencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_historico_status_competencia_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_historico_status_competencia_usuario_usuario_id",
                        column: x => x.usuario_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "item_imr",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    indicador = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    pontos_por_ocorrencia = table.Column<int>(type: "integer", nullable: false),
                    ocorrencias = table.Column<int>(type: "integer", nullable: false),
                    origem = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    observacao = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    pendencia_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_item_imr", x => x.id);
                    table.ForeignKey(
                        name: "fk_item_imr_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "arquivo_importado",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tipo_anexo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    nome_original = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    caminho_storage = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    tamanho_bytes = table.Column<long>(type: "bigint", nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    versao = table.Column<int>(type: "integer", nullable: false),
                    vigente = table.Column<bool>(type: "boolean", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    data = table.Column<DateOnly>(type: "date", nullable: true),
                    enviado_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    enviado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    excluido = table.Column<bool>(type: "boolean", nullable: false),
                    excluido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    excluido_por_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_arquivo_importado", x => x.id);
                    table.ForeignKey(
                        name: "fk_arquivo_importado_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_arquivo_importado_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_arquivo_importado_usuario_enviado_por_id",
                        column: x => x.enviado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_arquivo_importado_usuario_excluido_por_id",
                        column: x => x.excluido_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cobertura",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    titular_id = table.Column<Guid>(type: "uuid", nullable: false),
                    substituto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    substituto_nome_lido = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    motivo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    posto = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    origem = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    primeira_batida_substituto = table.Column<TimeOnly>(type: "time without time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cobertura", x => x.id);
                    table.ForeignKey(
                        name: "fk_cobertura_colaborador_substituto_id",
                        column: x => x.substituto_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cobertura_colaborador_titular_id",
                        column: x => x.titular_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cobertura_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "linha_medicao",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cargo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    valor_posto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    remuneracao = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    dias_faturados = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    falta_dias = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    falta_horas = table.Column<int>(type: "integer", nullable: false),
                    falta_minutos = table.Column<int>(type: "integer", nullable: false),
                    cobertura_dias = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    total_posto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    glosa = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    optante_vt = table.Column<bool>(type: "boolean", nullable: false),
                    vt_valor = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    va_dia = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    va_dias = table.Column<int>(type: "integer", nullable: false),
                    va_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    salario_bruto = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    provisao_decimo_terceiro = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    provisao_ferias = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    provisao_fgts_rescisao = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    provisao_grupo_a = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    provisao_total = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    calculada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_linha_medicao", x => x.id);
                    table.ForeignKey(
                        name: "fk_linha_medicao_cargo_cargo_id",
                        column: x => x.cargo_id,
                        principalTable: "cargo",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_linha_medicao_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_linha_medicao_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pendencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    regra = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    severidade = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    datas = table.Column<List<DateOnly>>(type: "date[]", nullable: false),
                    titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    texto = table.Column<string>(type: "text", nullable: false),
                    secao_oficio = table.Column<int>(type: "integer", nullable: false),
                    pontos_imr = table.Column<int>(type: "integer", nullable: true),
                    indicador_imr = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    glosa_sugerida = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    ciente_fiscal_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    ciente_fiscal_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    chave_identidade = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    criada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizada_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pendencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_pendencia_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pendencia_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pendencia_usuario_ciente_fiscal_por_id",
                        column: x => x.ciente_fiscal_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cartao_ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arquivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    pagina_pdf = table.Column<int>(type: "integer", nullable: false),
                    layout = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    nome_lido = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    matricula_lida = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    cargo_lido = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    cpf_lido = table.Column<string>(type: "character varying(14)", maxLength: 14, nullable: true),
                    admissao_lida = table.Column<DateOnly>(type: "date", nullable: true),
                    lotacao = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    jornada = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    assinado = table.Column<bool>(type: "boolean", nullable: false),
                    dias_trabalhados = table.Column<int>(type: "integer", nullable: true),
                    saldo_mes_minutos = table.Column<int>(type: "integer", nullable: true),
                    faltas = table.Column<int>(type: "integer", nullable: true),
                    faltas_injustificadas = table.Column<int>(type: "integer", nullable: true),
                    faltas_justificadas = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cartao_ponto", x => x.id);
                    table.ForeignKey(
                        name: "fk_cartao_ponto_arquivo_importado_arquivo_id",
                        column: x => x.arquivo_id,
                        principalTable: "arquivo_importado",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cartao_ponto_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cartao_ponto_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ocorrencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    data_fim = table.Column<DateOnly>(type: "date", nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    fracao = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    horas = table.Column<int>(type: "integer", nullable: false),
                    minutos = table.Column<int>(type: "integer", nullable: false),
                    tratamento = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    substituto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    anexo_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origem = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    local_origem = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ocorrencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_ocorrencia_arquivo_importado_anexo_id",
                        column: x => x.anexo_id,
                        principalTable: "arquivo_importado",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ocorrencia_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ocorrencia_colaborador_substituto_id",
                        column: x => x.substituto_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ocorrencia_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ajuste_manual",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linha_medicao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    valor_calculado = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    valor_ajustado = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    justificativa = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    revertido = table.Column<bool>(type: "boolean", nullable: false),
                    reverte_ajuste_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requer_revisao = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ajuste_manual", x => x.id);
                    table.ForeignKey(
                        name: "fk_ajuste_manual_ajuste_manual_reverte_ajuste_id",
                        column: x => x.reverte_ajuste_id,
                        principalTable: "ajuste_manual",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ajuste_manual_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ajuste_manual_linha_medicao_linha_medicao_id",
                        column: x => x.linha_medicao_id,
                        principalTable: "linha_medicao",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ajuste_manual_usuario_autor_id",
                        column: x => x.autor_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pendencia_interacao",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    pendencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    autor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    perfil = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    texto = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    anexo_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pendencia_interacao", x => x.id);
                    table.ForeignKey(
                        name: "fk_pendencia_interacao_pendencia_pendencia_id",
                        column: x => x.pendencia_id,
                        principalTable: "pendencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_pendencia_interacao_usuario_autor_id",
                        column: x => x.autor_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dia_ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    cartao_ponto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    dia_semana = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false),
                    posto = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    carga_minutos = table.Column<int>(type: "integer", nullable: true),
                    batidas = table.Column<string>(type: "jsonb", nullable: false),
                    saldo_negativo_minutos = table.Column<int>(type: "integer", nullable: true),
                    saldo_positivo_minutos = table.Column<int>(type: "integer", nullable: true),
                    hora_extra_minutos = table.Column<int>(type: "integer", nullable: true),
                    banco_horas_minutos = table.Column<int>(type: "integer", nullable: true),
                    banco_saldo_minutos = table.Column<int>(type: "integer", nullable: true),
                    observacao_bruta = table.Column<string>(type: "text", nullable: true),
                    tipo_dia = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    tipo_ocorrencia = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    cobertura_tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    cobertura_nome_lido = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    cobertura_colaborador_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dia_ponto", x => x.id);
                    table.ForeignKey(
                        name: "fk_dia_ponto_cartao_ponto_cartao_ponto_id",
                        column: x => x.cartao_ponto_id,
                        principalTable: "cartao_ponto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_dia_ponto_colaborador_cobertura_colaborador_id",
                        column: x => x.cobertura_colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_manual_autor_id",
                table: "ajuste_manual",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_manual_competencia_id",
                table: "ajuste_manual",
                column: "competencia_id");

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_manual_linha_medicao_id",
                table: "ajuste_manual",
                column: "linha_medicao_id");

            migrationBuilder.CreateIndex(
                name: "ix_ajuste_manual_reverte_ajuste_id",
                table: "ajuste_manual",
                column: "reverte_ajuste_id");

            migrationBuilder.CreateIndex(
                name: "ix_arquivo_importado_colaborador_id",
                table: "arquivo_importado",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_arquivo_importado_competencia_id_tipo_sha256",
                table: "arquivo_importado",
                columns: new[] { "competencia_id", "tipo", "sha256" });

            migrationBuilder.CreateIndex(
                name: "ix_arquivo_importado_enviado_por_id",
                table: "arquivo_importado",
                column: "enviado_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_arquivo_importado_excluido_por_id",
                table: "arquivo_importado",
                column: "excluido_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_cargo_contrato_id_nome",
                table: "cargo",
                columns: new[] { "contrato_id", "nome" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_cartao_ponto_arquivo_id",
                table: "cartao_ponto",
                column: "arquivo_id");

            migrationBuilder.CreateIndex(
                name: "ix_cartao_ponto_colaborador_id",
                table: "cartao_ponto",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_cartao_ponto_competencia_id_colaborador_id",
                table: "cartao_ponto",
                columns: new[] { "competencia_id", "colaborador_id" });

            migrationBuilder.CreateIndex(
                name: "ix_cobertura_competencia_id_data",
                table: "cobertura",
                columns: new[] { "competencia_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_cobertura_substituto_id",
                table: "cobertura",
                column: "substituto_id");

            migrationBuilder.CreateIndex(
                name: "ix_cobertura_titular_id",
                table: "cobertura",
                column: "titular_id");

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_cargo_atual_id",
                table: "colaborador",
                column: "cargo_atual_id");

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_contrato_id_cpf",
                table: "colaborador",
                columns: new[] { "contrato_id", "cpf" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_colaborador_nome_normalizado",
                table: "colaborador",
                column: "nome_normalizado");

            migrationBuilder.CreateIndex(
                name: "ix_competencia_contrato_id_mes",
                table: "competencia",
                columns: new[] { "contrato_id", "mes" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_contrato_numero",
                table: "contrato",
                column: "numero",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dia_ponto_cartao_ponto_id_data",
                table: "dia_ponto",
                columns: new[] { "cartao_ponto_id", "data" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dia_ponto_cobertura_colaborador_id",
                table: "dia_ponto",
                column: "cobertura_colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_historico_status_competencia_competencia_id_em",
                table: "historico_status_competencia",
                columns: new[] { "competencia_id", "em" });

            migrationBuilder.CreateIndex(
                name: "ix_historico_status_competencia_usuario_id",
                table: "historico_status_competencia",
                column: "usuario_id");

            migrationBuilder.CreateIndex(
                name: "ix_item_imr_competencia_id_indicador",
                table: "item_imr",
                columns: new[] { "competencia_id", "indicador" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_linha_medicao_cargo_id",
                table: "linha_medicao",
                column: "cargo_id");

            migrationBuilder.CreateIndex(
                name: "ix_linha_medicao_colaborador_id",
                table: "linha_medicao",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_linha_medicao_competencia_id_colaborador_id",
                table: "linha_medicao",
                columns: new[] { "competencia_id", "colaborador_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_log_acesso_em",
                table: "log_acesso",
                column: "em");

            migrationBuilder.CreateIndex(
                name: "ix_log_acesso_entidade_em",
                table: "log_acesso",
                columns: new[] { "entidade", "em" });

            migrationBuilder.CreateIndex(
                name: "ix_log_acesso_usuario_id_em",
                table: "log_acesso",
                columns: new[] { "usuario_id", "em" });

            migrationBuilder.CreateIndex(
                name: "ix_ocorrencia_anexo_id",
                table: "ocorrencia",
                column: "anexo_id");

            migrationBuilder.CreateIndex(
                name: "ix_ocorrencia_colaborador_id",
                table: "ocorrencia",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_ocorrencia_competencia_id_colaborador_id_data_inicio",
                table: "ocorrencia",
                columns: new[] { "competencia_id", "colaborador_id", "data_inicio" });

            migrationBuilder.CreateIndex(
                name: "ix_ocorrencia_substituto_id",
                table: "ocorrencia",
                column: "substituto_id");

            migrationBuilder.CreateIndex(
                name: "ix_pendencia_ciente_fiscal_por_id",
                table: "pendencia",
                column: "ciente_fiscal_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_pendencia_colaborador_id",
                table: "pendencia",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_pendencia_competencia_id_chave_identidade",
                table: "pendencia",
                columns: new[] { "competencia_id", "chave_identidade" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pendencia_competencia_id_status",
                table: "pendencia",
                columns: new[] { "competencia_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ix_pendencia_interacao_autor_id",
                table: "pendencia_interacao",
                column: "autor_id");

            migrationBuilder.CreateIndex(
                name: "ix_pendencia_interacao_pendencia_id",
                table: "pendencia_interacao",
                column: "pendencia_id");

            migrationBuilder.CreateIndex(
                name: "ix_usuario_email",
                table: "usuario",
                column: "email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_usuario_contrato_contrato_id",
                table: "usuario_contrato",
                column: "contrato_id");

            migrationBuilder.CreateIndex(
                name: "ix_valor_cargo_cargo_id_vigencia_inicio",
                table: "valor_cargo",
                columns: new[] { "cargo_id", "vigencia_inicio" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ajuste_manual");

            migrationBuilder.DropTable(
                name: "cobertura");

            migrationBuilder.DropTable(
                name: "dia_ponto");

            migrationBuilder.DropTable(
                name: "historico_status_competencia");

            migrationBuilder.DropTable(
                name: "item_imr");

            migrationBuilder.DropTable(
                name: "log_acesso");

            migrationBuilder.DropTable(
                name: "ocorrencia");

            migrationBuilder.DropTable(
                name: "pendencia_interacao");

            migrationBuilder.DropTable(
                name: "usuario_contrato");

            migrationBuilder.DropTable(
                name: "valor_cargo");

            migrationBuilder.DropTable(
                name: "linha_medicao");

            migrationBuilder.DropTable(
                name: "cartao_ponto");

            migrationBuilder.DropTable(
                name: "pendencia");

            migrationBuilder.DropTable(
                name: "arquivo_importado");

            migrationBuilder.DropTable(
                name: "colaborador");

            migrationBuilder.DropTable(
                name: "competencia");

            migrationBuilder.DropTable(
                name: "usuario");

            migrationBuilder.DropTable(
                name: "cargo");

            migrationBuilder.DropTable(
                name: "contrato");
        }
    }
}
