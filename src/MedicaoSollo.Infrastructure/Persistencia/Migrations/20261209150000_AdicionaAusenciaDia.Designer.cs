// Escrita à mão (etapa 3c, passo 5): só a tabela nova ausencia_dia, sem cópia do modelo inteiro.
// O modelo completo continua no MedicaoSolloDbContextModelSnapshot, que recebeu a mesma tabela.
using MedicaoSollo.Infrastructure.Persistencia;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedicaoSollo.Infrastructure.Persistencia.Migrations
{
    [DbContext(typeof(MedicaoSolloDbContext))]
    [Migration("20261209150000_AdicionaAusenciaDia")]
    partial class AdicionaAusenciaDia
    {
    }
}
