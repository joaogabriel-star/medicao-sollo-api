using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaDeveTrocarSenhaUsuario : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "deve_trocar_senha",
                table: "usuario",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "deve_trocar_senha",
                table: "usuario");
        }
    }
}
