using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Etapa 3c, passo 4 (docs/02 3.5-A, v0.8): os dias que a fiscalização disse que a página anexa comprova
    /// (<c>datas</c> do PUT). Gravados no item e na decisão guardada (para sobreviver ao reprocessamento do mesmo PDF).
    /// O que já existe fica com a lista vazia, que significa "vínculo automático", como antes.
    /// </summary>
    public partial class AdicionaDatasPaginaAnexa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "datas",
                table: "pagina_anexa",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.AddColumn<string>(
                name: "datas",
                table: "decisao_pagina_anexa",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "datas",
                table: "decisao_pagina_anexa");

            migrationBuilder.DropColumn(
                name: "datas",
                table: "pagina_anexa");
        }
    }
}
