using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaConferenciaEtapa3a : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_ocorrencia_arquivo_importado_anexo_id",
                table: "ocorrencia");

            migrationBuilder.RenameColumn(
                name: "anexo_id",
                table: "ocorrencia",
                newName: "pagina_anexa_id");

            migrationBuilder.RenameIndex(
                name: "ix_ocorrencia_anexo_id",
                table: "ocorrencia",
                newName: "ix_ocorrencia_pagina_anexa_id");

            migrationBuilder.AddColumn<bool>(
                name: "advertencia",
                table: "pendencia",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "dados",
                table: "pendencia",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'{}'::jsonb");

            migrationBuilder.AddColumn<int>(
                name: "linha_planilha",
                table: "pendencia",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "conta_como_ausencia",
                table: "ocorrencia",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "dia_ponto_id",
                table: "ocorrencia",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "documento_exigido",
                table: "ocorrencia",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "cobertura_dias_sollo",
                table: "linha_medicao",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "dias_pagos_medicao",
                table: "linha_medicao",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "dias_pagos_ponto",
                table: "linha_medicao",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "falta_dias_sollo",
                table: "linha_medicao",
                type: "numeric(18,6)",
                precision: 18,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "licenca_dias",
                table: "linha_medicao",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "linha_planilha",
                table: "linha_medicao",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "efetiva",
                table: "cobertura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "substituto_com_batida",
                table: "cobertura",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "substituto_dia_ponto_id",
                table: "cobertura",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "titular_dia_ponto_id",
                table: "cobertura",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_ocorrencia_dia_ponto_id",
                table: "ocorrencia",
                column: "dia_ponto_id");

            migrationBuilder.CreateIndex(
                name: "ix_cobertura_substituto_dia_ponto_id",
                table: "cobertura",
                column: "substituto_dia_ponto_id");

            migrationBuilder.CreateIndex(
                name: "ix_cobertura_titular_dia_ponto_id",
                table: "cobertura",
                column: "titular_dia_ponto_id");

            migrationBuilder.AddForeignKey(
                name: "fk_cobertura_dia_ponto_substituto_dia_ponto_id",
                table: "cobertura",
                column: "substituto_dia_ponto_id",
                principalTable: "dia_ponto",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_cobertura_dia_ponto_titular_dia_ponto_id",
                table: "cobertura",
                column: "titular_dia_ponto_id",
                principalTable: "dia_ponto",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "fk_ocorrencia_dia_ponto_dia_ponto_id",
                table: "ocorrencia",
                column: "dia_ponto_id",
                principalTable: "dia_ponto",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);

            // A coluna antiga (anexo_id) apontava para arquivo_importado; o valor não serve para pagina_anexa.
            // Ocorrências do ponto são recriadas a cada processamento, então basta limpar antes da nova FK.
            migrationBuilder.Sql("UPDATE ocorrencia SET pagina_anexa_id = NULL;");

            migrationBuilder.AddForeignKey(
                name: "fk_ocorrencia_pagina_anexa_pagina_anexa_id",
                table: "ocorrencia",
                column: "pagina_anexa_id",
                principalTable: "pagina_anexa",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_cobertura_dia_ponto_substituto_dia_ponto_id",
                table: "cobertura");

            migrationBuilder.DropForeignKey(
                name: "fk_cobertura_dia_ponto_titular_dia_ponto_id",
                table: "cobertura");

            migrationBuilder.DropForeignKey(
                name: "fk_ocorrencia_dia_ponto_dia_ponto_id",
                table: "ocorrencia");

            migrationBuilder.DropForeignKey(
                name: "fk_ocorrencia_pagina_anexa_pagina_anexa_id",
                table: "ocorrencia");

            migrationBuilder.DropIndex(
                name: "ix_ocorrencia_dia_ponto_id",
                table: "ocorrencia");

            migrationBuilder.DropIndex(
                name: "ix_cobertura_substituto_dia_ponto_id",
                table: "cobertura");

            migrationBuilder.DropIndex(
                name: "ix_cobertura_titular_dia_ponto_id",
                table: "cobertura");

            migrationBuilder.DropColumn(
                name: "advertencia",
                table: "pendencia");

            migrationBuilder.DropColumn(
                name: "dados",
                table: "pendencia");

            migrationBuilder.DropColumn(
                name: "linha_planilha",
                table: "pendencia");

            migrationBuilder.DropColumn(
                name: "conta_como_ausencia",
                table: "ocorrencia");

            migrationBuilder.DropColumn(
                name: "dia_ponto_id",
                table: "ocorrencia");

            migrationBuilder.DropColumn(
                name: "documento_exigido",
                table: "ocorrencia");

            migrationBuilder.DropColumn(
                name: "cobertura_dias_sollo",
                table: "linha_medicao");

            migrationBuilder.DropColumn(
                name: "dias_pagos_medicao",
                table: "linha_medicao");

            migrationBuilder.DropColumn(
                name: "dias_pagos_ponto",
                table: "linha_medicao");

            migrationBuilder.DropColumn(
                name: "falta_dias_sollo",
                table: "linha_medicao");

            migrationBuilder.DropColumn(
                name: "licenca_dias",
                table: "linha_medicao");

            migrationBuilder.DropColumn(
                name: "linha_planilha",
                table: "linha_medicao");

            migrationBuilder.DropColumn(
                name: "efetiva",
                table: "cobertura");

            migrationBuilder.DropColumn(
                name: "substituto_com_batida",
                table: "cobertura");

            migrationBuilder.DropColumn(
                name: "substituto_dia_ponto_id",
                table: "cobertura");

            migrationBuilder.DropColumn(
                name: "titular_dia_ponto_id",
                table: "cobertura");

            migrationBuilder.RenameColumn(
                name: "pagina_anexa_id",
                table: "ocorrencia",
                newName: "anexo_id");

            migrationBuilder.RenameIndex(
                name: "ix_ocorrencia_pagina_anexa_id",
                table: "ocorrencia",
                newName: "ix_ocorrencia_anexo_id");

            migrationBuilder.AddForeignKey(
                name: "fk_ocorrencia_arquivo_importado_anexo_id",
                table: "ocorrencia",
                column: "anexo_id",
                principalTable: "arquivo_importado",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
