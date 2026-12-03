using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    /// <inheritdoc />
    public partial class AdicionaSolloOperaEnvio : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // docs/02 v0.7 (revisão de 03/12). O parâmetro mora no jsonb "parametros": o esquema não muda. Gravamos o
            // padrão (false: a fiscalização opera o envio até a Fase 3) nos contratos existentes só para o dado ficar
            // explícito; sem a chave, a leitura já daria false.
            migrationBuilder.Sql("""
                UPDATE contrato
                SET parametros = parametros || '{"solloOperaEnvio": false}'::jsonb
                WHERE parametros -> 'solloOperaEnvio' IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE contrato
                SET parametros = parametros - 'solloOperaEnvio';
                """);
        }
    }
}
