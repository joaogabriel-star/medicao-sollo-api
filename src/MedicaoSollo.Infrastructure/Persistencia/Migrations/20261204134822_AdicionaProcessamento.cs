using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaProcessamento : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "processamento",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arquivo_planilha_id = table.Column<Guid>(type: "uuid", nullable: false),
                    arquivo_ponto_id = table.Column<Guid>(type: "uuid", nullable: false),
                    executado_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    executado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    duracao_ms = table.Column<long>(type: "bigint", nullable: false),
                    sucesso = table.Column<bool>(type: "boolean", nullable: false),
                    erros_layout = table.Column<string>(type: "jsonb", nullable: false),
                    avisos = table.Column<string>(type: "jsonb", nullable: false),
                    contagens = table.Column<string>(type: "jsonb", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_processamento", x => x.id);
                    table.ForeignKey(
                        name: "fk_processamento_arquivo_importado_arquivo_planilha_id",
                        column: x => x.arquivo_planilha_id,
                        principalTable: "arquivo_importado",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_processamento_arquivo_importado_arquivo_ponto_id",
                        column: x => x.arquivo_ponto_id,
                        principalTable: "arquivo_importado",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_processamento_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_processamento_usuario_executado_por_id",
                        column: x => x.executado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_processamento_arquivo_planilha_id",
                table: "processamento",
                column: "arquivo_planilha_id");

            migrationBuilder.CreateIndex(
                name: "ix_processamento_arquivo_ponto_id",
                table: "processamento",
                column: "arquivo_ponto_id");

            migrationBuilder.CreateIndex(
                name: "ix_processamento_competencia_id_executado_em",
                table: "processamento",
                columns: new[] { "competencia_id", "executado_em" });

            migrationBuilder.CreateIndex(
                name: "ix_processamento_executado_por_id",
                table: "processamento",
                column: "executado_por_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "processamento");
        }
    }
}
