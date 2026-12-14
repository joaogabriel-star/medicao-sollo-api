using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaPontoExcel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "importacao_ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    mes = table.Column<DateOnly>(type: "date", nullable: false),
                    data_corte = table.Column<DateOnly>(type: "date", nullable: true),
                    sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    colaboradores = table.Column<int>(type: "integer", nullable: false),
                    dias = table.Column<int>(type: "integer", nullable: false),
                    nao_vinculados = table.Column<int>(type: "integer", nullable: false),
                    rejeitadas = table.Column<int>(type: "integer", nullable: false),
                    nao_reconhecidas = table.Column<int>(type: "integer", nullable: false),
                    importado_por_id = table.Column<Guid>(type: "uuid", nullable: false),
                    importado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_importacao_ponto", x => x.id);
                    table.ForeignKey(
                        name: "fk_importacao_ponto_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_importacao_ponto_usuario_importado_por_id",
                        column: x => x.importado_por_id,
                        principalTable: "usuario",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dia_ponto_excel",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    importacao_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    jornada = table.Column<string>(type: "text", nullable: true),
                    origem = table.Column<string>(type: "text", nullable: true),
                    entrada1 = table.Column<int>(type: "integer", nullable: true),
                    saida1 = table.Column<int>(type: "integer", nullable: true),
                    entrada2 = table.Column<int>(type: "integer", nullable: true),
                    saida2 = table.Column<int>(type: "integer", nullable: true),
                    carga_minutos = table.Column<int>(type: "integer", nullable: true),
                    carga_texto = table.Column<string>(type: "text", nullable: true),
                    normais_minutos = table.Column<int>(type: "integer", nullable: true),
                    saldo_minutos = table.Column<int>(type: "integer", nullable: true),
                    total_extra_minutos = table.Column<int>(type: "integer", nullable: true),
                    observacao = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dia_ponto_excel", x => x.id);
                    table.ForeignKey(
                        name: "fk_dia_ponto_excel_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dia_ponto_excel_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dia_ponto_excel_importacao_ponto_importacao_id",
                        column: x => x.importacao_id,
                        principalTable: "importacao_ponto",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_dia_ponto_excel_colaborador_id_data",
                table: "dia_ponto_excel",
                columns: new[] { "colaborador_id", "data" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_dia_ponto_excel_contrato_id_data",
                table: "dia_ponto_excel",
                columns: new[] { "contrato_id", "data" });

            migrationBuilder.CreateIndex(
                name: "ix_dia_ponto_excel_importacao_id",
                table: "dia_ponto_excel",
                column: "importacao_id");

            migrationBuilder.CreateIndex(
                name: "ix_importacao_ponto_contrato_id_mes",
                table: "importacao_ponto",
                columns: new[] { "contrato_id", "mes" });

            migrationBuilder.CreateIndex(
                name: "ix_importacao_ponto_importado_por_id",
                table: "importacao_ponto",
                column: "importado_por_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "dia_ponto_excel");

            migrationBuilder.DropTable(
                name: "importacao_ponto");
        }
    }
}
