using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Etapa 3c, passo 5 (docs/02 3.7, v0.8): os dias de ausência de cada titular, gravados pelo processamento (fatos do
    /// dia). O resultado, o documento e o valor são calculados na leitura. Recriada a cada processamento: ocorrência e
    /// cobertura ficam em colunas simples, sem chave estrangeira (as três tabelas são refeitas juntas).
    /// </summary>
    public partial class AdicionaAusenciaDia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ausencia_dia",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    competencia_id = table.Column<Guid>(type: "uuid", nullable: false),
                    colaborador_id = table.Column<Guid>(type: "uuid", nullable: false),
                    data = table.Column<DateOnly>(type: "date", nullable: false),
                    origem = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    motivo = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    fracao = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    tratamento = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    isencao = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    ocorrencia_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cobertura_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ausencia_dia", x => x.id);
                    table.ForeignKey(
                        name: "fk_ausencia_dia_colaborador_colaborador_id",
                        column: x => x.colaborador_id,
                        principalTable: "colaborador",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_ausencia_dia_competencia_competencia_id",
                        column: x => x.competencia_id,
                        principalTable: "competencia",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ausencia_dia_colaborador_id",
                table: "ausencia_dia",
                column: "colaborador_id");

            migrationBuilder.CreateIndex(
                name: "ix_ausencia_dia_competencia_id_colaborador_id_data",
                table: "ausencia_dia",
                columns: new[] { "competencia_id", "colaborador_id", "data" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ausencia_dia");
        }
    }
}
