using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaConferenciaPonto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "conferido_em",
                table: "registro_ausencia",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "conferido_por_id",
                table: "registro_ausencia",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "motivo_devolucao",
                table: "registro_ausencia",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ocorrencia_tipo",
                table: "dia_ponto_excel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "decisao_conferencia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    anotacao = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    para_oficio = table.Column<bool>(type: "boolean", nullable: false),
                    resultado_na_decisao = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    decidido_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    decidido_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_decisao_conferencia", x => x.id);
                    table.ForeignKey(
                        name: "fk_decisao_conferencia_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_decisao_conferencia_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_decisao_conferencia_usuario_decidido_por_id",
                        column: x => x.decidido_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_registro_ausencia_conferido_por_id",
                table: "registro_ausencia",
                column: "conferido_por_id");

            migrationBuilder.CreateIndex(
                name: "ix_decisao_conferencia_colaborador_id_data",
                table: "decisao_conferencia",
                columns: new[] { "colaborador_id", "data" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_decisao_conferencia_contrato_id_data",
                table: "decisao_conferencia",
                columns: new[] { "contrato_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_decisao_conferencia_decidido_por_id",
                table: "decisao_conferencia",
                column: "decidido_por_id");

            migrationBuilder.AddForeignKey(
                name: "fk_registro_ausencia_usuario_conferido_por_id",
                table: "registro_ausencia",
                column: "conferido_por_id",
                principalTable: "usuario",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_registro_ausencia_usuario_conferido_por_id",
                table: "registro_ausencia");

            migrationBuilder.DropTable(
                name: "decisao_conferencia");

            migrationBuilder.DropIndex(
                name: "ix_registro_ausencia_conferido_por_id",
                table: "registro_ausencia");

            migrationBuilder.DropColumn(
                name: "conferido_em",
                table: "registro_ausencia");

            migrationBuilder.DropColumn(
                name: "conferido_por_id",
                table: "registro_ausencia");

            migrationBuilder.DropColumn(
                name: "motivo_devolucao",
                table: "registro_ausencia");

            migrationBuilder.DropColumn(
                name: "ocorrencia_tipo",
                table: "dia_ponto_excel");
        }
    }
}
