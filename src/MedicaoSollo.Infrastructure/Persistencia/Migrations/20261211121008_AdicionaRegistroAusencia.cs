using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaRegistroAusencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "registro_ausencia_id",
                table: "arquivo_importado",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "registro_ausencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data_inicio = table.Column<DateOnly>(type: "date", nullable: false),
                    data_fim = table.Column<DateOnly>(type: "date", nullable: false),
                    fracao = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    tipo_documento = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    houve_cobertura = table.Column<bool>(type: "boolean", nullable: false),
                    substituto_id = table.Column<Guid>(type: "uuid", nullable: true),
                    observacao = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    registrado_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    registrado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    atualizado_por_id = table.Column<Guid>(type: "uuid", nullable: true),
                    atualizado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    excluido = table.Column<bool>(type: "boolean", nullable: false),
                    excluido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    excluido_por_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_registro_ausencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_registro_ausencia_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registro_ausencia_colaborador_substituto_id",
                        column: x => x.substituto_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registro_ausencia_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registro_ausencia_usuario_atualizado_por_id",
                        column: x => x.atualizado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registro_ausencia_usuario_excluido_por_id",
                        column: x => x.excluido_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_registro_ausencia_usuario_registrado_por_id",
                        column: x => x.registrado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_arquivo_importado_registro_ausencia_id",
                table: "arquivo_importado",
                column: "registro_ausencia_id");

            migrationBuilder.CreateIndex(
                name: "ix_registro_ausencia_atualizado_por_id",
                table: "registro_ausencia",
                column: "atualizado_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_registro_ausencia_colaborador_id_data_inicio",
                table: "registro_ausencia",
                columns: new[] { "colaborador_id", "data_inicio" });

            migrationBuilder.CreateIndex(
                name: "ix_registro_ausencia_contrato_id_data_inicio",
                table: "registro_ausencia",
                columns: new[] { "contrato_id", "data_inicio" });

            migrationBuilder.CreateIndex(
                name: "ix_registro_ausencia_excluido_por_id",
                table: "registro_ausencia",
                column: "excluido_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_registro_ausencia_registrado_por_id",
                table: "registro_ausencia",
                column: "registrado_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_registro_ausencia_substituto_id",
                table: "registro_ausencia",
                column: "substituto_id");

            migrationBuilder.AddForeignKey(
                name: "fk_arquivo_importado_registro_ausencia_registro_ausencia_id",
                table: "arquivo_importado",
                column: "registro_ausencia_id",
                principalTable: "registro_ausencia",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_arquivo_importado_registro_ausencia_registro_ausencia_id",
                table: "arquivo_importado");

            migrationBuilder.DropTable(
                name: "registro_ausencia");

            migrationBuilder.DropIndex(
                name: "ix_arquivo_importado_registro_ausencia_id",
                table: "arquivo_importado");

            migrationBuilder.DropColumn(
                name: "registro_ausencia_id",
                table: "arquivo_importado");
        }
    }
}
