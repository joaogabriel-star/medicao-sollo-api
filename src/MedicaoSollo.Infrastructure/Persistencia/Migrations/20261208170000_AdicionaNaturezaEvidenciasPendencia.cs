using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Etapa 3c, passo 1 (docs/02 v0.8, D32): natureza e evidências da pendência.
    /// As pendências que já existem recebem a natureza padrão da regra (tabela da seção 3.8). A R07 antiga fica
    /// Indicio (sem saber se a escolaridade foi presumida, vale a hipótese mais fraca; o próximo processamento acerta).
    /// As evidências ficam vazias até o próximo processamento, que as preenche.
    /// </summary>
    public partial class AdicionaNaturezaEvidenciasPendencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "natureza",
                table: "pendencia",
                type: "character varying(40)",
                maxLength: 40,
                nullable: false,
                defaultValue: "Esclarecimento");

            migrationBuilder.AddColumn<string>(
                name: "evidencias",
                table: "pendencia",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");

            migrationBuilder.Sql("""
                UPDATE pendencia SET natureza = CASE
                    WHEN regra IN ('R01', 'R09', 'R11', 'R12', 'R13', 'R19', 'R21') THEN 'Comprovada'
                    WHEN regra IN ('R07', 'R16', 'R20', 'R30') THEN 'Indicio'
                    ELSE 'Esclarecimento'
                END;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "evidencias",
                table: "pendencia");

            migrationBuilder.DropColumn(
                name: "natureza",
                table: "pendencia");
        }
    }
}
