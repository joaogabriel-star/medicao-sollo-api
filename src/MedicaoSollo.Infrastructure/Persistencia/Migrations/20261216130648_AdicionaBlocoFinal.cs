using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaBlocoFinal : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "origem",
                table: "pendencia_interacao",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "recebida_em",
                table: "pendencia_interacao",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tipo",
                table: "pendencia_interacao",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValueSql: "'Mensagem'");

            migrationBuilder.AddColumn<bool>(
                name: "forcado",
                table: "historico_status_competencia",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "motivo",
                table: "historico_status_competencia",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "glosa_total",
                table: "geracao_medicao",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "origem",
                table: "pendencia_interacao");

            migrationBuilder.DropColumn(
                name: "recebida_em",
                table: "pendencia_interacao");

            migrationBuilder.DropColumn(
                name: "tipo",
                table: "pendencia_interacao");

            migrationBuilder.DropColumn(
                name: "forcado",
                table: "historico_status_competencia");

            migrationBuilder.DropColumn(
                name: "motivo",
                table: "historico_status_competencia");

            migrationBuilder.DropColumn(
                name: "glosa_total",
                table: "geracao_medicao");
        }
    }
}
