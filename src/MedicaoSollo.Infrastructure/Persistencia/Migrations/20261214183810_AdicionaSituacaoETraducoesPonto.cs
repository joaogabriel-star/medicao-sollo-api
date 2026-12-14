using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaSituacaoETraducoesPonto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Só bancos de dev/teste podem ter dias do passo 1 (a M3-a sai inteira para a produção). Para eles, "Futuro"
            // em vez do "" gerado: um enum vazio quebraria a leitura, e Futuro nunca vira falta. Reimportar corrige.
            migrationBuilder.AddColumn<string>(
                name: "situacao",
                table: "dia_ponto_excel",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Futuro");

            migrationBuilder.CreateTable(
                name: "traducao_ocorrencia_ponto",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    contrato_id = table.Column<Guid>(type: "uuid", nullable: false),
                    texto = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    chave = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tipo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_traducao_ocorrencia_ponto", x => x.id);
                    table.ForeignKey(
                        name: "fk_traducao_ocorrencia_ponto_contrato_contrato_id",
                        column: x => x.contrato_id,
                        principalTable: "contrato",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_traducao_ocorrencia_ponto_contrato_id_chave",
                table: "traducao_ocorrencia_ponto",
                columns: new[] { "contrato_id", "chave" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "traducao_ocorrencia_ponto");

            migrationBuilder.DropColumn(
                name: "situacao",
                table: "dia_ponto_excel");
        }
    }
}
