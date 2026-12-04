using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaVinculosPlanilhaEPaginasAnexas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<string>>(
                name: "nomes_alternativos",
                table: "colaborador",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.CreateTable(
                name: "decisao_pagina_anexa",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sha256_pdf = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    pagina = table.Column<int>(type: "integer", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo_anexo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    descartada = table.Column<bool>(type: "boolean", nullable: false),
                    decidido_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decidido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_decisao_pagina_anexa", x => x.id);
                    table.ForeignKey(
                        name: "fk_decisao_pagina_anexa_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_decisao_pagina_anexa_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_decisao_pagina_anexa_usuario_decidido_por_id",
                        column: x => x.decidido_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lancamento_planilha",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arquivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    linha_planilha = table.Column<int>(type: "integer", nullable: false),
                    nome_na_planilha = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    nome_normalizado = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    matricula_na_planilha = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    cargo_na_planilha = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    posto_na_planilha = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    mes_referencia = table.Column<DateOnly>(type: "date", nullable: true),
                    admissao = table.Column<DateOnly>(type: "date", nullable: true),
                    demissao = table.Column<DateOnly>(type: "date", nullable: true),
                    optante_vt = table.Column<bool>(type: "boolean", nullable: true),
                    valor_vt_dia = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    falta_dias = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    falta_horas = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    falta_minutos = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    cobertura = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: true),
                    observacao = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    calculados = table.Column<string>(type: "jsonb", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status_vinculo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    sugestoes = table.Column<string>(type: "jsonb", nullable: false),
                    confirmado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    confirmado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lancamento_planilha", x => x.id);
                    table.ForeignKey(
                        name: "fk_lancamento_planilha_arquivo_importado_arquivo_id",
                        column: x => x.arquivo_id,
                        principalTable: "arquivo_importado",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lancamento_planilha_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lancamento_planilha_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_lancamento_planilha_usuario_confirmado_por_id",
                        column: x => x.confirmado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "pagina_anexa",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arquivo_id = table.Column<Guid>(type: "uuid", nullable: false),
                    pagina_inicial = table.Column<int>(type: "integer", nullable: false),
                    pagina_final = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    colaborador_sugerido_id = table.Column<Guid>(type: "uuid", nullable: true),
                    origem_sugestao = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tipo_anexo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    decidido_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    decidido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pagina_anexa", x => x.id);
                    table.ForeignKey(
                        name: "fk_pagina_anexa_arquivo_importado_arquivo_id",
                        column: x => x.arquivo_id,
                        principalTable: "arquivo_importado",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pagina_anexa_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pagina_anexa_colaborador_colaborador_sugerido_id",
                        column: x => x.colaborador_sugerido_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pagina_anexa_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_pagina_anexa_usuario_decidido_por_id",
                        column: x => x.decidido_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_decisao_pagina_anexa_colaborador_id",
                table: "decisao_pagina_anexa",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_decisao_pagina_anexa_contrato_id_sha256_pdf_pagina",
                table: "decisao_pagina_anexa",
                columns: new[] { "contrato_id", "sha256_pdf", "pagina" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_decisao_pagina_anexa_decidido_por_id",
                table: "decisao_pagina_anexa",
                column: "decidido_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_planilha_arquivo_id_linha_planilha",
                table: "lancamento_planilha",
                columns: new[] { "arquivo_id", "linha_planilha" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_planilha_colaborador_confirmado",
                table: "lancamento_planilha",
                columns: new[] { "arquivo_id", "colaborador_id" },
                unique: true,
                filter: "status_vinculo = 'Confirmado'");

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_planilha_colaborador_id",
                table: "lancamento_planilha",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_planilha_competencia_id",
                table: "lancamento_planilha",
                column: "competencia_id");

            migrationBuilder.CreateIndex(
                name: "ix_lancamento_planilha_confirmado_por_id",
                table: "lancamento_planilha",
                column: "confirmado_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagina_anexa_arquivo_id_pagina_inicial",
                table: "pagina_anexa",
                columns: new[] { "arquivo_id", "pagina_inicial" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pagina_anexa_colaborador_id",
                table: "pagina_anexa",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagina_anexa_colaborador_sugerido_id",
                table: "pagina_anexa",
                column: "colaborador_sugerido_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagina_anexa_competencia_id",
                table: "pagina_anexa",
                column: "competencia_id");

            migrationBuilder.CreateIndex(
                name: "ix_pagina_anexa_decidido_por_id",
                table: "pagina_anexa",
                column: "decidido_por_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "decisao_pagina_anexa");

            migrationBuilder.DropTable(
                name: "lancamento_planilha");

            migrationBuilder.DropTable(
                name: "pagina_anexa");

            migrationBuilder.DropColumn(
                name: "nomes_alternativos",
                table: "colaborador");
        }
    }
}
