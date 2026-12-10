using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <summary>
    /// Etapa 3c-B (docs/02 3.5-A, 09/12): <c>PaginaAnexaDto.datasLidas</c>, as datas dd/mm/aaaa do mês da competência
    /// escritas no texto das páginas do item. Preenchidas a cada processamento (a página anexa é recriada). O que já existe
    /// fica com a lista vazia até o próximo processamento.
    /// </summary>
    public partial class AdicionaDatasLidasPaginaAnexa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "datas_lidas",
                table: "pagina_anexa",
                type: "jsonb",
                nullable: false,
                defaultValueSql: "'[]'::jsonb");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "datas_lidas",
                table: "pagina_anexa");
        }
    }
}
