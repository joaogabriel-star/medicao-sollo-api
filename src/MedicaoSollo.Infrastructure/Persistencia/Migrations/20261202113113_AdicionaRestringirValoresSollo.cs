using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaRestringirValoresSollo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // O parâmetro mora no jsonb "parametros": o esquema não muda. Gravamos o padrão (false, D24)
            // nos contratos existentes só para o dado ficar explícito; sem a chave, a leitura já daria false.
            migrationBuilder.Sql("""
                UPDATE contrato
                SET parametros = parametros || '{"restringirValoresSollo": false}'::jsonb
                WHERE parametros -> 'restringirValoresSollo' IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE contrato
                SET parametros = parametros - 'restringirValoresSollo';
                """);
        }
    }
}
