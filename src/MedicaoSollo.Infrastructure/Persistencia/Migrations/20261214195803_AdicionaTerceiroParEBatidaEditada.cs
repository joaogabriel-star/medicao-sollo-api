using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaTerceiroParEBatidaEditada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "batida_editada",
                table: "dia_ponto_excel",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "entrada3",
                table: "dia_ponto_excel",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "saida3",
                table: "dia_ponto_excel",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "batida_editada",
                table: "dia_ponto_excel");

            migrationBuilder.DropColumn(
                name: "entrada3",
                table: "dia_ponto_excel");

            migrationBuilder.DropColumn(
                name: "saida3",
                table: "dia_ponto_excel");
        }
    }
}
