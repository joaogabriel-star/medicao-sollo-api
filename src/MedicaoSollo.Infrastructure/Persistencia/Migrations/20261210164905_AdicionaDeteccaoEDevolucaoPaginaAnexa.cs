using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaDeteccaoEDevolucaoPaginaAnexa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "tipo_detectado",
                table: "pagina_anexa",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "titulo_detectado",
                table: "pagina_anexa",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "devolvida",
                table: "decisao_pagina_anexa",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "tipo_detectado",
                table: "pagina_anexa");

            migrationBuilder.DropColumn(
                name: "titulo_detectado",
                table: "pagina_anexa");

            migrationBuilder.DropColumn(
                name: "devolvida",
                table: "decisao_pagina_anexa");
        }
    }
}
