using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaMedicaoGerada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "geracao_medicao",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mes = table.Column<DateOnly>(type: "date", nullable: false),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    linhas = table.Column<int>(type: "integer", nullable: false),
                    total_postos = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    pendentes = table.Column<int>(type: "integer", nullable: false),
                    forcada = table.Column<bool>(type: "boolean", nullable: false),
                    motivo = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    gerado_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gerado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_geracao_medicao", x => x.id);
                    table.ForeignKey(
                        name: "fk_geracao_medicao_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_geracao_medicao_usuario_gerado_por_id",
                        column: x => x.gerado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "parametros_medicao_mes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mes = table.Column<DateOnly>(type: "date", nullable: false),
                    va = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    vt_por_colaborador = table.Column<string>(type: "jsonb", nullable: false),
                    atualizado_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_parametros_medicao_mes", x => x.id);
                    table.ForeignKey(
                        name: "fk_parametros_medicao_mes_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_parametros_medicao_mes_usuario_atualizado_por_id",
                        column: x => x.atualizado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_geracao_medicao_contrato_id_mes",
                table: "geracao_medicao",
                columns: new[] { "contrato_id", "mes" });

            migrationBuilder.CreateIndex(
                name: "ix_geracao_medicao_gerado_por_id",
                table: "geracao_medicao",
                column: "gerado_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_parametros_medicao_mes_atualizado_por_id",
                table: "parametros_medicao_mes",
                column: "atualizado_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_parametros_medicao_mes_contrato_id_mes",
                table: "parametros_medicao_mes",
                columns: new[] { "contrato_id", "mes" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "geracao_medicao");

            migrationBuilder.DropTable(
                name: "parametros_medicao_mes");
        }
    }
}
