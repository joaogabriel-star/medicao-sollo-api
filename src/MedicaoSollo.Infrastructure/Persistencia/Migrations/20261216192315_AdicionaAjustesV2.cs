using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaAjustesV2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "pessoas_nao_vinculadas",
                table: "importacao_ponto",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "valores_usados",
                table: "geracao_medicao",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<bool>(
                name: "optante_vt",
                table: "colaborador",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "vt_go",
                table: "colaborador",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "va_dia_contrato",
                table: "cargo",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pessoas_nao_vinculadas",
                table: "importacao_ponto");

            migrationBuilder.DropColumn(
                name: "valores_usados",
                table: "geracao_medicao");

            migrationBuilder.DropColumn(
                name: "optante_vt",
                table: "colaborador");

            migrationBuilder.DropColumn(
                name: "vt_go",
                table: "colaborador");

            migrationBuilder.DropColumn(
                name: "va_dia_contrato",
                table: "cargo");
        }
    }
}
