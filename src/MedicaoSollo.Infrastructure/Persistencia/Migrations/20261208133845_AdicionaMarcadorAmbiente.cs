using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaMarcadorAmbiente : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "marcador_ambiente",
                columns: table => new
                {
                    chave = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ambiente = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gravado_em = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_marcador_ambiente", x => x.chave);
                    table.CheckConstraint("ck_marcador_ambiente_ambiente", "ambiente IN ('producao', 'dev')");
                    table.CheckConstraint("ck_marcador_ambiente_chave", "chave = 'ambiente'");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "marcador_ambiente");
        }
    }
}
